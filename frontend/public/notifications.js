import { notificationText } from "./presentation.js";

export function startNotifications(api, currentUser) {
    const region = document.createElement("aside");
    region.className = "notification-corner";
    region.setAttribute("aria-live", "polite");
    region.setAttribute("aria-label", "Уведомления");
    document.body.append(region);
    let owner, busy = false;
    const displayed = new Set();

    function show(item) {
        const toast = document.createElement("article");
        toast.className = "notification-popup";
        const message = document.createElement("span");
        message.textContent = notificationText(item.message);
        const close = document.createElement("button");
        close.type = "button";
        close.textContent = "×";
        close.setAttribute("aria-label", "Закрыть уведомление");
        close.onclick = () => toast.remove();
        toast.append(message, close);
        region.append(toast);
        setTimeout(() => toast.remove(), 10000);
    }

    async function poll() {
        const account = currentUser();
        if (owner !== account) {
            owner = account;
            displayed.clear();
            region.replaceChildren();
        }
        if (!account || busy || document.hidden) return;
        busy = true;
        try {
            const inbox = await api("notifications", "/api/notifications?unreadOnly=true", { token: account.token, quiet: true });
            if (!inbox.ok || currentUser() !== account || document.hidden) return;
            const unread = inbox.data.filter(item => !item.readAt).reverse();
            for (const item of unread) {
                if (currentUser() !== account || document.hidden) break;
                if (!displayed.has(item.id)) {
                    if (region.childElementCount >= 3) break;
                    displayed.add(item.id);
                    show(item);
                }
                const result = await api("notifications", "/api/notifications/" + item.id + "/read",
                    { method: "PUT", token: account.token, quiet: true });
                if (!result.ok) break;
            }
        } finally {
            busy = false;
        }
    }
    setInterval(poll, 4000);
    document.addEventListener("visibilitychange", poll);
    return poll;
}
