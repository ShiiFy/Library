import { serviceByKey } from "./services.js";

function redact(_key, value) {
    if (!value || typeof value !== "object" || Array.isArray(value)) return value;
    return Object.fromEntries(Object.entries(value).map(([key, entry]) => [
        key, /password|token|secret|signingkey/i.test(key) ? "[скрыто]" : entry,
    ]));
}

export function printable(data) {
    return typeof data === "string" ? data : JSON.stringify(data, redact, 2);
}

export function endpoint(service, path) {
    if (!serviceByKey.has(service) || !/^\/(ready$|openapi\/v1\.json$|api\/)/.test(path)) {
        throw new Error("Маршрут не входит в список API панели.");
    }
    return `/backend/${service}${path}`;
}

export function errorMessage(record) {
    if (record.error) return record.error;
    if (record.status === 401) return "Требуется действующая сессия. Войдите в учётную запись.";
    if (record.status === 403) return "У этой учётной записи нет доступа к операции.";
    if ([502, 504].includes(record.status) && typeof record.data === "string") return "Сервис не ответил через Docker. Проверьте состояние контейнера.";
    const details = record.data?.errors && Object.values(record.data.errors).flat().join(" ");
    return details || record.data?.detail || record.data?.title || record.data?.message || `HTTP ${record.status}`;
}

export function createApi(onRecord, resolveToken) {
    return async function request(service, path, { method = "GET", body, token, signal, quiet = false, expectedStatus, requestHeaders, retried = false } = {}) {
        const sessionRequest = token && resolveToken && !(service === "auth" && path === "/api/auth/refresh");
        if (sessionRequest) token = await resolveToken(token);
        const url = endpoint(service, path);
        const start = performance.now();
        const timeout = AbortSignal.timeout(15_000);
        const requestSignal = signal ? AbortSignal.any([signal, timeout]) : timeout;
        const headers = new Headers(requestHeaders);
        headers.set("Accept", "application/json, text/plain");
        if (token) headers.set("Authorization", `Bearer ${token}`);
        if (body !== undefined) headers.set("Content-Type", "application/json");

        let data = null;
        let error = null;
        let status = 0;
        let requestId = null;
        try {
            const response = await fetch(url, {
                method, headers, body: body === undefined ? undefined : JSON.stringify(body),
                signal: requestSignal, cache: "no-store", redirect: "error",
            });
            status = response.status;
            requestId = response.headers.get("x-request-id");
            const raw = await response.text();
            if (raw && response.headers.get("content-type")?.includes("json")) {
                data = JSON.parse(raw);
            } else if (raw && !response.headers.get("content-type")?.includes("html")) {
                data = raw;
            } else if (raw) {
                data = "Шлюз вернул HTML вместо ответа API.";
                if (response.ok) error = data;
            }
        } catch (failure) {
            if (signal?.aborted) throw signal.reason;
            error = timeout.aborted ? "Истекло время ожидания ответа." : failure instanceof SyntaxError
                ? "Сервис вернул некорректный JSON." : "Не удалось подключиться к локальному API.";
        }
        if (status === 401 && sessionRequest && !retried) {
            const next = await resolveToken(token, true);
            if (next && next !== token) return request(service, path, {
                method, body, token: next, signal, quiet, expectedStatus, requestHeaders, retried: true,
            });
        }
        const record = {
            service, path, method, status, error, requestId, duration: Math.round(performance.now() - start),
            at: new Date(), ok: !error && status >= 200 && status < 300,
            expectedFailure: !error && status >= 400 && status === expectedStatus,
            data: data !== null && typeof data === "object" ? JSON.parse(JSON.stringify(data, redact)) : data,
        };
        if (!quiet || !record.ok) onRecord(record);
        return { ...record, data };
    };
}
