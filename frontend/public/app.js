import { createApi, endpoint, errorMessage, printable } from "./api.js";
import { runIntegration, stages } from "./scenario.js";
import { readiness, serviceByKey, services } from "./services.js";

const paths = {
    grid: '<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/>',
    workflow: '<rect x="3" y="3" width="6" height="6" rx="1.5"/><rect x="15" y="15" width="6" height="6" rx="1.5"/><path d="M6 9v6a3 3 0 0 0 3 3h6m-6-12h6a3 3 0 0 1 3 3v2"/>',
    list: '<path d="M9 6h12M9 12h12M9 18h12M3 6h1m-1 6h1m-1 6h1"/>',
    user: '<circle cx="12" cy="8" r="3.5"/><path d="M5 20v-1a5 5 0 0 1 5-5h4a5 5 0 0 1 5 5v1"/>',
    check: '<path d="m5 12 4 4L19 6"/>',
    alert: '<path d="M10.3 4.7a2 2 0 0 1 3.4 0l7.1 12a2 2 0 0 1-1.7 3H4.9a2 2 0 0 1-1.7-3zM12 9v4m0 3h.01"/>',
    clock: '<circle cx="12" cy="12" r="8.5"/><path d="M12 7.5V12l3 2"/>',
    refresh: '<path d="M20 7v5h-5M4 17v-5h5m-5 0a8 8 0 0 1 13.7-5.7L20 9m0 3a8 8 0 0 1-13.7 5.7L4 15"/>',
    search: '<circle cx="10.5" cy="10.5" r="5.7"/><path d="m15 15 4.5 4.5"/>',
    arrow: '<path d="M4.5 12h14m-5-5 5 5-5 5"/>',
    info: '<circle cx="12" cy="12" r="8.5"/><path d="M12 11v5m0-8h.01"/>',
    play: '<path d="M8 5.5v13l10-6.5z"/>',
    shield: '<path d="M12 3 4.5 6v5c0 4.7 3.1 7.9 7.5 10 4.4-2.1 7.5-5.3 7.5-10V6zM9 12l2 2 4-4"/>',
    close: '<path d="m6 6 12 12M18 6 6 18"/>',
    external: '<path d="M13 5h6v6m0-6-8 8m6 0v5a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1V8a1 1 0 0 1 1-1h5"/>',
    lock: '<rect x="5" y="10" width="14" height="10" rx="2"/><path d="M8 10V7a4 4 0 0 1 8 0v3m-4 4v2"/>',
    book: '<path d="M12 6C9 4 6 4 3 5v13c3-1 6-1 9 1 3-2 6-2 9-1V5c-3-1-6-1-9 1zm0 0v13"/>',
    box: '<path d="m12 3 8 4.5v9L12 21l-8-4.5v-9zM4 7.5l8 4.5 8-4.5M12 12v9M8 5.3l8 4.5"/>',
    star: '<path d="m12 3 2.8 5.7 6.3.9-4.5 4.4 1 6.2-5.6-2.9-5.6 2.9 1-6.2-4.5-4.4 6.3-.9z"/>',
    transfer: '<path d="M4 8h15m-4-4 4 4-4 4m5 4H5m4-4-4 4 4 4"/>',
    bookmark: '<path d="M7 4h10a1 1 0 0 1 1 1v15l-6-4-6 4V5a1 1 0 0 1 1-1z"/>',
    receipt: '<path d="M5 4h14v16l-3.5-2-3.5 2-3.5-2L5 20zm4 5h6m-6 4h6"/>',
    card: '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 10h18M7 15h3"/>',
    bell: '<path d="M18 8a6 6 0 0 0-12 0c0 7-2 7-2 9h16c0-2-2-2-2-9m-8 12a2 2 0 0 0 4 0"/>',
    gift: '<rect x="3" y="8" width="18" height="4" rx="1"/><path d="M5 12v8h14v-8m-7-4v12m0-12H8a2.5 2.5 0 1 1 2.2-3.5zm0 0h4a2.5 2.5 0 1 0-2.2-3.5z"/>',
    sparkle: '<path d="M12 2c0 6-3 9-9 9 6 0 9 3 9 9 0-6 3-9 9-9-6 0-9-3-9-9zm6 15v4m-2-2h4"/>',
};

const $ = id => document.getElementById(id);
const icon = name => `<svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${paths[name]}</svg>`;
const time = new Intl.DateTimeFormat("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
const statusLabels = { pending: "Не проверен", running: "Проверяется", ready: "Готов", error: "Ошибка", stopped: "Остановлен" };
const roleNames = { admin: "Администратор", librarian: "Библиотекарь", reader: "Читатель" };
const viewNames = { overview: "Обзор", scenario: "Сквозной сценарий", journal: "Журнал запросов" };
const uuid = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";

let user = null;
let authMode = "login";
let selected = null;
let checking = false;
let operationBusy = false;
let authBusy = false;
let view = "overview";
let runController = null;
let lastCheck = null;
let runState = stages.map(() => ({ state: "pending" }));
const health = new Map();
const journal = [];
const recentIds = new Map();
const api = createApi(record => {
    journal.unshift(record);
    if (journal.length > 150) journal.pop();
    if (view === "journal") renderJournal();
});

function el(tag, className, content) {
    const item = document.createElement(tag);
    if (className) item.className = className;
    if (content !== undefined) item.textContent = content;
    return item;
}

function iconElement(name, className = "") {
    const item = el("span", className);
    item.innerHTML = icon(name);
    return item;
}

function pill(state, label = statusLabels[state]) {
    const item = el("span", `status-pill ${state}`);
    item.append(el("span", "status-dot"), document.createTextNode(label));
    return item;
}

function healthState(key) {
    if (checking) return "running";
    const record = health.get(key);
    return record ? record.ok ? "ready" : "error" : "pending";
}

function renderServices() {
    const filter = $("service-filter").value;
    const term = $("service-search").value.trim().toLowerCase();
    const matches = services.filter(service => (
        (filter === "all" || healthState(service.key) === filter) &&
        `${service.name} ${service.description} ${service.port}`.toLowerCase().includes(term)
    ));
    const rows = matches.map(service => {
        const button = el("button", "service-row");
        button.type = "button";
        const title = el("span", "service-main");
        const names = el("span");
        names.append(el("strong", "", service.name), el("small", "", service.description));
        title.append(iconElement(service.icon, `service-icon ${service.group}`), names);
        const status = el("span", "service-status");
        status.append(pill(healthState(service.key)));
        const result = health.get(service.key);
        if (result && !checking) status.append(el("span", "latency", `${result.duration} мс`));
        button.append(title, el("span", "port", service.port), status, iconElement("arrow", "row-arrow"));
        button.addEventListener("click", () => openService(service));
        return button;
    });
    $("service-list").replaceChildren(...(rows.length ? rows : [el("p", "empty", "Сервисы с такими параметрами не найдены.")]));
    const results = [...health.values()];
    const readyCount = results.filter(record => record.ok).length;
    $("ready-count").textContent = results.length ? readyCount : "—";
    $("issue-count").textContent = results.length ? results.length - readyCount : "—";
    $("checked-time").textContent = lastCheck ? time.format(lastCheck) : "—";
    $("check-all").disabled = checking;
    if (selected) $("service-state").replaceChildren(pill(healthState(selected.key)));
}

async function checkAll() {
    if (checking) return;
    checking = true;
    $("check-message").textContent = "Проверяем готовность 13 сервисов…";
    renderServices();
    const results = await Promise.all(services.map(service => api(service.key, "/ready")));
    for (const result of results) health.set(result.service, result);
    lastCheck = new Date();
    checking = false;
    const ready = results.filter(result => result.ok).length;
    $("check-message").textContent = `Готовы ${ready} из ${services.length}. Подробности доступны в карточке сервиса и журнале.`;
    renderServices();
}

function setView() {
    const target = location.hash.slice(1);
    view = Object.hasOwn(viewNames, target) ? target : "overview";
    for (const name of Object.keys(viewNames)) $(`${name}-view`).hidden = name !== view;
    for (const link of document.querySelectorAll("[data-nav]")) {
        if (link.dataset.nav === view) link.setAttribute("aria-current", "page");
        else link.removeAttribute("aria-current");
    }
    $("breadcrumb").textContent = viewNames[view];
    if (view === "journal") renderJournal();
    window.scrollTo(0, 0);
}

function resultState(record) {
    return record.ok || record.expectedFailure ? "ready" : "error";
}

function resultPill(record) {
    return pill(resultState(record), record.status
        ? `HTTP ${record.status}${record.expectedFailure ? " · ожидаемо" : ""}`
        : "Нет ответа");
}

function renderResult(container, record) {
    const heading = el("div", "result-header");
    heading.append(resultPill(record), el("strong", "", `${serviceByKey.get(record.service).name} · ${record.method} ${record.path}`),
        el("span", "latency", `${record.duration} мс`));
    container.replaceChildren(heading);
    if (!record.ok && !record.expectedFailure) container.append(el("p", "result-error", errorMessage(record)));
    if (record.requestId) container.append(el("p", "helper-note", `ID запроса: ${record.requestId}`));
    if (record.data === null) {
        if (record.ok) container.append(el("p", "", "Запрос выполнен. Ответ без содержимого."));
        return;
    }
    const rows = Array.isArray(record.data) ? record.data : record.data?.items;
    if (Array.isArray(rows)) {
        container.append(el("p", "", rows.length ? `Записей в ответе: ${rows.length}` : "Записей пока нет."));
        const list = el("ul", "result-list");
        for (const row of rows.slice(0, 5)) {
            const item = el("li");
            const label = row.title ?? row.fullName ?? row.message ?? row.status ?? row.kind ?? row.id ?? "Запись";
            item.append(el("strong", "", label));
            const metadata = [row.author, row.inventoryNumber, row.id && row.id !== label ? row.id : null].filter(Boolean);
            if (metadata.length) item.append(el("small", "", metadata.join(" · ")));
            list.append(item);
        }
        container.append(list);
    }
    const raw = el("details", "result-details");
    raw.open = !Array.isArray(rows);
    raw.append(el("summary", "", "Тело ответа"), el("pre", "", printable(record.data)));
    container.append(raw);
}

function renderJournal() {
    $("journal-count").textContent = journal.length;
    $("clear-journal").disabled = !journal.length;
    const rows = journal.map(record => {
        const row = el("button", "journal-row");
        row.type = "button";
        const status = el("span", "journal-status");
        status.append(resultPill(record), el("span", "latency", `${record.duration} мс`));
        row.append(el("span", "stamp", time.format(record.at)), el("strong", "", serviceByKey.get(record.service).name),
            el("code", "", `${record.method} ${record.path}`), status, iconElement("arrow", "row-arrow"));
        row.addEventListener("click", () => {
            renderResult($("response-detail"), record);
            $("response-dialog").showModal();
        });
        return row;
    });
    $("journal-list").replaceChildren(...(rows.length ? rows : [el("p", "empty", "Здесь появятся результаты запросов к сервисам.")]));
}

function isStaff() {
    return ["admin", "librarian"].includes(user?.profile.role);
}

function openService(service) {
    selected = service;
    $("service-title").textContent = service.name;
    $("service-port").textContent = `ПОРТ ${service.port}`;
    $("service-description").textContent = service.description;
    $("service-icon").className = `service-icon ${service.group}`;
    $("service-icon").innerHTML = icon(service.icon);
    $("service-state").replaceChildren(pill(healthState(service.key)));
    $("service-openapi").href = endpoint(service.key, "/openapi/v1.json");
    $("operation-select").replaceChildren(...operations().map((operation, index) => {
        const option = el("option", "", operation.label);
        option.value = index;
        return option;
    }));
    $("operation-select").value = "0";
    renderOperation();
    $("service-dialog").showModal();
}

function operations() {
    return [...selected.operations, readiness];
}

function currentOperation() {
    return operations()[Number($("operation-select").value)];
}

function renderOperation() {
    const operation = currentOperation();
    $("operation-result").replaceChildren();
    $("operation-endpoint").replaceChildren(el("span", "verb", operation.method), el("code", "", operation.path));
    const fields = operation.fields.map(field => {
        const label = el("label", `field${field.type === "textarea" ? " wide" : ""}`, field.label);
        const input = el(field.type === "textarea" ? "textarea" : "input");
        input.name = field.name;
        input.required = true;
        if (field.type !== "textarea") input.type = field.type === "number" ? "number" : "text";
        if (field.type === "uuid") {
            input.pattern = uuid;
            input.placeholder = "UUID";
            input.title = "UUID в формате 00000000-0000-0000-0000-000000000000";
            input.spellcheck = false;
        }
        if (field.pattern) input.pattern = field.pattern;
        if (field.maxLength) input.maxLength = field.maxLength;
        if (field.min !== undefined) input.min = field.min;
        if (field.max !== undefined) input.max = field.max;
        input.value = field.name === "readerId" ? user?.profile.id ?? "" : recentIds.get(field.name) ?? field.defaultValue ?? "";
        label.append(input);
        return label;
    });
    $("operation-fields").replaceChildren(...fields);
    updateOperationAccess();
}

function updateOperationAccess() {
    if (!selected) return;
    const operation = currentOperation();
    const allowed = operation.access === "public" || (operation.access === "staff" ? isStaff() : Boolean(user));
    $("operation-run").disabled = operationBusy || !allowed;
    $("operation-select").disabled = operationBusy;
    $("operation-access").textContent = allowed ? "" : operation.access === "staff" ? "Требуется роль сотрудника." : "Сначала войдите в учётную запись.";
}

async function runOperation(event) {
    event.preventDefault();
    if (operationBusy || $("operation-run").disabled) return;
    const service = selected;
    const operation = currentOperation();
    const form = new FormData(event.currentTarget);
    const values = Object.fromEntries(operation.fields.map(field => [
        field.name, field.type === "number" ? Number(form.get(field.name)) : form.get(field.name).trim(),
    ]));
    if (Object.values(values).some(value => value === "")) {
        $("operation-result").replaceChildren(el("p", "result-error", "Заполните поля операции."));
        return;
    }
    const path = operation.path.replace(/\{(\w+)\}/g, (_, name) => encodeURIComponent(values[name]));
    operationBusy = true;
    updateOperationAccess();
    $("operation-result").replaceChildren(el("p", "", "Ожидаем ответ сервиса…"));
    try {
        const record = await api(service.key, path, { method: operation.method, body: operation.body?.(values), token: operation.access === "public" ? undefined : user?.token });
        if (record.ok && service.resultKey && record.data?.id) recentIds.set(service.resultKey, record.data.id);
        if (path === "/ready") {
            health.set(service.key, record);
            lastCheck = new Date();
            renderServices();
        }
        if (selected === service && $("service-dialog").open) renderResult($("operation-result"), record);
    } finally {
        operationBusy = false;
        updateOperationAccess();
    }
}

function setAuthMode(mode) {
    authMode = mode;
    const registering = mode === "register";
    const { fullName, password } = $("auth-form").elements;
    $("name-field").hidden = !registering;
    fullName.required = registering;
    password.minLength = registering ? 12 : 0;
    password.autocomplete = registering ? "new-password" : "current-password";
    $("auth-submit").textContent = registering ? "Зарегистрироваться" : "Войти";
    for (const button of document.querySelectorAll("[data-auth-mode]")) button.setAttribute("aria-pressed", String(button.dataset.authMode === mode));
    $("auth-message").textContent = registering ? "Пароль должен содержать минимум 12 символов." : "";
}

function renderAuth() {
    $("account-label").textContent = user?.profile.fullName ?? "Войти";
    $("auth-guest").hidden = Boolean(user);
    $("auth-session").hidden = !user;
    $("logout").disabled = authBusy || Boolean(runController);
    $("scenario-access").textContent = isStaff()
        ? `Вы вошли с ролью «${roleNames[user.profile.role]}». Можно запускать проверку.`
        : "Войдите как администратор или библиотекарь, чтобы запустить полный прогон.";
    if (user) {
        const { profile } = user;
        $("session-summary").replaceChildren(el("strong", "", profile.fullName),
            el("p", "", `${profile.email} · ${roleNames[profile.role] ?? profile.role}`), el("p", "helper-note", `ID читателя: ${profile.id}`));
    }
    updateOperationAccess();
}

function openAccount() {
    renderAuth();
    if (!$("auth-dialog").open) $("auth-dialog").showModal();
}

async function submitAuth(event) {
    event.preventDefault();
    if (authBusy) return;
    const form = event.currentTarget;
    const { email, password, fullName } = Object.fromEntries(new FormData(form));
    authBusy = true;
    $("auth-submit").disabled = true;
    $("auth-message").textContent = "Ожидаем ответ Auth…";
    try {
        if (authMode === "register") {
            const registration = await api("auth", "/api/auth/register", { method: "POST", body: { email, password, fullName } });
            if (!registration.ok) throw new Error(errorMessage(registration));
            setAuthMode("login");
        }
        const login = await api("auth", "/api/auth/login", { method: "POST", body: { email, password, device: "Library UI" } });
        if (!login.ok) throw new Error(errorMessage(login));
        const profile = await api("auth", "/api/auth/me", { token: login.data.accessToken });
        if (!profile.ok) throw new Error(errorMessage(profile));
        user = { token: login.data.accessToken, profile: profile.data };
        $("auth-message").textContent = "Вход выполнен.";
        renderAuth();
    } catch (error) {
        $("auth-message").textContent = error.message;
    } finally {
        form.elements.password.value = "";
        authBusy = false;
        $("auth-submit").disabled = false;
    }
}

async function logout() {
    if (!user || authBusy || runController) return;
    authBusy = true;
    renderAuth();
    const result = await api("auth", "/api/auth/logout", { method: "POST", token: user.token });
    if (result.ok || result.status === 401) {
        user = null;
        recentIds.clear();
        $("auth-message").textContent = "Вы вышли из учётной записи.";
    } else {
        $("auth-message").textContent = errorMessage(result);
    }
    authBusy = false;
    renderAuth();
}

function renderScenario() {
    $("run-steps").replaceChildren(...stages.map((stage, index) => {
        const result = runState[index];
        const item = el("li", "run-step");
        item.dataset.state = result.state;
        const text = el("div");
        text.append(el("h3", "", stage.title), el("p", "", result.message ?? stage.services));
        item.append(el("span", "step-index", String(index + 1).padStart(2, "0")), text,
            pill(result.state, result.state === "pending" ? "Ожидает" : result.state === "ready" ? "Пройден" : statusLabels[result.state]));
        return item;
    }));
    const passed = runState.filter(item => item.state === "ready").length;
    $("scenario-count").textContent = `${passed} / ${stages.length}`;
    $("scenario-count").className = `status-pill ${passed === stages.length ? "ready" : runController ? "running" : "pending"}`;
    $("run-scenario").disabled = Boolean(runController);
    $("stop-scenario").hidden = !runController;
    $("stop-scenario").disabled = Boolean(runController?.signal.aborted);
}

async function startScenario() {
    if (runController || authBusy) return;
    if (!isStaff()) {
        $("scenario-status").textContent = "Для запуска нужна учётная запись сотрудника.";
        if (!user) openAccount();
        return;
    }
    runState = stages.map(() => ({ state: "pending" }));
    const controller = new AbortController();
    runController = controller;
    $("scenario-status").textContent = "Прогон запущен. Ожидаем ответы сервисов…";
    renderAuth();
    renderScenario();
    try {
        await runIntegration({
            api, staff: user.token, signal: controller.signal,
            onStage(index, state, message) {
                runState[index] = { state, message };
                renderScenario();
            },
        });
        $("scenario-status").textContent = "Все 5 этапов пройдены. Проверены 13 сервисов.";
    } catch {
        $("scenario-status").textContent = controller.signal.aborted
            ? "Прогон остановлен. Уже созданные записи остались в базах."
            : "Прогон остановился на этапе с ошибкой. Подробности ниже и в журнале.";
    } finally {
        runController = null;
        renderAuth();
        renderScenario();
    }
}

for (const item of document.querySelectorAll("[data-icon]")) item.innerHTML = icon(item.dataset.icon);
window.addEventListener("hashchange", setView);
$("check-all").addEventListener("click", checkAll);
$("service-search").addEventListener("input", renderServices);
$("service-filter").addEventListener("change", renderServices);
$("operation-select").addEventListener("change", renderOperation);
$("operation-form").addEventListener("submit", runOperation);
$("account").addEventListener("click", openAccount);
$("scenario-account").addEventListener("click", openAccount);
for (const button of document.querySelectorAll("[data-auth-mode]")) {
    button.addEventListener("click", () => { if (!authBusy) setAuthMode(button.dataset.authMode); });
}
$("auth-form").addEventListener("submit", submitAuth);
$("logout").addEventListener("click", logout);
$("run-scenario").addEventListener("click", startScenario);
$("stop-scenario").addEventListener("click", () => { runController?.abort(); renderScenario(); });
$("clear-journal").addEventListener("click", () => { journal.length = 0; renderJournal(); });

setView();
renderAuth();
renderScenario();
checkAll();
