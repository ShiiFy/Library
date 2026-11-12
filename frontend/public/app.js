import { startNotifications } from "./notifications.js";
import { createApi, endpoint, errorMessage, printable } from "./api.js";
import { createSession } from "./session.js";
import { createChoiceLoader, emptyChoices, withStatus } from "./choices.js";
import { bookRoute, createLibraryPages, pageNames } from "./pages.js";
import { runIntegration, stages } from "./scenario.js";
import { actionById, readiness, serviceByKey, services } from "./services.js";

const paths = {
    grid: '<rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/>',
    workflow: '<rect x="3" y="3" width="6" height="6" rx="1.5"/><rect x="15" y="15" width="6" height="6" rx="1.5"/><path d="M6 9v6a3 3 0 0 0 3 3h6m-6-12h6a3 3 0 0 1 3 3v2"/>',
    list: '<path d="M9 6h12M9 12h12M9 18h12M3 6h1m-1 6h1m-1 6h1"/>',
    user: '<circle cx="12" cy="8" r="3.5"/><path d="M5 20v-1a5 5 0 0 1 5-5h4a5 5 0 0 1 5 5v1"/>',
    check: '<path d="m5 12 4 4L19 6"/>',
    alert: '<path d="M10.3 4.7a2 2 0 0 1 3.4 0l7.1 12a2 2 0 0 1-1.7 3H4.9a2 2 0 0 1-1.7-3zM12 9v4m0 3h.01"/>',
    clock: '<circle cx="12" cy="12" r="8.5"/><path d="M12 7.5V12l3 2"/>',
    refresh: '<path d="M20 7v5h-5M4 17v-5h5m-5 0a8 8 0 0 1 13.7-5.7L20 9m0 3a8 8 0 0 1-13.7 5.7L4 15"/>',
    arrow: '<path d="M4.5 12h14m-5-5 5 5-5 5"/>',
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
const diagnostics = new Map([
    ["/staff/diagnostics", "overview"],
    ["/staff/diagnostics/scenario", "scenario"],
    ["/staff/diagnostics/journal", "journal"],
]);
const sessionKey = "library-session-token";
let browserId = localStorage.getItem("library-browser-id");
if (!browserId) {
    browserId = crypto.randomUUID();
    localStorage.setItem("library-browser-id", browserId);
}
let user = null;
let demoProfiles = [];
let loadingProfiles = false;
let selected = null;
let pageAction = null;
let pendingAction = null;
let checking = false;
let operationBusy = false;
let operationForm = null;
let authBusy = false;
let view = null;
let route = "/";
let runController = null;
let lastCheck = null;
let runState = stages.map(() => ({ state: "pending" }));
const health = new Map();
const journal = [];
let journalPage = 1;
let journalTotal = 0;
let journalLoading = false;
let journalMessage = "";
let journalLoaded = false;
const journalPageSize = 50;
const session = createSession(createApi(() => {}), current => {
    if (!user) return;
    if (current?.userId === user.profile.id) user.token = current.accessToken;
    else if (!current) {
        user = null;
        renderAuth();
        setView({ scroll: false });
    }
});
const api = createApi(() => {}, session.resolve);
const pollNotifications = startNotifications(api, () => user);
const renderLibraryPage = createLibraryPages({ container: $("library-page"), api, el, iconElement, openAccount, openAction });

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
    const serviceKey = $("service-filter-name").value;
    const matches = services.filter(service => (
        (filter === "all" || healthState(service.key) === filter) &&
        (serviceKey === "all" || service.key === serviceKey)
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

function setView({ scroll = true } = {}) {
    pollNotifications();
    route = location.pathname.replace(/\/$/, "") || "/";
    if ((route === "/staff" || route.startsWith("/staff/")) && !isStaff()) {
        route = "/";
        history.replaceState(null, "", route);
    }
    if (route === "/reader/notifications") { route = "/reader"; history.replaceState(null, "", route); }
    view = diagnostics.get(route);
    $("page-message").textContent = "";
    $("diagnostic-nav").hidden = !view;
    for (const name of diagnostics.values()) $(`${name}-view`).hidden = name !== view;
    for (const link of document.querySelectorAll("[data-nav]")) {
        const root = link.dataset.nav;
        if (root === route || route.startsWith(`${root}/`)) link.setAttribute("aria-current", "page");
        else link.removeAttribute("aria-current");
    }
    for (const link of $("diagnostic-nav").querySelectorAll("a")) {
        if (link.pathname === route) link.setAttribute("aria-current", "page");
        else link.removeAttribute("aria-current");
    }
    const name = pageNames.get(route) ?? (bookRoute.test(route) ? "Карточка издания" : "Страница не найдена");
    $("breadcrumb").textContent = name;
    document.title = route === "/" ? "Библиотека «Лист»" : `${name} · Библиотека «Лист»`;
    renderLibraryPage(view ? null : route, user);
    if (view === "overview") {
        renderServices();
        if (!lastCheck) checkAll();
    }
    if (view === "journal") { renderJournal(); loadJournal(); }
    if (scroll) window.scrollTo(0, 0);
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
            const label = row.title ?? row.fullName ?? row.message ?? row.status ?? row.kind ?? "Запись";
            item.append(el("strong", "", label));
            const metadata = [row.author].filter(Boolean);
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

function journalAction(entry) {
    const match = /^(POST) \/?api\/reservations(.*?)\s+->\s+(\d+)$/.exec(entry.message);
    if (!match) return entry.message;
    const path = match[2].replace(/\/$/, "");
    const success = Number(match[3]) < 300;
    if (!path) return success ? "Бронь оформлена" : "Не удалось оформить бронь";
    if (path.endsWith("/cancel")) return success ? "Бронь отменена" : "Не удалось отменить бронь";
    if (path.endsWith("/offer")) return success ? "Предложение экземпляра обработано" : "Не удалось предложить экземпляр";
    return entry.message;
}

function renderJournal() {
    $("journal-count").textContent = String(journalTotal);
    $("clear-journal").disabled = journalLoading;
    $("journal-status").textContent = journalMessage || (journalLoading
        ? "Загружаем записи…" : "Обновляется автоматически каждые 3 секунды.");
    $("journal-page").textContent = `Страница ${journalPage} из ${Math.max(1, Math.ceil(journalTotal / journalPageSize))}`;
    $("journal-newer").disabled = journalLoading || journalPage === 1;
    $("journal-older").disabled = journalLoading || journalPage * journalPageSize >= journalTotal;
    const rows = journal.map(entry => {
        const row = el("button", "journal-row");
        row.dataset.logId = entry.id;
        row.type = "button";
        const status = el("span", "journal-status");
        status.append(pill(["Error", "Critical"].includes(entry.level) ? "error" : "ready", entry.level));
        const date = new Date(entry.createdAtUtc);
        row.append(el("span", "stamp", date.toLocaleString("ru-RU")),
            el("strong", "", entry.service.replace(/^Library\./, "").replace(/\.Api$/, "")),
            el("span", "", journalAction(entry)), status, iconElement("arrow", "row-arrow"));
        row.addEventListener("click", () => {
            $("response-detail").replaceChildren(
                el("h3", "", journalAction(entry)),
                el("p", "", entry.message),
                el("p", "helper-note", `Уровень ${entry.level} · ${date.toLocaleString("ru-RU")}`),
                el("p", "helper-note", `Идентификатор запроса ${entry.requestId || "не указан"}`));
            $("response-dialog").showModal();
        });
        return row;
    });
    $("journal-list").replaceChildren(...(rows.length ? rows
        : [el("p", "empty", journalLoaded ? "Сохранённых записей пока нет." : "Загружаем журнал сервера…")]));
}

async function loadJournal() {
    if (journalLoading || view !== "journal" || !isStaff()) return;
    const account = user;
    const activity = $("journal-activity").value;
    journalLoading = true;
    $("clear-journal").disabled = true;
    try {
        const result = await api("logging", `/api/logs?page=${journalPage}&pageSize=${journalPageSize}&activity=${encodeURIComponent(activity)}`, {
            token: account.token, quiet: true,
        });
        if (user !== account || view !== "journal" || activity !== $("journal-activity").value) return;
        if (!result.ok) throw new Error(errorMessage(result));
        if (!Array.isArray(result.data?.items)) throw new Error("Сервис журнала вернул некорректный ответ.");
        const changed = !journalLoaded || journalTotal !== result.data.totalCount ||
            journal.map(entry => entry.id).join() !== result.data.items.map(entry => entry.id).join();
        journalTotal = result.data.totalCount;
        if (journalPage > 1 && !result.data.items.length) {
            journalPage = Math.max(1, Math.ceil(journalTotal / journalPageSize));
            return;
        }
        journal.splice(0, journal.length, ...result.data.items);
        journalLoaded = true;
        journalMessage = "";
        if (changed) renderJournal();
    } catch (error) {
        if (user === account && view === "journal") {
            journalMessage = `Не удалось обновить журнал. ${error.message} Следующая попытка через 3 секунды.`;
        }
    } finally {
        journalLoading = false;
        if (user === account && view === "journal") {
            $("clear-journal").disabled = false;
            $("journal-status").textContent = journalMessage || "Обновляется автоматически каждые 3 секунды.";
            $("journal-newer").disabled = journalPage === 1;
            $("journal-older").disabled = journalPage * journalPageSize >= journalTotal;
        }
    }
}
function isStaff() {
    return ["admin", "librarian"].includes(user?.profile.role);
}

function openService(service) {
    pageAction = null;
    selected = service;
    $("service-title").textContent = service.name;
    $("service-port").textContent = `ПОРТ ${service.port}`;
    $("service-description").textContent = service.description;
    for (const id of ["service-description", "service-links", "operation-menu", "operation-endpoint"]) $(id).hidden = false;
    $("service-icon").className = `service-icon ${service.group}`;
    $("service-icon").innerHTML = icon(service.icon);
    $("service-state").replaceChildren(pill(healthState(service.key)));
    $("service-openapi").href = endpoint(service.key, "/openapi/v1.json");
    renderOperationMenu();
    $("service-dialog").showModal();
}

function openAction(id, fixed = {}) {
    const { service, operation } = actionById.get(id);
    if (!canRun(operation)) {
        if (operation.access === "staff") return;
        pendingAction = { id, fixed, route };
        openAccount();
        return;
    }
    selected = service;
    pageAction = { operation, fixed, route };
    $("service-title").textContent = operation.label;
    $("service-port").textContent = "БИБЛИОТЕКА «ЛИСТ»";
    $("service-icon").className = `service-icon ${service.group}`;
    $("service-icon").innerHTML = icon(service.icon);
    for (const id of ["service-description", "service-links", "operation-menu", "operation-endpoint"]) $(id).hidden = true;
    renderOperation();
    if (!$("service-dialog").open) $("service-dialog").showModal();
}

function renderOperationMenu() {
    $("operation-select").replaceChildren(...operations().map((operation, index) => {
        const option = el("option", "", operation.label);
        option.value = index;
        return option;
    }));
    $("operation-select").value = "0";
    renderOperation();
}

function operations() {
    return [...selected.operations.filter(canRun), readiness];
}

function currentOperation() {
    return pageAction?.operation ?? operations()[Number($("operation-select").value)];
}

function canRun(operation) {
    return operation.access === "public" || (operation.access === "staff" ? isStaff() : Boolean(user));
}

function setOptions(input, options, placeholder, value) {
    const prompt = el("option", "", placeholder);
    prompt.value = "";
    prompt.disabled = true;
    input.replaceChildren(prompt, ...options.map(item => {
        const option = el("option", "", item.label);
        option.value = item.value;
        return option;
    }));
    input.value = options.some(item => String(item.value) === String(value)) ? String(value) : "";
}

function renderOperation() {
    const operation = currentOperation();
    operationForm?.controller?.abort();
    const context = { operation, account: user, pageAction, fields: new Map() };
    operationForm = context;
    $("operation-result").replaceChildren();
    $("operation-endpoint").replaceChildren(el("span", "verb", operation.method), el("code", "", operation.path));
    $("operation-run-label").textContent = operation.submitLabel ?? (pageAction ? operation.label : "Выполнить");
    $("refresh-choices").hidden = !operation.fields.some(field => field.source);
    const fields = operation.fields.map(field => {
        const label = el("label", "field", field.label);
        const input = el(field.type === "textarea" ? "textarea" : field.type === "text" ? "input" : "select");
        const fixed = pageAction?.fixed[field.name] ?? (pageAction && field.name === "readerId" && operation.access === "session" ? user?.profile.id : undefined);
        const state = { field, input, label, fixed, items: new Map(), version: 0 };
        context.fields.set(field.name, state);
        input.name = field.name;
        input.required = true;
        label.append(input);
        if (field.source) {
            input.setAttribute("aria-label", field.label);
            state.note = el("span", "choice-note");
            state.note.id = `choice-note-${field.name}`;
            state.note.setAttribute("aria-live", "polite");
            input.setAttribute("aria-describedby", state.note.id);
            label.append(state.note);
        } else {
            if (field.type === "text") {
                input.maxLength = field.maxLength;
                if (field.pattern) input.pattern = field.pattern;
                if (fixed !== undefined) { input.value = fixed; input.readOnly = true; label.hidden = field.hidden === true; }
                input.addEventListener("input", updateOperationAccess);
            } else if (field.type === "textarea") {
                input.rows = 4;
                input.maxLength = field.maxLength;
                input.placeholder = "Напишите, что вы думаете о книге";
                input.addEventListener("input", updateOperationAccess);
            } else {
                setOptions(input, field.options, "Выберите вариант", field.defaultValue);
            }
        }
        return label;
    });
    $("operation-fields").replaceChildren(...fields);
    refreshChoices(context);
}

function refreshChoices(context) {
    context.controller?.abort();
    const controller = new AbortController();
    context.controller = controller;
    context.load = createChoiceLoader(api, user, isStaff(), controller.signal);
    const sources = [...context.fields.values()].filter(state => state.field.source);
    const previous = Object.fromEntries(sources.map(state => [state.field.name, state.input.value]));
    for (const state of sources) {
        state.label.hidden = false;
        state.input.hidden = false;
        state.input.disabled = true;
        state.note.textContent = "";
        state.note.classList.remove("error", "fixed-value");
        state.items.clear();
        setOptions(state.input, [], "Загрузка…");
    }
    if (canRun(context.operation)) {
        for (const state of sources.filter(item => !item.field.dependsOn)) loadChoices(context, state, previous);
    }
    updateOperationAccess();
}

async function loadChoices(context, state, previous = {}) {
    const { field, input, note, label, fixed } = state;
    const controller = context.controller;
    const version = ++state.version;
    const parent = field.dependsOn ? context.fields.get(field.dependsOn) : null;
    input.hidden = false;
    label.hidden = false;
    input.disabled = true;
    state.items.clear();
    note.classList.remove("error", "fixed-value");
    note.textContent = "";
    if (parent && !parent.input.value) {
        setOptions(input, [], `Сначала выберите поле «${parent.field.label}»`);
        updateOperationAccess();
        return;
    }
    setOptions(input, [], "Загрузка…");
    updateOperationAccess();

    try {
        const options = await context.load(field.source, parent?.input.value, parent?.items.get(parent.input.value));
        if (controller.signal.aborted || state.version !== version) return;
        state.items = new Map(options.map(option => [String(option.value), option.item]));
        const ownReader = field.name === "readerId" && !isStaff() ? user?.profile.id : "";
        const available = fixed === undefined ? options : options.filter(item => String(item.value) === String(fixed));
        const defaultValue = fixed ?? (ownReader || previous[field.name] || (pageAction && available.length === 1 ? available[0].value : ""));
        setOptions(input, available, available.length ? "Выберите из списка" : "Нет вариантов", defaultValue);
        input.disabled = !available.length;
        if (fixed !== undefined && available.length) {
            input.hidden = true;
            label.hidden = field.name === "readerId" && context.account?.profile.id === fixed;
            note.classList.add("fixed-value");
            note.textContent = available[0].label;
        } else if (!available.length) {
            note.textContent = fixed !== undefined && options.length
                ? "Выбранная запись больше недоступна. Обновите страницу и проверьте её состояние."
                : emptyChoices[field.source];
        }
    } catch (error) {
        if (controller.signal.aborted || state.version !== version) return;
        setOptions(input, [], "Список недоступен");
        label.hidden = false;
        note.textContent = error.message;
        note.classList.add("error");
    }
    loadDependents(context, field.name, previous);
}

function loadDependents(context, name, previous) {
    for (const state of context.fields.values()) {
        if (state.field.dependsOn === name) loadChoices(context, state, previous);
    }
    updateOperationAccess();
}

function updateOperationAccess() {
    if (!operationForm) return;
    const { operation, fields } = operationForm;
    const allowed = canRun(operation);
    const missingChoice = [...fields.values()].some(state => state.input.disabled || !state.input.value.trim());
    $("operation-run").disabled = operationBusy || !allowed || missingChoice;
    $("refresh-choices").disabled = operationBusy || !allowed;
    $("operation-select").disabled = operationBusy;
}

async function runOperation(event) {
    event.preventDefault();
    if (operationBusy || $("operation-run").disabled) return;
    const service = selected;
    const context = operationForm;
    const { operation } = context;
    const form = new FormData(event.currentTarget);
    const values = Object.fromEntries(operation.fields.map(field => {
        const value = String(form.get(field.name) ?? "").trim();
        return [field.name, field.numeric && value !== "" ? Number(value) : value];
    }));
    if (Object.values(values).some(value => value === "")) {
        $("operation-result").replaceChildren(el("p", "result-error", "Заполните поля операции."));
        return;
    }
    const path = operation.path.replace(/\{(\w+)\}/g, (_, name) => encodeURIComponent(values[name]));
    operationBusy = true;
    updateOperationAccess();
    $("operation-result").replaceChildren(el("p", "", "Ожидаем ответ сервиса…"));
    try {
        const chosen = Object.fromEntries([...context.fields].map(([name, state]) => [name, state.items.get(String(values[name]))]));
        const record = await api(service.key, path, { method: operation.method, body: operation.body?.(values, chosen), token: operation.access === "public" ? undefined : context.account?.token });
        if (path === "/ready") {
            health.set(service.key, record);
            lastCheck = new Date();
            renderServices();
        }
        if (context.pageAction) {
            if (operationForm === context && $("service-dialog").open && (!record.ok || operation.method === "GET")) {
                renderActionResult(record);
            } else if (record.ok && context.account === user && context.pageAction.route === route) {
                if (operationForm === context) $("service-dialog").close();
                renderLibraryPage(route, user);
                const message = operation.id === "offer" && !record.data?.reservationId ? "В очереди нет активных броней."
                    : operation.id === "pay" ? "Платёж создан. Библиотекарь может подтвердить его в рабочем разделе."
                        : "Готово. Данные на странице обновлены.";
                $("page-message").textContent = message;
            }
        } else if (operationForm === context && $("service-dialog").open) {
            renderResult($("operation-result"), record);
            if (record.ok && operation.method !== "GET") refreshChoices(context);
        }
    } finally {
        operationBusy = false;
        updateOperationAccess();
    }
}

function renderActionResult(record) {
    const container = $("operation-result");
    if (!record.ok) {
        container.replaceChildren(el("p", "result-error", errorMessage(record)));
        return;
    }
    const queue = record.data;
    container.replaceChildren(el("p", "", queue.length ? `Броней в очереди · ${queue.length}` : "На эту книгу пока нет броней."));
    if (queue.length) {
        const rows = el("ul", "result-list");
        rows.append(...queue.map(item => el("li", "", `№ ${item.queueNumber} · ${withStatus(item)}`)));
        container.append(rows);
    }
}

function renderDemoProfiles() {
    $("demo-profiles").replaceChildren(...demoProfiles.map(profile => {
        const button = el("button", "button button-outline demo-profile");
        const name = el("span");
        name.append(el("strong", "", profile.name), el("small", "", roleNames[profile.role]));
        button.type = "button";
        button.disabled = authBusy;
        button.append(iconElement(profile.role === "admin" ? "shield" : "user"), name, iconElement("arrow"));
        button.addEventListener("click", () => loginDemo(profile));
        return button;
    }));
}

async function loadDemoProfiles() {
    if (demoProfiles.length || loadingProfiles) return;
    loadingProfiles = true;
    $("auth-message").textContent = "Загружаем профили…";
    try {
        const response = await fetch("/demo/profiles.json", { cache: "no-store" });
        if (!response.ok) throw new Error("Демонстрационные профили ещё не подготовлены.");
        const profiles = await response.json();
        demoProfiles = profiles.filter(profile => /^[a-z]+$/.test(profile.key) &&
            typeof profile.name === "string" && ["reader", "admin"].includes(profile.role));
        if (!demoProfiles.length) throw new Error("Список демонстрационных профилей пуст.");
        $("auth-message").textContent = "";
        renderDemoProfiles();
    } catch (error) {
        $("auth-message").textContent = error.message;
    } finally {
        loadingProfiles = false;
    }
}

function renderAuth() {
    const staff = isStaff();
    $("account-label").textContent = user?.profile.fullName ?? "Войти";
    $("register-open").hidden = Boolean(user);
    $("auth-guest").hidden = Boolean(user);
    $("auth-session").hidden = !user;
    $("logout").disabled = authBusy || Boolean(runController);
    for (const node of document.querySelectorAll("[data-staff]")) node.hidden = !staff;
    $("scenario-summary").hidden = !staff;
    $("overview-grid").classList.toggle("with-scenario", staff);
    $("scenario-access").textContent = staff ? `Вы вошли с ролью «${roleNames[user.profile.role]}».` : "";
    if (user) {
        const { profile } = user;
        $("session-summary").replaceChildren(el("strong", "", profile.fullName),
            el("p", "", roleNames[profile.role] ?? profile.role));
    }
    updateOperationAccess();
}

function openAccount() {
    renderAuth();
    if (!$("auth-dialog").open) $("auth-dialog").showModal();
    if (!user) loadDemoProfiles();
}

let registering = false;
function credentialsMode(register) {
    registering = register;
    const fields = $("credentials-form").elements;
    $("name-field").hidden = !register;
    fields.fullName.required = register;
    fields.password.minLength = register ? 12 : 1;
    fields.password.autocomplete = register ? "new-password" : "current-password";
    $("credentials-submit").textContent = register ? "Зарегистрироваться" : "Войти";
    $("auth-switch").textContent = register ? "У меня уже есть аккаунт" : "Создать аккаунт";
    $("credentials-status").textContent = register ? "Пароль — от 12 символов." : "";
}
$("register-open").addEventListener("click", () => { openAccount(); credentialsMode(true); });
$("auth-switch").addEventListener("click", () => credentialsMode(!registering));
$("credentials-form").addEventListener("submit", async event => {
    event.preventDefault();
    if (authBusy) return;
    const fields = event.currentTarget.elements;
    const email = fields.email.value.trim();
    const password = fields.password.value;
    authBusy = true;
    $("credentials-submit").disabled = true;
    try {
        if (registering) {
            const created = await api("auth", "/api/auth/register", {method:"POST", body:{email,password,fullName:fields.fullName.value.trim()}});
            if (!created.ok) throw new Error(errorMessage(created));
            credentialsMode(false);
        }
        const login = await api("auth", "/api/auth/login", {method:"POST", requestHeaders:{"X-Library-Device":browserId}, body:{email,password,device:"browser:"+browserId}});
        if (!login.ok) throw new Error(errorMessage(login));
        const identity = await api("auth", "/api/auth/me", {token:login.data.accessToken});
        if (!identity.ok) throw new Error(errorMessage(identity));
        fields.password.value = "";
        setUser(login.data.accessToken, identity.data, login.data);
        const next = pendingAction;
        pendingAction = null;
        renderAuth();
        $("auth-dialog").close();
        setView({scroll:false});
        if (next?.route === route) openAction(next.id, next.fixed);
    } catch (error) {
        $("credentials-status").textContent = error.message;
    } finally {
        authBusy = false;
        $("credentials-submit").disabled = false;
    }
});
async function loginDemo(profile) {
    if (authBusy || user) return;
    authBusy = true;
    renderDemoProfiles();
    $("auth-message").textContent = "Ожидаем ответ Auth…";
    try {
        const login = await api("auth", `/api/auth/demo/${profile.key}`, {
            method: "POST", requestHeaders: { "X-Library-Demo": "local", "X-Library-Device": browserId },
        });
        if (!login.ok) throw new Error(errorMessage(login));
        const identity = await api("auth", "/api/auth/me", { token: login.data.accessToken });
        if (!identity.ok) throw new Error(errorMessage(identity));
        setUser(login.data.accessToken, identity.data, login.data);
        $("auth-message").textContent = "Вход выполнен.";
        renderAuth();
        const next = pendingAction;
        pendingAction = null;
        $("auth-dialog").close();
        setView({ scroll: false });
        if (next?.route === route) openAction(next.id, next.fixed);
    } catch (error) {
        $("auth-message").textContent = error.message;
    } finally {
        authBusy = false;
        renderDemoProfiles();
        renderAuth();
    }
}

async function logout() {
    if (!user || authBusy || runController) return;
    authBusy = true;
    renderAuth();
    const result = await api("auth", "/api/auth/logout", { method: "POST", token: user.token });
    if (result.ok || result.status === 401) {
        user = null;
        session.clear();
        sessionStorage.removeItem(sessionKey);
        journal.length = 0;
        journalPage = 1; journalTotal = 0; journalLoaded = false; journalMessage = "";
        runState = stages.map(() => ({ state: "pending" }));
        $("scenario-status").textContent = "Ожидает запуска";
        renderScenario();
        $("auth-message").textContent = "Вы вышли из учётной записи.";
        $("auth-dialog").close();
        setView({ scroll: false });
    } else {
        $("auth-message").textContent = errorMessage(result);
    }
    authBusy = false;
    renderAuth();
}

function setUser(token, identity, tokens) {
    user = { token, profile: { ...identity, role: identity.role.toLowerCase() } };
    if (tokens) session.save(tokens);
    sessionStorage.removeItem(sessionKey);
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
    if (runController || authBusy || !isStaff()) return;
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
window.addEventListener("popstate", () => setView());
document.addEventListener("click", event => {
    const link = event.target.closest("a[data-route]");
    if (!link || event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    if (location.pathname !== link.pathname) history.pushState(null, "", link.pathname);
    setView();
    $("main").focus({ preventScroll: true });
});
$("check-all").addEventListener("click", checkAll);
$("service-filter-name").append(...services.map(service => {
    const option = el("option", "", service.name);
    option.value = service.key;
    return option;
}));
$("service-filter-name").addEventListener("change", renderServices);
$("service-filter").addEventListener("change", renderServices);
$("operation-select").addEventListener("change", renderOperation);
$("operation-form").addEventListener("submit", runOperation);
$("operation-fields").addEventListener("change", event => loadDependents(operationForm, event.target.name));
$("refresh-choices").addEventListener("click", () => refreshChoices(operationForm));
$("service-dialog").addEventListener("close", () => {
    if ($("service-dialog").open) return;
    operationForm?.controller?.abort();
    operationForm = null;
    pageAction = null;
});
$("auth-dialog").addEventListener("close", () => {
    if (!$("auth-dialog").open) pendingAction = null;
});
$("account").addEventListener("click", () => { credentialsMode(false); openAccount(); });
$("scenario-account").addEventListener("click", openAccount);
$("logout").addEventListener("click", logout);
$("run-scenario").addEventListener("click", startScenario);
$("stop-scenario").addEventListener("click", () => { runController?.abort(); renderScenario(); });
$("clear-journal").addEventListener("click", () => loadJournal());
$("journal-newer").addEventListener("click", () => { journalPage = Math.max(1, journalPage - 1); loadJournal(); });
$("journal-older").addEventListener("click", () => { journalPage++; loadJournal(); });
$("journal-activity").addEventListener("change", () => {
    journalPage = 1;
    journalLoaded = false;
    journal.splice(0);
    journalTotal = 0;
    renderJournal();
    loadJournal();
});
setInterval(loadJournal, 3000);
document.addEventListener("visibilitychange", () => { if (!document.hidden) loadJournal(); });

const legacyRoutes = { "#overview": "/", "#scenario": "/staff/diagnostics/scenario", "#journal": "/staff/diagnostics/journal" };
if (location.pathname === "/" && Object.hasOwn(legacyRoutes, location.hash)) history.replaceState(null, "", legacyRoutes[location.hash]);
const savedToken = session.read()?.accessToken || sessionStorage.getItem(sessionKey);
if (savedToken) {
    const identity = await api("auth", "/api/auth/me", { token: savedToken, quiet: true });
    if (identity.ok) setUser(session.read()?.accessToken || savedToken, identity.data);
    else if (identity.status === 401) { session.clear(); sessionStorage.removeItem(sessionKey); }
}
renderAuth();
renderScenario();
setView();








