// Tabs choose accounts independently; tabs using the same account share its token pair.
export function createSession(rawApi, onChange) {
    const key = "library-auth-session";
    const known = new Map();
    const pending = new Map();
    function read() {
        try {
            const selected = JSON.parse(sessionStorage.getItem(key));
            if (!selected) return null;
            const shared = localStorage.getItem(`${key}-${selected.userId}`);
            return shared ? JSON.parse(shared) : selected;
        } catch { return null; }
    }
    function remember(session) {
        if (session?.accessToken) known.set(session.accessToken, session.sessionId);
        return session;
    }
    function save(session) {
        remember(session);
        sessionStorage.setItem(key, JSON.stringify(session));
        localStorage.setItem(`${key}-${session.userId}`, JSON.stringify(session));
        onChange(session);
    }
    function clear() {
        const current = read();
        if (current) localStorage.removeItem(`${key}-${current.userId}`);
        sessionStorage.removeItem(key);
        onChange(null);
    }
    remember(read());
    window.addEventListener("storage", event => {
        const selected = JSON.parse(sessionStorage.getItem(key) || "null");
        if (!selected || event.key !== `${key}-${selected.userId}`) return;
        if (!event.newValue) {
            sessionStorage.removeItem(key);
            onChange(null);
        } else {
            const session = remember(JSON.parse(event.newValue));
            sessionStorage.setItem(key, JSON.stringify(session));
            onChange(session);
        }
    });
    async function exchange(token, force) {
        const session = remember(read());
        if (!session || known.get(token) !== session.sessionId) return token;
        // Another request or tab may already have rotated this pair.
        if (token !== session.accessToken) return session.accessToken;
        if (!force && Date.parse(session.accessExpiresAtUtc) > Date.now() + 30_000) return token;
        const result = await rawApi("auth", "/api/auth/refresh", {
            method: "POST", body: { refreshToken: session.refreshToken }, quiet: true,
        });
        // A logout or a new login during the request must win over this response.
        const current = read();
        if (current?.sessionId !== session.sessionId) return token;
        if (current.refreshToken !== session.refreshToken) return current.accessToken;
        if (result.ok) { save(result.data); return result.data.accessToken; }
        if (result.status === 401) clear();
        // Network/server failures do not erase a valid refresh session.
        return token;
    }
    function resolve(token, force = false) {
        if (!token || !known.has(token)) return Promise.resolve(token);
        if (navigator.locks) {
            const sessionId = read()?.sessionId || "unknown";
            return navigator.locks.request(`${key}-${sessionId}`, () => exchange(token, force));
        }
        const sessionId = known.get(token);
        if (!pending.has(sessionId)) {
            pending.set(sessionId, exchange(token, force).finally(() => pending.delete(sessionId)));
        }
        return pending.get(sessionId);
    }
    return { read, save, clear, resolve };
}
