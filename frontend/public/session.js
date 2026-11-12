// Each tab keeps its own refresh session; the server owns its 30-day expiry.
export function createSession(rawApi, onChange) {
    const key = "library-auth-session";
    const known = new Map();
    let pending = null;
    function read() {
        try { return JSON.parse(sessionStorage.getItem(key)); } catch { return null; }
    }
    function remember(session) {
        if (session?.accessToken) known.set(session.accessToken, session.sessionId);
        return session;
    }
    function save(session) {
        remember(session);
        sessionStorage.setItem(key, JSON.stringify(session));
        onChange(session);
    }
    function clear() {
        sessionStorage.removeItem(key);
        onChange(null);
    }
    remember(read());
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
        if (read()?.refreshToken !== session.refreshToken) return read()?.accessToken || token;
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
        if (!pending) pending = exchange(token, force).finally(() => { pending = null; });
        return pending;
    }
    return { read, save, clear, resolve };
}
