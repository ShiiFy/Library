import { errorMessage } from "./api.js";
import { serviceByKey } from "./services.js";

function check(condition, message) {
    if (!condition) throw new Error(message);
}

function delay(ms, signal) {
    return new Promise((resolve, reject) => {
        const timer = setTimeout(() => {
            signal.removeEventListener("abort", abort);
            resolve();
        }, ms);
        function abort() {
            clearTimeout(timer);
            reject(signal.reason);
        }
        signal.addEventListener("abort", abort, { once: true });
        if (signal.aborted) abort();
    });
}

async function waitFor(signal, description, probe) {
    const deadline = performance.now() + 45_000;
    do {
        signal.throwIfAborted();
        const found = await probe();
        if (found) return found;
        await delay(800, signal);
    } while (performance.now() < deadline);
    throw new Error(`Истекло время ожидания. ${description}`);
}

async function createReader(call, tag, suffix) {
    const email = `qa-${tag}-${suffix}@example.test`;
    const password = crypto.randomUUID();
    const reader = await call("auth", "/api/auth/register", {
        body: { email, password, fullName: suffix === 1 ? "Денис Котов" : "Наталья Белова" }, expected: 201,
    });
    const login = await call("auth", "/api/auth/login", { body: { email, password, device: "Library QA" } });
    const profile = await call("readers", `/api/readers/${reader.id}`, { token: login.accessToken });
    check(profile.id === reader.id, "Идентификатор профиля не совпал с учётной записью Auth.");
    return { id: reader.id, token: login.accessToken };
}

export const stages = [
    {
        title: "Вход и профиль", services: "Auth · Readers",
        async run(context) {
            const { call, tag, staff } = context;
            const actor = await call("auth", "/api/auth/me", { token: staff });
            check(["admin", "librarian"].includes(actor.role), "Для прогона требуется роль сотрудника.");
            context.reader = await createReader(call, tag, 1);
            context.nextReader = await createReader(call, tag, 2);
            return "Auth создал две учётные записи. Readers вернул связанные профили.";
        },
    },
    {
        title: "Книга, экземпляр и отзыв", services: "Catalog · Inventory · Reviews",
        async run(context) {
            const { call, tag, staff, reader } = context;
            const isbn = `9${Array.from(crypto.getRandomValues(new Uint8Array(12)), value => value % 10).join("")}`;
            const book = await call("catalog", "/api/books", {
                token: staff, expected: 201, body: { title: "Обломов", author: "Иван Гончаров", isbn, genre: "Реализм" },
            });
            const copy = await call("inventory", "/api/copies", {
                token: staff, expected: 201, body: { bookId: book.id, inventoryNumber: `QA-${tag}-A` },
            });
            const review = await call("reviews", "/api/reviews", {
                token: reader.token, expected: 201, body: { bookId: book.id, readerId: reader.id, rating: 5, text: "Тёплая история с неожиданным финалом." },
            });
            check(copy.bookId === book.id && review.bookId === book.id && review.rating === 5,
                "Экземпляр или отзыв не связался с созданной книгой.");
            await call("reviews", `/api/reviews/books/${book.id}/rating`);
            Object.assign(context, { book, copy });
            return "Издание, экземпляр и оценка 5 связаны через один ID книги.";
        },
    },
    {
        title: "Бронь, выдача и возврат", services: "Reservations · Loans · Inventory",
        async run(context) {
            const { call, signal, staff, reader, nextReader, book, copy } = context;
            const reserve = token => call("reservations", "/api/reservations", {
                token, body: { id: crypto.randomUUID(), bookId: book.id },
            });
            const reservation = await reserve(reader.token);
            await call("reservations", `/api/reservations/books/${book.id}/offer`, { token: staff, body: { copyId: copy.id } });
            const held = await call("inventory", `/api/copies/${copy.id}`);
            check(held.status === "Reserved" && held.operationId === reservation.id, "Inventory не связал экземпляр с бронью.");
            const loan = await call("loans", "/api/loans", {
                token: staff, body: { id: crypto.randomUUID(), bookId: book.id, copyId: copy.id, readerId: reader.id },
            });
            context.loanTrace = context.lastRequest.requestId;
            const issued = await call("inventory", `/api/copies/${copy.id}`);
            check(issued.status === "OnLoan" && issued.operationId === loan.id, "Inventory не зафиксировал выдачу.");
            const next = await reserve(nextReader.token);
            await call("loans", `/api/loans/${loan.id}/renew`, { token: reader.token, body: { requestId: crypto.randomUUID() }, expected: 409 });
            await call("loans", `/api/loans/${loan.id}/return`, { method: "POST", token: staff });
            await waitFor(signal, "Следующий читатель не получил бронь после возврата.", async () => {
                const reservations = await call("reservations", "/api/reservations", { token: nextReader.token, quiet: true });
                return reservations.some(item => item.id === next.id && item.status === "ready");
            });
            const reassigned = await call("inventory", `/api/copies/${copy.id}`);
            check(reassigned.status === "Reserved" && reassigned.operationId === next.id, "Inventory не переназначил возвращённый экземпляр.");
            await call("reservations", `/api/reservations/${next.id}/cancel`, { method: "POST", token: nextReader.token });
            return "Возвращённый экземпляр перешёл следующему читателю. Продление при очереди отклонено.";
        },
    },
    {
        title: "Штраф, оплата и уведомления", services: "Fines · Payments · Notifications",
        async run(context) {
            const { call, signal, tag, staff, reader, book } = context;
            const copy = await call("inventory", "/api/copies", {
                token: staff, expected: 201, body: { bookId: book.id, inventoryNumber: `QA-${tag}-B` },
            });
            const loan = await call("loans", "/api/loans", {
                token: staff, body: { id: crypto.randomUUID(), bookId: book.id, copyId: copy.id, readerId: reader.id },
            });
            await call("loans", `/api/loans/${loan.id}/lost`, { method: "POST", token: staff });
            const fine = await waitFor(signal, "Fines не получил начисление за потерю.", async () => {
                const fines = await call("fines", "/api/fines", { token: reader.token, quiet: true });
                return fines.items.find(item => item.loanId === loan.id);
            });
            const payment = await call("payments", "/api/payments", {
                token: reader.token, expected: 201, body: { fineId: fine.id, idempotencyKey: crypto.randomUUID() },
            });
            const confirmed = await call("payments", `/api/payments/${payment.id}/confirm`, { method: "POST", token: staff });
            const settled = await call("fines", `/api/fines/${fine.id}`, { token: reader.token });
            check(confirmed.status === "Succeeded" && settled.status === "Paid", "Платёж не погасил штраф.");
            await waitFor(signal, "Inventory не отметил экземпляр потерянным.", async () => {
                const item = await call("inventory", `/api/copies/${copy.id}`, { quiet: true });
                return item.status === "Lost";
            });
            const inbox = await waitFor(signal, "Не пришли все три уведомления.", async () => {
                const items = await call("notifications", "/api/notifications", { token: reader.token, quiet: true });
                const kinds = new Set(items.map(item => item.kind));
                return ["reservationReady", "fineCharged", "paymentSucceeded"].every(kind => kinds.has(kind)) && items;
            });
            await call("notifications", `/api/notifications/${inbox[0].id}/read`, { method: "PUT", token: reader.token });
            return "Штраф погашен учебным платежом. Получены уведомления о брони, штрафе и платеже.";
        },
    },
    {
        title: "Дарение, рекомендации и логи", services: "Donations · Recommendations · Logging",
        async run(context) {
            const { call, signal, staff, reader, book, loanTrace } = context;
            const bookInfo = { title: book.title, author: book.author, isbn: book.isbn };
            const demand = await call("donations", "/api/book-demands", { token: staff, expected: 201, body: bookInfo });
            const donation = await call("donations", "/api/donations", {
                token: reader.token, expected: 201, body: { ...bookInfo, readerId: reader.id, demandId: demand.id, condition: "Хорошее" },
            });
            await call("donations", `/api/donations/${donation.id}/approve`, { token: staff, body: { bookId: book.id } });
            const received = await call("donations", `/api/donations/${donation.id}/receive`, { method: "POST", token: staff });
            const donatedCopy = await call("inventory", `/api/copies/${received.copyId}`);
            check(received.status === "Received" && donatedCopy.bookId === book.id, "Пожертвование не пополнило фонд.");
            const recommendationsPath = `/api/recommendations/readers/${reader.id}`;
            await call("recommendations", `${recommendationsPath}/preferences`, {
                method: "PUT", token: reader.token, body: { preferredAuthor: book.author },
            });
            const suggestions = await call("recommendations", recommendationsPath, { token: reader.token });
            check(Array.isArray(suggestions) && !suggestions.some(item => item.bookId === book.id),
                "Рекомендации не учли историю выдачи.");
            check(loanTrace, "Ответ Loans не содержит идентификатор запроса.");
            const logPath = `/api/logs?source=loans&requestId=${encodeURIComponent(loanTrace)}`;
            await waitFor(signal, "Запрос на выдачу не появился в Logging.", async () => {
                const logs = await call("logging", logPath, { token: staff, quiet: true });
                return logs.totalCount > 0;
            });
            await call("logging", logPath, { token: staff });
            return "Пожертвование пополнило фонд, рекомендации учли выдачу, Logging сохранил запрос.";
        },
    },
];

export async function runIntegration({ api, staff, signal, onStage }) {
    const tag = `${Date.now()}-${crypto.randomUUID().slice(0, 6)}`;
    const context = { tag, staff, signal, lastRequest: null };
    context.call = async (service, path, { expected = 200, body, method = body === undefined ? "GET" : "POST", ...options } = {}) => {
        signal.throwIfAborted();
        const response = await api(service, path, { ...options, method, body, signal, expectedStatus: expected });
        if (response.status !== expected || response.error) {
            throw new Error(`${serviceByKey.get(service).name} · ${method} ${path} · ${errorMessage(response)}`);
        }
        context.lastRequest = response;
        return response.data;
    };
    for (const [index, stage] of stages.entries()) {
        signal.throwIfAborted();
        onStage(index, "running", "Выполняются запросы к API…");
        try {
            const message = await stage.run(context);
            onStage(index, "ready", message);
        } catch (error) {
            onStage(index, signal.aborted ? "stopped" : "error", signal.aborted ? "Прогон остановлен." : error.message);
            throw error;
        }
    }
}
