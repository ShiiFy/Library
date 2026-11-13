const pick = (name, label, source, dependsOn) => ({ name, label, source, dependsOn });
const select = (name, label, values, defaultValue) => ({
    name, label, options: values.map(value => ({ value, label: String(value) })),
    defaultValue, numeric: typeof values[0] === "number",
});
const readerId = pick("readerId", "Читатель", "readers");
const bookId = pick("bookId", "Книга", "books");
const copyId = pick("copyId", "Экземпляр", "copies");
const activeLoan = pick("loanId", "Активная выдача", "activeLoans", "readerId");
const fineId = pick("fineId", "Штраф", "fines", "readerId");
const edition = pick("edition", "Издание", "newLibraryEditions");
const textField = (name, label, maxLength, extra = {}) => ({ name, label, maxLength, type: "text", ...extra });
const editionFields = [textField("title", "Название", 300), textField("author", "Автор", 200),
    textField("isbn", "ISBN (13 цифр)", 13, { pattern: "[0-9]{13}" })];
const demandId = textField("demandId", "Запрос", 36, { hidden: true });
const condition = select("condition", "Состояние книги", ["Хорошее", "Новое", "Удовлетворительное"], "Хорошее");
const inventorySeries = { "Абонемент": "АБ", "Читальный зал": "ЧЗ", "Детский фонд": "ДФ" };
const op = (label, method, path, access = "session", fields = [], body) => ({ label, method, path, access, fields, body });
const read = (label, path, access = "session", fields) => op(label, "GET", path, access, fields);
const write = (label, path, access, fields, body = values => values) => op(label, "POST", path, access, fields, body);
const patch = (label, path, access, fields, body) => op(label, "PUT", path, access, fields, body);
const action = (id, operation) => ({ id, ...operation });

function bookDetails({ title, author, isbn }) {
    return { title, author, isbn };
}

function inventoryNumber(series) {
    const serial = crypto.getRandomValues(new Uint32Array(1))[0].toString().padStart(10, "0");
    return `${inventorySeries[series]}-${serial}`;
}

export const services = [
    { key: "auth", name: "Auth", port: 7266, description: "Регистрация, вход и сессии", icon: "lock", group: "identity", operations: [
        read("Текущая учётная запись", "/api/auth/me"),
        read("Активные сессии", "/api/auth/sessions"),
    ] },
    { key: "readers", name: "Readers", port: 7257, description: "Профили читателей и доступ", icon: "user", group: "identity", operations: [
        read("Профиль читателя", "/api/readers/{readerId}", "session", [readerId]),
        read("Список читателей", "/api/readers?pageSize=10", "staff"),
    ] },
    { key: "catalog", name: "Catalog", port: 7260, description: "Каталог книг и изданий", icon: "book", group: "catalog", operations: [
        read("Список книг", "/api/books?pageSize=10", "public"),
        read("Карточка книги", "/api/books/{bookId}", "public", [bookId]),
        action("add-book", write("Добавить издание", "/api/books", "staff", [edition], (_, { edition }) => ({
            ...bookDetails(edition), genre: edition.genre,
        }))),
    ] },
    { key: "inventory", name: "Inventory", port: 7262, description: "Экземпляры и их состояние", icon: "box", group: "catalog", operations: [
        read("Список экземпляров", "/api/copies?pageSize=10", "public"),
        read("Состояние экземпляра", "/api/copies/{copyId}", "public", [copyId]),
        action("add-copy", write("Добавить экземпляр", "/api/copies", "staff", [
            bookId, select("inventorySeries", "Фонд", Object.keys(inventorySeries), "Абонемент"),
        ], values => ({ bookId: values.bookId, inventoryNumber: inventoryNumber(values.inventorySeries) }))),
    ] },
    { key: "reviews", name: "Reviews", port: 7261, description: "Отзывы и рейтинг книг", icon: "star", group: "catalog", operations: [
        read("Список отзывов", "/api/reviews?pageSize=10", "public"),
        read("Рейтинг книги", "/api/reviews/books/{bookId}/rating", "public", [bookId]),
        action("review", write("Оставить отзыв", "/api/reviews", "session", [
            bookId, readerId, select("rating", "Оценка от 1 до 5", [1, 2, 3, 4, 5], 5),
            { name: "text", label: "Ваш отзыв", type: "textarea", maxLength: 2000 },
        ])),
    ] },
    { key: "loans", name: "Loans", port: 7267, description: "Выдача, продление и возврат", icon: "transfer", group: "circulation", operations: [
        read("Мои выдачи", "/api/loans"),
        read("Выдачи читателя", "/api/loans?readerId={readerId}", "staff", [readerId]),
        action("issue", write("Выдать экземпляр", "/api/loans", "staff", [readerId, bookId, pick("copyId", "Экземпляр книги", "issuableCopies", "bookId")],
            values => ({ ...values, id: crypto.randomUUID() }))),
        action("collect-reservation", {
            ...write("Пользователь забрал книгу", "/api/loans", "staff",
                [readerId, bookId, pick("copyId", "Забронированный экземпляр", "issuableCopies", "bookId")],
                values => ({ ...values, id: crypto.randomUUID() })),
            submitLabel: "Подтвердить получение книги",
        }),
        action("renew", write("Продлить выдачу", "/api/loans/{loanId}/renew", "session", [readerId, activeLoan], () => ({ requestId: crypto.randomUUID() }))),
        action("return", write("Принять возврат", "/api/loans/{loanId}/return", "staff", [readerId, activeLoan], () => undefined)),
        action("lost", write("Отметить потерю", "/api/loans/{loanId}/lost", "staff", [readerId, activeLoan], () => undefined)),
    ] },
    { key: "reservations", name: "Reservations", port: 7268, description: "Брони и очередь ожидания", icon: "bookmark", group: "circulation", operations: [
        read("Мои брони", "/api/reservations"),
        action("queue", read("Очередь на книгу", "/api/reservations/books/{bookId}/queue", "staff", [bookId])),
        action("reserve", write("Забронировать книгу", "/api/reservations", "session", [bookId], values => ({ ...values, id: crypto.randomUUID() }))),
        action("offer", write("Назначить экземпляр", "/api/reservations/books/{bookId}/offer", "staff",
            [bookId, pick("copyId", "Свободный экземпляр книги", "availableCopies", "bookId")], values => ({ copyId: values.copyId }))),
        action("cancel-reservation", write("Отменить бронь", "/api/reservations/{reservationId}/cancel", "session",
            [readerId, pick("reservationId", "Бронь", "activeReservations", "readerId")], () => undefined)),
    ] },
    { key: "fines", name: "Fines", port: 7258, description: "Начисления и статус долга", icon: "receipt", group: "finance", operations: [
        read("Список штрафов", "/api/fines?pageSize=10"),
        read("Штрафы читателя", "/api/fines?readerId={readerId}&pageSize=10", "staff", [readerId]),
        read("Посмотреть штраф", "/api/fines/{fineId}", "session", [readerId, fineId]),
        action("fine", { ...write("Выписать штраф", "/api/fines", "staff", [
            readerId, pick("loanId", "Выдача без штрафа", "unfinedLoans", "readerId"),
            select("reason", "Причина", ["Просрочка возврата", "Потеря экземпляра", "Повреждение экземпляра"]),
            select("amount", "Сумма штрафа", [5, 10, 25, 50, 100, 500]),
        ]), submitLabel: "Выписать штраф" }),
    ] },
    { key: "payments", name: "Payments", port: 7259, description: "Учебная оплата штрафов", icon: "card", group: "finance", operations: [
        read("Список платежей", "/api/payments?pageSize=10"),
        ...[["pay", "Оплатить онлайн", "Online"], ["pay-cash", "Уже оплачено наличными", "Cash"]].map(([id, label, method]) =>
            action(id, { ...write(label, "/api/payments", "session", [
                readerId, pick("fineId", "Штраф", "payableFines", "readerId"),
                ...(method === "Online" ? [textField("testCard", "Введите номер учебной карты: 4242 4242 4242 4242", 19,
                    { pattern: "4242 ?4242 ?4242 ?4242" })] : []),
            ], values => ({ fineId: values.fineId, method, idempotencyKey: crypto.randomUUID() })),
            submitLabel: method === "Online" ? "Отправить учебную оплату" : "Сообщить об оплате наличными" })),
        action("reject-payment", write("Отклонить оплату", "/api/payments/{paymentId}/reject", "staff",
            [readerId, pick("paymentId", "Платёж", "pendingPayments", "readerId")], () => undefined)),
        action("confirm-payment", { ...write("Подтвердить платёж", "/api/payments/{paymentId}/confirm", "staff",
            [readerId, pick("paymentId", "Платёж к подтверждению", "pendingPayments", "readerId")], () => undefined),
        submitLabel: "Подтвердить платёж" }),
    ] },
    { key: "notifications", name: "Notifications", port: 7269, description: "Уведомления и отметки о прочтении", icon: "bell", group: "support", operations: [
        read("Входящие уведомления", "/api/notifications"),
        action("read-notification", patch("Отметить прочитанным", "/api/notifications/{notificationId}/read", "session",
            [pick("notificationId", "Непрочитанное уведомление", "unreadNotifications")], () => undefined)),
    ] },
    { key: "donations", name: "Donations", port: 7263, description: "Запросы библиотеки и дарение книг", icon: "gift", group: "support", operations: [
        read("Запросы библиотеки", "/api/book-demands?pageSize=10", "public"),
        read("Список пожертвований", "/api/donations?pageSize=10"),
        action("donate-book", write("Подарить книгу из каталога", "/api/donations", "session", [readerId, bookId, condition],
            (values, chosen) => ({ readerId: values.readerId, ...bookDetails(chosen.bookId), condition: values.condition }))),
        action("donate-edition", write("Предложить новое издание", "/api/donations", "session", [readerId, ...editionFields, textField("condition", "Состояние книги", 1000)])),
        action("request-edition", write("Запросить отсутствующую книгу", "/api/demand-submissions", "session", editionFields)),
        ...[["give-demand", "Передать в дар"], ["lend-demand", "Предоставить временно"]].map(([id, label]) =>
            action(id, write(label, "/api/donations", "session", [readerId, demandId, textField("condition", "Состояние книги и условия передачи", 900)],
                values => ({ ...values, title: "По запросу", author: "По запросу", condition: label + " · " + values.condition })))),
        ...[["approve", "Опубликовать"], ["reject", "Отклонить"]].map(([verb, label]) =>
            action(verb + "-demand", write(label, "/api/demand-submissions/{demandId}/" + verb, "staff", [demandId], () => undefined))),
        action("approve-donation", write("Одобрить дарение", "/api/donations/{donationId}/approve", "staff",
            [readerId, pick("donationId", "Заявка на дарение", "pendingDonations", "readerId")], () => ({}))),
        action("receive-donation", write("Принять книгу в фонд", "/api/donations/{donationId}/receive", "staff",
            [readerId, pick("donationId", "Одобренное пожертвование", "approvedDonations", "readerId")], () => undefined)),
    ] },
    { key: "recommendations", name: "Recommendations", port: 7264, description: "Рекомендации по интересам читателя", icon: "sparkle", group: "support", operations: [
        read("Подобрать книги", "/api/recommendations/readers/{readerId}", "session", [readerId]),
        action("preference", patch("Выбрать любимого автора", "/api/recommendations/readers/{readerId}/preferences", "session",
            [readerId, pick("preferredAuthor", "Любимый автор", "authors")], values => ({ preferredAuthor: values.preferredAuthor }))),
    ] },
    { key: "logging", name: "Logging", port: 7265, description: "Централизованные логи сервисов", icon: "list", group: "support", operations: [
        read("Последние записи", "/api/logs?pageSize=10", "staff"),
    ] },
];

export const serviceByKey = new Map(services.map(service => [service.key, service]));
export const actionById = new Map(services.flatMap(service => service.operations
    .filter(operation => operation.id).map(operation => [operation.id, { service, operation }])));
export const readiness = read("Проверить готовность", "/ready", "public");
