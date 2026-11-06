const id = (name, label) => ({ name, label, type: "uuid" });
const text = (name, label, maxLength) => ({ name, label, maxLength });
const readerId = id("readerId", "ID читателя");
const bookId = id("bookId", "ID книги");
const copyId = id("copyId", "ID экземпляра");
const loanId = id("loanId", "ID выдачи");
const reservationId = id("reservationId", "ID брони");
const fineId = id("fineId", "ID штрафа");
const paymentId = id("paymentId", "ID платежа");
const donationId = id("donationId", "ID пожертвования");
const isbn = { name: "isbn", label: "ISBN", pattern: "[0-9]{13}", maxLength: 13 };
const bookFields = [text("title", "Название", 300), text("author", "Автор", 200), isbn];
const op = (label, method, path, access = "session", fields = [], body) => ({ label, method, path, access, fields, body });
const read = (label, path, access = "session", fields) => op(label, "GET", path, access, fields);
const write = (label, path, access, fields, body = values => values) => op(label, "POST", path, access, fields, body);
const patch = (label, path, access, fields, body) => op(label, "PUT", path, access, fields, body);

export const services = [
    { key: "auth", name: "Auth", port: 7266, description: "Регистрация, вход и сессии", icon: "lock", group: "identity", operations: [
        read("Текущая учётная запись", "/api/auth/me"),
        read("Активные сессии", "/api/auth/sessions"),
    ] },
    { key: "readers", name: "Readers", port: 7257, description: "Профили читателей и доступ", icon: "user", group: "identity", operations: [
        read("Профиль читателя", "/api/readers/{readerId}", "session", [readerId]),
        read("Список читателей", "/api/readers?pageSize=10", "staff"),
    ] },
    { key: "catalog", name: "Catalog", port: 7260, description: "Каталог книг и изданий", icon: "book", group: "catalog", resultKey: "bookId", operations: [
        read("Список книг", "/api/books?pageSize=10", "public"),
        read("Карточка книги", "/api/books/{bookId}", "public", [bookId]),
        write("Добавить книгу", "/api/books", "staff", bookFields),
    ] },
    { key: "inventory", name: "Inventory", port: 7262, description: "Экземпляры и их состояние", icon: "box", group: "catalog", resultKey: "copyId", operations: [
        read("Список экземпляров", "/api/copies?pageSize=10", "public"),
        read("Состояние экземпляра", "/api/copies/{copyId}", "public", [copyId]),
        write("Добавить экземпляр", "/api/copies", "staff", [bookId, text("inventoryNumber", "Инвентарный номер", 80)]),
    ] },
    { key: "reviews", name: "Reviews", port: 7261, description: "Отзывы и рейтинг книг", icon: "star", group: "catalog", operations: [
        read("Список отзывов", "/api/reviews?pageSize=10", "public"),
        read("Рейтинг книги", "/api/reviews/books/{bookId}/rating", "public", [bookId]),
        write("Оставить отзыв", "/api/reviews", "session", [
            bookId, readerId, { name: "rating", label: "Оценка от 1 до 5", type: "number", min: 1, max: 5, defaultValue: 5 },
            { name: "text", label: "Текст отзыва", type: "textarea", maxLength: 2000 },
        ]),
    ] },
    { key: "loans", name: "Loans", port: 7267, description: "Выдача, продление и возврат", icon: "transfer", group: "circulation", resultKey: "loanId", operations: [
        read("Мои выдачи", "/api/loans"),
        read("Выдачи читателя", "/api/loans?readerId={readerId}", "staff", [readerId]),
        write("Выдать экземпляр", "/api/loans", "staff", [readerId, bookId, copyId], values => ({ ...values, id: crypto.randomUUID() })),
        write("Продлить выдачу", "/api/loans/{loanId}/renew", "session", [loanId], () => ({ requestId: crypto.randomUUID() })),
        write("Принять возврат", "/api/loans/{loanId}/return", "staff", [loanId], () => undefined),
        write("Отметить потерю", "/api/loans/{loanId}/lost", "staff", [loanId], () => undefined),
    ] },
    { key: "reservations", name: "Reservations", port: 7268, description: "Брони и очередь ожидания", icon: "bookmark", group: "circulation", resultKey: "reservationId", operations: [
        read("Мои брони", "/api/reservations"),
        read("Очередь на книгу", "/api/reservations/books/{bookId}/queue", "staff", [bookId]),
        write("Забронировать книгу", "/api/reservations", "session", [bookId], values => ({ ...values, id: crypto.randomUUID() })),
        write("Назначить экземпляр", "/api/reservations/books/{bookId}/offer", "staff", [bookId, copyId], values => ({ copyId: values.copyId })),
        write("Отменить бронь", "/api/reservations/{reservationId}/cancel", "session", [reservationId], () => undefined),
    ] },
    { key: "fines", name: "Fines", port: 7258, description: "Начисления и статус долга", icon: "receipt", group: "finance", resultKey: "fineId", operations: [
        read("Список штрафов", "/api/fines?pageSize=10"),
        read("Штрафы читателя", "/api/fines?readerId={readerId}&pageSize=10", "staff", [readerId]),
        read("Посмотреть штраф", "/api/fines/{fineId}", "session", [fineId]),
    ] },
    { key: "payments", name: "Payments", port: 7259, description: "Учебная оплата штрафов", icon: "card", group: "finance", resultKey: "paymentId", operations: [
        read("Список платежей", "/api/payments?pageSize=10"),
        write("Создать платёж", "/api/payments", "session", [fineId], values => ({ ...values, idempotencyKey: crypto.randomUUID() })),
        write("Подтвердить учебный платёж", "/api/payments/{paymentId}/confirm", "staff", [paymentId], () => undefined),
    ] },
    { key: "notifications", name: "Notifications", port: 7269, description: "Уведомления и отметки о прочтении", icon: "bell", group: "support", resultKey: "notificationId", operations: [
        read("Входящие уведомления", "/api/notifications"),
        patch("Отметить прочитанным", "/api/notifications/{notificationId}/read", "session", [id("notificationId", "ID уведомления")], () => undefined),
    ] },
    { key: "donations", name: "Donations", port: 7263, description: "Запросы библиотеки и дарение книг", icon: "gift", group: "support", resultKey: "donationId", operations: [
        read("Запросы библиотеки", "/api/book-demands?pageSize=10", "public"),
        read("Список пожертвований", "/api/donations?pageSize=10"),
        write("Предложить книгу", "/api/donations", "session", [readerId, ...bookFields, text("condition", "Состояние книги", 1000)]),
        write("Одобрить пожертвование", "/api/donations/{donationId}/approve", "staff", [donationId, bookId], values => ({ bookId: values.bookId })),
        write("Принять пожертвование", "/api/donations/{donationId}/receive", "staff", [donationId], () => undefined),
    ] },
    { key: "recommendations", name: "Recommendations", port: 7264, description: "Рекомендации по интересам читателя", icon: "sparkle", group: "support", operations: [
        read("Подобрать книги", "/api/recommendations/readers/{readerId}", "session", [readerId]),
        patch("Указать любимого автора", "/api/recommendations/readers/{readerId}/preferences", "session",
            [readerId, text("preferredAuthor", "Любимый автор", 200)], values => ({ preferredAuthor: values.preferredAuthor })),
    ] },
    { key: "logging", name: "Logging", port: 7265, description: "Централизованные логи сервисов", icon: "list", group: "support", operations: [
        read("Последние записи", "/api/logs?pageSize=10", "staff"),
    ] },
];

export const serviceByKey = new Map(services.map(service => [service.key, service]));
export const readiness = read("Проверить готовность", "/ready", "public");
