import { notificationText } from "./presentation.js";
import { errorMessage } from "./api.js";
import demoCatalog from "./demo-catalog.json" with { type: "json" };

const date = new Intl.DateTimeFormat("ru-RU", { dateStyle: "short", timeStyle: "short" });
const money = new Intl.NumberFormat("ru-RU", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const statuses = {
    available: "Свободен", reserved: "Забронирован", onloan: "На руках", active: "На руках",
    returned: "Возвращён", lost: "Потерян", waiting: "В очереди", ready: "Готова к выдаче",
    unpaid: "К оплате", paid: "Оплачен", cancelled: "Отменён", pendingsettlement: "Ожидает подтверждения",
    confirming: "Подтверждается", pending: "На рассмотрении", approved: "Одобрено", receiving: "Принимается",
    collected: "Выдана", expired: "Срок истёк", rejected: "Отклонено", received: "Принято",
    succeeded: "Проведён", failed: "Ошибка оплаты", delivered: "Доставлено", suppressed: "Отключено",
};

export const emptyChoices = {
    readers: "Читатели ещё не зарегистрированы.",
    books: "Каталог пока пуст.",
    newLibraryEditions: "Все доступные издания уже есть в каталоге.",
    copies: "В фонде пока нет экземпляров.",
    issuableCopies: "У этой книги нет свободных или забронированных экземпляров.",
    availableCopies: "У этой книги нет свободных экземпляров.",
    activeLoans: "У выбранного читателя нет активных выдач.",
    unfinedLoans: "Выдач без штрафа нет. Оформите выдачу в разделе «Выдача и возврат».",
    activeReservations: "У выбранного читателя нет действующих броней.",
    fines: "У выбранного читателя нет штрафов.",
    payableFines: "Нет неоплаченных штрафов без платёжной заявки.",
    pendingPayments: "Нет платежей к подтверждению. Сначала создайте платёж.",
    unreadNotifications: "У вас нет непрочитанных уведомлений.",
    pendingDonations: "У выбранного читателя нет заявок на рассмотрении.",
    approvedDonations: "У выбранного читателя нет одобренных пожертвований.",
    donationBooks: "Такого издания нет в каталоге. Сначала добавьте его в разделе «Книжный фонд».",
    authors: "Авторы появятся после пополнения каталога.",
};

function label(...parts) {
    return parts.filter(Boolean).join(" · ");
}

export function shortDate(value) {
    const timestamp = value && Date.parse(value);
    return timestamp ? date.format(timestamp) : "";
}

function state(row) {
    return row.status?.toLowerCase();
}

export function withStatus(row) {
    return statuses[state(row)] ?? row.status;
}

function asOption(item, title) {
    return { value: item.id, label: title, item };
}

export function createListLoader(api, token, signal) {
    const cache = new Map();

    async function list(service, path, query, { paged = true, publicRead = false } = {}) {
        const params = new URLSearchParams(query);
        if (paged) params.set("pageSize", "100");
        const key = `${service}:${path}?${params}`;
        if (!cache.has(key)) {
            const request = (async () => {
                const rows = [];
                for (let page = 1; ; page++) {
                    if (paged) params.set("page", String(page));
                    const address = params.size ? `${path}?${params}` : path;
                    const response = await api(service, address, { token: publicRead ? undefined : token, quiet: true, signal });
                    if (!response.ok) throw new Error(errorMessage(response));
                    const data = response.data;
                    if (!paged && Array.isArray(data)) return data;
                    if (!Array.isArray(data?.items) || !Number.isSafeInteger(data.totalCount)) {
                        throw new Error("Сервис вернул список в неожиданном формате.");
                    }
                    rows.push(...data.items);
                    if (rows.length >= data.totalCount || data.items.length === 0) {
                        return [...new Map(rows.map(item => [item.id, item])).values()];
                    }
                }
            })();
            cache.set(key, request);
            request.catch(() => cache.delete(key));
        }
        return cache.get(key);
    }

    return list;
}

export function createChoiceLoader(api, user, staff, signal) {
    const list = createListLoader(api, user?.token, signal);
    const books = () => list("catalog", "/api/books", undefined, { publicRead: true });
    const fines = readerId => list("fines", "/api/fines", { readerId });
    const payments = readerId => list("payments", "/api/payments", { readerId });
    const bookTitles = async () => new Map((await books().catch(() => [])).map(book => [book.id, book.title]));

    return async (source, parent, parentItem) => {
        switch (source) {
            case "readers": {
                if (!staff) return user ? [asOption(user.profile, label(user.profile.fullName, "мой профиль"))] : [];
                const readers = await list("readers", "/api/readers");
                return readers.map(reader => asOption(reader, label(reader.fullName, reader.email)));
            }
            case "books":
                return (await books()).map(book => asOption(book, label(book.title, book.author, book.isbn)));
            case "donationBooks":
                return (await books()).filter(book => parentItem?.isbn
                    ? book.isbn === parentItem.isbn
                    : book.title === parentItem?.title && book.author === parentItem?.author)
                    .map(book => asOption(book, label(book.title, book.author, book.isbn)));
            case "newLibraryEditions": {
                const catalogIsbns = new Set((await books()).map(book => book.isbn));
                return demoCatalog.filter(edition => !catalogIsbns.has(edition.isbn))
                    .map(edition => ({ value: edition.isbn, label: label(edition.title, edition.author), item: edition }));
            }
            case "authors":
                return [...new Set((await books()).map(book => book.author).filter(Boolean))]
                    .sort((a, b) => a.localeCompare(b, "ru"))
                    .map(author => ({ value: author, label: author }));
            case "copies":
            case "issuableCopies":
            case "availableCopies": {
                const copies = await list("inventory", "/api/copies", parent ? { bookId: parent } : undefined, { publicRead: true });
                return copies.filter(copy => source === "copies" || state(copy) === "available" ||
                    (source === "issuableCopies" && state(copy) === "reserved"))
                    .map(copy => asOption(copy, label(copy.inventoryNumber.replace(/-ИМПОРТ-[a-f0-9]+$/i, " (ранний импорт)"), withStatus(copy))));
            }
            case "activeLoans":
            case "unfinedLoans": {
                const rows = await list("loans", "/api/loans", { readerId: parent }, { paged: false });
                const excluded = source === "unfinedLoans" ? new Set((await fines(parent)).map(fine => fine.loanId)) : null;
                const loans = rows.filter(loan => excluded ? !excluded.has(loan.id) : state(loan) === "active");
                if (!loans.length) return [];
                const titles = await bookTitles();
                return loans.map(loan => asOption(loan, label(titles.get(loan.bookId) ?? "Выдача", shortDate(loan.issuedAt), withStatus(loan))));
            }
            case "activeReservations": {
                const rows = await list("reservations", "/api/reservations", { readerId: parent }, { paged: false });
                const reservations = rows.filter(row => ["waiting", "ready"].includes(state(row)));
                if (!reservations.length) return [];
                const titles = await bookTitles();
                return reservations.map(row => asOption(row, label(titles.get(row.bookId) ?? "Бронь", withStatus(row), shortDate(row.createdAt))));
            }
            case "fines":
            case "payableFines": {
                const rows = await fines(parent);
                const unpaid = source === "payableFines" ? rows.filter(fine => state(fine) === "unpaid") : rows;
                const withPayment = source === "payableFines" && unpaid.length
                    ? new Set((await payments(parent)).filter(p => state(p) !== "rejected").map(payment => payment.fineId)) : new Set();
                return unpaid.filter(fine => !withPayment.has(fine.id)).map(fine =>
                    asOption(fine, label(fine.reason, money.format(fine.amount), withStatus(fine), shortDate(fine.createdAtUtc))));
            }
            case "pendingPayments": {
                const rows = (await payments(parent)).filter(payment => ["pendingsettlement","confirming"].includes(state(payment)));
                if (!rows.length) return [];
                const reasons = new Map((await fines(parent).catch(() => [])).map(fine => [fine.id, fine.reason]));
                return rows.map(payment => asOption(payment, label(reasons.get(payment.fineId) ?? "Оплата штрафа",
                    money.format(payment.amount), shortDate(payment.createdAtUtc))));
            }
            case "unreadNotifications":
                return (await list("notifications", "/api/notifications", undefined, { paged: false }))
                    .filter(row => !row.readAt)
                    .map(row => asOption(row, label(notificationText(row.message)?.slice(0, 95) ?? "Уведомление", shortDate(row.createdAt))));
            case "pendingDonations":
            case "approvedDonations": {
                const rows = await list("donations", "/api/donations", { readerId: parent });
                const allowed = source === "pendingDonations" ? ["pending"] : ["approved", "receiving"];
                return rows.filter(row => allowed.includes(state(row)))
                    .map(row => asOption(row, label(row.title, row.author, shortDate(row.createdAtUtc))));
            }
            default:
                throw new Error("Список для этого поля не настроен.");
        }
    };
}
