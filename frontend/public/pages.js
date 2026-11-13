import { errorMessage } from "./api.js";
import { createListLoader, shortDate, withStatus } from "./choices.js";
import { actionById } from "./services.js";

const readerPages = [
    ["/reader/loans", "Мои выдачи", "transfer", "Книги на руках, сроки возврата и продление."],
    ["/reader/reservations", "Мои брони", "bookmark", "Место в очереди и книги, готовые к выдаче."],
    ["/reader/fines", "Штрафы и платежи", "card", "Начисления и история учебных оплат."],
    ["/reader/recommendations", "Рекомендации", "sparkle", "Книги по вашему выбору, оценкам и любимым авторам."],
];

const staffPages = [
    ["/staff/collection", "Книжный фонд", "book", "Издания, экземпляры и инвентарные номера."],
    ["/staff/circulation", "Выдача и возврат", "transfer", "Выдайте книгу, примите возврат или обработайте бронь."],
    ["/staff/readers", "Читатели", "user", "Библиотечные билеты и состояние профилей."],
    ["/staff/finance", "Штрафы и оплаты", "receipt", "Выпишите штраф или подтвердите учебный платёж."],
    ["/staff/donations", "Дарение книг", "gift", "Рассмотрите заявки и примите книги в фонд."],
    ["/staff/diagnostics", "Диагностика", "workflow", "Готовность сервисов, журнал и сквозной сценарий."],
];

export const pageNames = new Map([
    ["/", "Главная"], ["/catalog", "Каталог"], ["/reader", "Мой кабинет"],
    ["/donations", "Подарить книгу"], ["/staff", "Рабочее место"],
    ...[...readerPages, ...staffPages].map(([path, title]) => [path, title]),
    ["/staff/diagnostics/scenario", "Сквозной сценарий"], ["/staff/diagnostics/journal", "Журнал запросов"],
]);

export const bookRoute = /^\/catalog\/([0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12})$/i;
const money = new Intl.NumberFormat("ru-RU", { maximumFractionDigits: 2 });
const line = (...parts) => parts.filter(Boolean).join(" · ");
const coverTones = ["pine", "wine", "clay", "blue", "olive", "plum"];
const active = (item, ...states) => states.some(status => status.toLowerCase() === item.status?.toLowerCase());

export function createLibraryPages({ container, api, el, iconElement, openAccount, openAction }) {
    let controller;
    const readerSelections = new Map();
    const bookSelections = new WeakMap();

    function selectBook(user, bookId) {
        const previous = bookSelections.get(user);
        if (previous?.bookId === bookId) return previous.request;

        // Send selections in order even when the reader leaves a page while a save is in flight.
        const request = Promise.resolve(previous?.request).then(() =>
            api("recommendations", `/api/recommendations/readers/${user.profile.id}/selection`, {
                method: "PUT", body: { bookId }, token: user.token, quiet: true,
            })
        ).finally(() => {
            if (bookSelections.get(user)?.request === request) bookSelections.delete(user);
        });
        bookSelections.set(user, { bookId, request });
        return request;
    }

    function button(title, click, primary = false) {
        const control = el("button", `button button-${primary ? "primary" : "outline"}`, title);
        control.type = "button";
        control.addEventListener("click", click);
        return control;
    }

    function link(path, title, className = "") {
        const anchor = el("a", className, title);
        anchor.href = path;
        anchor.dataset.route = "";
        return anchor;
    }

    function action(id, fixed = {}, title, primary = false) {
        return button(title ?? actionById.get(id).operation.label, () => openAction(id, fixed), primary);
    }

    function actions(...buttons) {
        const row = el("div", "library-actions");
        row.append(...buttons);
        return row;
    }

    function heading(title, subtitle, label = "БИБЛИОТЕКА «ЛИСТ»") {
        const header = el("header", "page-heading library-heading");
        header.append(el("div", "eyebrow", label), el("h1", "", title));
        if (subtitle) header.append(el("p", "", subtitle));
        return header;
    }

    function section(parent, title, className = "library-section") {
        const panel = el("section", className);
        if (title) panel.append(el("h2", "", title));
        const body = el("div", "section-body");
        panel.append(body);
        parent.append(panel);
        return body;
    }

    function cover(book) {
        const index = [...(book.isbn ?? book.title)].reduce((sum, character) => sum + character.codePointAt(0), 0);
        const illustration = el("div", `book-cover tone-${coverTones[index % coverTones.length]}`);
        illustration.setAttribute("aria-hidden", "true");
        illustration.append(el("span", "cover-author", book.author), el("span", "cover-title", book.title),
            iconElement("book", "cover-emblem"));
        return illustration;
    }

    function bookLink(id, title) {
        return link(`/catalog/${id}`, title);
    }

    function bookGrid(books, stock) {
        const grid = el("div", "book-grid");
        for (const book of books) {
            const anchor = bookLink(book.id ?? book.bookId, "");
            anchor.className = "book-card";
            const caption = el("div", "book-caption");
            caption.append(el("p", "book-author", book.author), el("h3", "", book.title));
            if (book.genre) caption.append(el("span", "library-badge", book.genre));
            if (book.reason) caption.append(el("p", "book-author", book.reason));
            if (stock) {
                const available = stock.get(book.id) ?? 0;
                caption.append(el("span", `library-badge${available ? " in-stock" : ""}`,
                    available ? `В наличии · ${available}` : "Нет свободных экземпляров"));
            }
            anchor.append(cover(book), caption);
            grid.append(anchor);
        }
        return grid;
    }

    function tiles(items) {
        const grid = el("div", "navigation-tiles");
        for (const [path, title, glyph, description] of items) {
            const card = link(path, "", "navigation-tile");
            card.append(iconElement(glyph, "tile-icon"), el("h2", "", title), el("p", "", description),
                iconElement("arrow", "tile-arrow"));
            grid.append(card);
        }
        return grid;
    }

    function subnav(root, items, route) {
        const nav = el("nav", "subnav");
        nav.setAttribute("aria-label", root[1]);
        for (const [path, title] of [root, ...items]) {
            const anchor = link(path, title);
            if (path === route) anchor.setAttribute("aria-current", "page");
            nav.append(anchor);
        }
        return nav;
    }

    function selectField(label, options) {
        const field = el("label", "field library-filter", label);
        const select = el("select");
        select.setAttribute("aria-label", label);
        for (const [value, text] of options) {
            const option = el("option", "", text);
            option.value = value;
            select.append(option);
        }
        field.append(select);
        return { field, select };
    }

    function records(rows, describe, empty) {
        if (!rows.length) return el("p", "library-empty", empty);
        const list = el("ul", "library-records");
        for (const item of rows) {
            const { title, detail, status, control } = describe(item);
            const row = el("li", "library-record");
            const summary = el("div");
            const name = el("strong");
            name.append(title);
            summary.append(name);
            if (detail) summary.append(el("p", "", detail));
            row.append(summary);
            if (status) row.append(el("span", "library-badge", status));
            if (control) row.append(control);
            list.append(row);
        }
        return list;
    }

    function render(route, user, signal) {
        const profile = user?.profile;
        const staff = ["admin", "librarian"].includes(profile?.role);
        const list = createListLoader(api, user?.token, signal);
        const publicList = (service, path, query) => list(service, path, query, { publicRead: true });
        const books = () => publicList("catalog", "/api/books");
        const bookIndex = async () => new Map((await books()).map(book => [book.id, book]));
        const readerId = profile?.id;
        const own = { readerId };
        const recommendationPath = `/api/recommendations/readers/${readerId}`;

        async function get(service, path, publicRead = false) {
            const record = await api(service, path, { quiet: true, signal, token: publicRead ? undefined : user?.token });
            if (!record.ok) throw new Error(record.status === 404 && service === "catalog"
                ? "Это издание не найдено в каталоге." : errorMessage(record));
            return record.data;
        }

        function showInto(target, load) {
            async function populate() {
                target.replaceChildren(el("p", "library-empty", "Загружаем данные…"));
                try {
                    const result = await load();
                    if (!signal.aborted) target.replaceChildren(result);
                } catch (error) {
                    if (!signal.aborted) {
                        const message = el("div", "library-empty");
                        message.append(el("p", "result-error", error.message), button("Повторить", populate));
                        target.replaceChildren(message);
                    }
                }
            }
            populate();
        }

        function shelf(target, featured = false) {
            showInto(target, async () => {
                const allBooks = await books();
                const copies = await publicList("inventory", "/api/copies").catch(() => null);
                const stock = copies && new Map();
                for (const copy of copies ?? []) {
                    if (active(copy, "Available")) stock.set(copy.bookId, (stock.get(copy.bookId) ?? 0) + 1);
                }
                if (featured) return allBooks.length ? bookGrid(allBooks.slice(0, 4), stock)
                    : el("p", "library-empty", "Каталог готовится к открытию.");
                const authors = [...new Set(allBooks.map(book => book.author))].sort((a, b) => a.localeCompare(b, "ru"));
                const author = selectField("Автор", [["", "Все авторы"], ...authors.map(name => [name, name])]);
                const genres = [...new Set(allBooks.map(book => book.genre).filter(Boolean))].sort((a, b) => a.localeCompare(b, "ru"));
                const genre = selectField("Жанр", [["", "Все жанры"], ...genres.map(name => [name, name])]);
                const availability = selectField("Наличие", [["all", "Все издания"], ["available", "Есть свободный экземпляр"]]);
                const sort = selectField("Сортировка", [["new", "По поступлению"], ["title", "По названию"]]);
                const filters = el("div", "library-filters");
                filters.append(author.field, genre.field);
                if (stock) filters.append(availability.field);
                filters.append(sort.field);
                const view = el("div");
                const result = el("div");
                const count = el("p", "catalog-count");
                count.setAttribute("role", "status");
                view.append(filters, count, result);
                const pageSize = 12;
                let page = 1;
                function update() {
                    const matches = allBooks.filter(book => (!author.select.value || book.author === author.select.value)
                        && (!genre.select.value || book.genre === genre.select.value)
                        && (availability.select.value === "all" || stock?.has(book.id)));
                    if (sort.select.value === "title") matches.sort((a, b) => a.title.localeCompare(b.title, "ru"));
                    count.textContent = `Найдено изданий · ${matches.length}`;
                    if (!matches.length) {
                        result.replaceChildren(el("p", "library-empty", "По этим фильтрам книг нет."));
                        return;
                    }
                    result.replaceChildren(bookGrid(matches.slice((page - 1) * pageSize, page * pageSize), stock));
                    if (matches.length > pageSize) {
                        const previous = button("Назад", () => { page--; update(); });
                        const next = button("Далее", () => { page++; update(); });
                        previous.disabled = page === 1;
                        next.disabled = page * pageSize >= matches.length;
                        result.append(actions(previous, el("span", "", `Страница ${page} из ${Math.ceil(matches.length / pageSize)}`), next));
                    }
                }
                filters.addEventListener("change", () => { page = 1; update(); });
                update();
                return view;
            });
        }

        function showRecommendations(target, limit, selection = null) {
            showInto(target, async () => {
                const saved = await (selection?.() ?? bookSelections.get(user)?.request);
                if (saved && !saved.ok) throw new Error(errorMessage(saved));
                const recommendations = await get("recommendations", `${recommendationPath}?limit=${limit}`);
                return recommendations.length ? bookGrid(recommendations)
                    : el("p", "library-empty", "Пока нет новых рекомендаций.");
            });
        }

        function loanRows(rows, catalog, staff = false) {
            return records(rows, loan => {
                const book = catalog.get(loan.bookId);
                return {
                    title: book ? bookLink(book.id, book.title) : "Книга из фонда",
                    detail: line(`Выдана ${shortDate(loan.issuedAt)}`, active(loan, "Active") && `Вернуть до ${shortDate(loan.dueAt)}`,
                        loan.closedAt && `Закрыта ${shortDate(loan.closedAt)}`),
                    status: withStatus(loan),
                    control: active(loan, "Active") && (staff
                        ? action("return", { readerId: loan.readerId, loanId: loan.id }, "Принять")
                        : action("renew", { ...own, loanId: loan.id }, "Продлить")),
                };
            }, "Выдач пока нет.");
        }

        function reservationsRows(rows, catalog) {
            return records(rows, reservation => {
                const book = catalog.get(reservation.bookId);
                return {
                    title: book ? bookLink(book.id, book.title) : "Книга из фонда",
                    detail: line(active(reservation, "Waiting") && `Номер в очереди ${reservation.queueNumber}`,
                        reservation.pickupBy && `Забрать до ${shortDate(reservation.pickupBy)}`),
                    status: withStatus(reservation),
                    control: active(reservation, "Waiting", "Ready")
                        && action("cancel-reservation", { ...own, reservationId: reservation.id }, "Отменить"),
                };
            }, "Броней пока нет.");
        }

        function financePanels(parent, owner, staff = false) {
            const query = { readerId: owner };
            const finesBody = section(parent, "Штрафы");
            const paymentsBody = section(parent, "Платежи");
            const fines = () => list("fines", "/api/fines", query);
            const payments = () => list("payments", "/api/payments", query);
            showInto(finesBody, async () => {
                const [fineRows, paymentRows] = await Promise.all([fines(), payments().catch(() => null)]);
                const requested = new Set(paymentRows?.filter(p => !active(p, "Rejected")).map(payment => payment.fineId));
                return records(fineRows, fine => ({
                    title: fine.reason,
                    detail: line(`Сумма ${money.format(fine.amount)}`, shortDate(fine.createdAtUtc)),
                    status: withStatus(fine),
                    control: !staff && paymentRows && active(fine, "Unpaid") && !requested.has(fine.id)
                        && actions(action("pay", { ...own, fineId: fine.id }), action("pay-cash", { ...own, fineId: fine.id })),
                }), "Штрафов нет.");
            });
            showInto(paymentsBody, async () => {
                const [paymentRows, fineRows] = await Promise.all([payments(), fines().catch(() => [])]);
                const reasons = new Map(fineRows.map(fine => [fine.id, fine.reason]));
                return records(paymentRows, payment => ({
                    title: reasons.get(payment.fineId) ?? "Оплата штрафа",
                    detail: line(`Сумма ${money.format(payment.amount)}`, payment.method === "Online" ? "Онлайн" : payment.method === "Cash" ? "Наличными" : "", shortDate(payment.createdAtUtc)),
                    status: withStatus(payment),
                    control: staff && active(payment, "PendingSettlement", "Confirming")
                        && actions(action("confirm-payment", { readerId: owner, paymentId: payment.id }, "Подтвердить"), ...(active(payment, "PendingSettlement") ? [action("reject-payment", { readerId: owner, paymentId: payment.id }, "Отклонить")] : [])),
                }), "Платежей пока нет.");
            });
        }

        function donationRows(rows, staff = false) {
            return records(rows, donation => ({
                title: donation.title,
                detail: line(donation.author, donation.condition, shortDate(donation.createdAtUtc)),
                status: withStatus(donation),
                control: staff && (active(donation, "Pending")
                    ? action("approve-donation", { readerId: donation.readerId, donationId: donation.id }, "Одобрить")
                    : active(donation, "Approved", "Receiving")
                        && action("receive-donation", { readerId: donation.readerId, donationId: donation.id }, "Принять")),
            }), "Заявок на дарение пока нет.");
        }

        function chooseReader(target, display) {
            showInto(target, async () => {
                const readers = await list("readers", "/api/readers");
                if (!readers.length) return el("p", "library-empty", "В библиотеке пока нет читателей.");
                const filter = selectField("Читатель", [["", "Выберите читателя"],
                    ...readers.map(reader => [reader.id, line(reader.fullName, reader.email)])]);
                filter.select.value = readerSelections.get(route) ?? "";
                if (filter.select.selectedIndex < 0) filter.select.value = "";
                const panel = el("div");
                const result = el("div");
                function update() {
                    const owner = filter.select.value;
                    readerSelections.set(route, owner);
                    result.replaceChildren();
                    if (owner) display(result, owner);
                }
                filter.select.addEventListener("change", update);
                panel.append(el("div", "library-filters"), result);
                panel.firstChild.append(filter.field);
                update();
                return panel;
            });
        }

        function showReservationReaders(target) {
            showInto(target, async () => {
                const reservations = await list("reservations", "/api/reservations/active", undefined, { paged: false });
                if (!reservations.length) return el("p", "library-empty", "Действующих броней пока нет.");

                const [readers, catalog, copies] = await Promise.all([
                    list("readers", "/api/readers"),
                    bookIndex(),
                    publicList("inventory", "/api/copies").catch(() => null),
                ]);
                const readerIndex = new Map(readers.map(reader => [reader.id, reader]));
                const copiesById = new Map(copies?.map(copy => [copy.id, copy]));
                const freeCounts = new Map();
                for (const copy of copies ?? []) {
                    if (active(copy, "Available")) freeCounts.set(copy.bookId, (freeCounts.get(copy.bookId) ?? 0) + 1);
                }
                const firstWaiting = new Map();
                for (const reservation of reservations) {
                    if (active(reservation, "Waiting") && !firstWaiting.has(reservation.bookId))
                        firstWaiting.set(reservation.bookId, reservation.id);
                }


                return records(reservations, reservation => {
                    const reader = readerIndex.get(reservation.readerId);
                    const book = catalog.get(reservation.bookId);
                    const held = copiesById.get(reservation.copyId);
                    const ready = active(reservation, "Ready") && held && active(held, "Reserved")
                        && held.operationId === reservation.id;
                    const issued = held && active(held, "OnLoan");
                    const free = freeCounts.get(reservation.bookId) ?? 0;
                    const title = el("div", "reservation-heading");
                    title.append(el("strong", "", reader?.fullName ?? "Читатель без профиля"));
                    if (book) title.append(bookLink(book.id, book.title));
                    else title.append(el("span", "", "Книга из фонда"));
                    return {
                        title,
                        detail: line(reader?.email, book?.author, shortDate(reservation.createdAt),
                            ready ? "Экземпляр отложен для читателя" : issued ? "Выдача оформлена, бронь закрывается"
                                : free ? "Есть свободный экземпляр" : "Ожидает свободного экземпляра",
                            reservation.pickupBy && ("Забрать до " + shortDate(reservation.pickupBy))),
                        status: issued ? "Выдана" : withStatus(reservation),
                        control: ready
                            ? action("collect-reservation", { bookId: reservation.bookId,
                                readerId: reservation.readerId, copyId: held.id }, "Пользователь забрал книгу", true)
                            : !issued && free > 0 && firstWaiting.get(reservation.bookId) === reservation.id
                                && action("offer", { bookId: reservation.bookId }, "Подготовить к выдаче"),
                    };
                });
            });
        }

        if (route === "/") {
            const header = heading(user ? "Рекомендации для вас" : "Рекомендации");
            if (!user) header.append(actions(button("Войти для персональной подборки", openAccount)));
            container.append(header);
            const featured = section(container, "", "home-recommendations");
            if (user) showRecommendations(featured, 12);
            else shelf(featured, true);
            container.append(actions(link("/catalog", "Открыть весь каталог", "button button-primary")));
        } else if (route === "/catalog") {
            container.append(heading("Каталог книг", "Выберите автора, жанр или наличие экземпляров."));
            shelf(section(container, ""), false);
        } else if (bookRoute.test(route)) {
            const bookId = route.match(bookRoute)[1].toLowerCase();
            container.append(link("/catalog", "← К каталогу", "back-link"));
            const details = section(container, "");
            showInto(details, async () => {
                const book = await get("catalog", `/api/books/${bookId}`, true);
                const body = el("div");
                const header = el("div", "book-detail");
                const description = el("div");
                description.append(heading(book.title, book.author, "КАРТОЧКА ИЗДАНИЯ"),
                    el("p", "book-isbn", line(book.genre, `ISBN ${book.isbn}`)),
                    actions(action("reserve", { bookId }, "Забронировать", true), action("review", { bookId })));
                header.append(cover(book), description);
                body.append(header);
                if (staff) {
                    showInto(section(body, "Экземпляры"), async () => records(
                        await publicList("inventory", "/api/copies", { bookId }),
                        (copy) => ({ title: copy.inventoryNumber.replace(/-ИМПОРТ-[a-f0-9]+$/i, " (ранний импорт)"), status: withStatus(copy) }),
                        "У этого издания пока нет экземпляров."));
                } else {
                    showInto(section(body, "Наличие"), async () => {
                        const copies = await publicList("inventory", "/api/copies", { bookId });
                        const available = copies.some(copy => copy.status === "Available");
                        return el("p", "library-empty", available
                            ? "Книга доступна в библиотеке."
                            : "Свободных экземпляров пока нет. Вы можете оставить бронь.");
                    });
                }
                showInto(section(body, "Отзывы читателей"), async () => {
                    const [reviews, rating] = await Promise.all([
                        publicList("reviews", "/api/reviews", { bookId }),
                        get("reviews", `/api/reviews/books/${bookId}/rating`, true).catch(() => null),
                    ]);
                    const content = el("div");
                    if (rating?.count) content.append(el("p", "library-rating",
                        `★ ${money.format(rating.averageRating)} из 5 · Оценок ${rating.count}`));
                    content.append(records(reviews, review => ({
                        title: review.text, detail: shortDate(review.createdAtUtc), status: `★ ${review.rating} из 5`,
                    }), "Пока никто не оставил отзыв."));
                    return content;
                });
                if (user && !signal.aborted) {
                    showRecommendations(section(body, "Вам может понравиться"), 4, () => selectBook(user, bookId));
                }
                return body;
            });
        } else if (route === "/donations") {
            container.append(heading("Подарить книгу", "Предложите своё издание. Библиотекарь рассмотрит заявку, а её статус появится на этой странице."),
                actions(action("donate-book", {}, undefined, true), action("donate-edition"), action("request-edition")));
            showInto(section(container, "Какие книги нужны библиотеке"), async () => records(
                await publicList("donations", "/api/book-demands"), demand => ({
                    title: demand.title, detail: line(demand.author, demand.note),
                    control: actions(action("give-demand", { demandId: demand.id }), action("lend-demand", { demandId: demand.id })),
                }), "Сейчас у библиотеки нет открытых запросов на книги."));
            if (user) showInto(section(container, "Мои заявки"), async () =>
                donationRows(await list("donations", "/api/donations", own)));
        } else if (route.startsWith("/reader")) {
            container.append(heading(pageNames.get(route), route === "/reader" && profile
                ? `Здравствуйте, ${profile.fullName}.` : "", "ЧИТАТЕЛЬСКИЙ КАБИНЕТ"));
            if (!user) {
                const gate = section(container, "Войдите по читательскому билету", "panel library-section");
                gate.append(el("p", "", "Выберите демонстрационный профиль, чтобы открыть личный кабинет."),
                    actions(button("Войти", openAccount, true), link("/catalog", "Вернуться в каталог", "button button-outline")));
                return;
            }
            if (route === "/reader") {
                container.append(tiles(readerPages));
                const details = section(container, "Читательский билет");
                showInto(details, async () => {
                    const reader = await get("readers", `/api/readers/${readerId}`);
                    return records([reader], item => ({
                        title: item.fullName, status: item.isBlocked ? "Заблокирован" : "Действует",
                    }), "");
                });
                const sessionsPanel = section(container, "Сеансы входа");
                function loadSessions() {
                    showInto(sessionsPanel, async () => {
                        const sessions = await get("auth", "/api/auth/sessions");
                        async function endSessions(ids) {
                            try {
                                for (const id of ids) {
                                    const result = await api("auth", "/api/auth/sessions/" + id,
                                        { method: "DELETE", token: user.token, signal });
                                    if (!result.ok) throw new Error(errorMessage(result));
                                }
                                loadSessions();
                            } catch (error) {
                                sessionsPanel.append(el("p", "result-error", error.message));
                            }
                        }
                        const content = el("div");
                        const others = sessions.filter(item => !item.isCurrent);
                        if (others.length) content.append(button("Завершить остальные сеансы",
                            () => endSessions(others.map(item => item.id))));
                        content.append(records(sessions, item => ({
                            title: item.isCurrent ? "Текущий сеанс" : "Другой сеанс",
                            detail: line(shortDate(item.createdAtUtc),
                                item.expiresAtUtc && ("Действует до " + shortDate(item.expiresAtUtc))),
                            control: !item.isCurrent && button("Завершить", () => endSessions([item.id])),
                        }), "Сеансов нет."));
                        return content;
                    });
                }
                loadSessions();
                return;
            }
            container.append(subnav(["/reader", "Мой кабинет"], readerPages, route));
            if (route === "/reader/loans") {
                showInto(section(container, "История выдач"), async () => loanRows(
                    await list("loans", "/api/loans", own, { paged: false }), await bookIndex().catch(() => new Map())));
            } else if (route === "/reader/reservations") {
                container.append(actions(link("/catalog", "Выбрать книгу в каталоге", "button button-primary")));
                showInto(section(container, "Ваши брони"), async () => reservationsRows(
                    await list("reservations", "/api/reservations", own, { paged: false }), await bookIndex().catch(() => new Map())));
            } else if (route === "/reader/fines") {
                container.append(el("p", "page-note", "Учебный платёж проводит библиотекарь после создания заявки."));
                financePanels(container, readerId);
            } else if (route === "/reader/recommendations") {
                const preference = section(container, "Читательские предпочтения");
                showInto(preference, async () => {
                    const { preferredAuthor } = await get("recommendations", `${recommendationPath}/preferences`);
                    return el("p", "", preferredAuthor ? `Любимый автор · ${preferredAuthor}` : "Любимый автор пока не выбран.");
                });
                preference.parentElement.append(actions(action("preference", own, undefined, true)));
                showRecommendations(section(container, "Подборка для вас"), 16);
            }
        } else if (route.startsWith("/staff")) {
            container.append(heading(pageNames.get(route), route === "/staff" ? "Фонд, обслуживание читателей и учёт платежей." : "", "РАБОЧЕЕ МЕСТО БИБЛИОТЕКАРЯ"));
            if (route === "/staff") {
                container.append(tiles(staffPages));
                return;
            }
            container.append(subnav(["/staff", "Рабочее место"], staffPages, route));
            if (route === "/staff/collection") {
                container.append(actions(action("add-book", {}, undefined, true), action("add-copy"),
                    link("/catalog", "Посмотреть каталог", "button button-outline")));
                showInto(section(container, "Издания"), async () => records(await books(), book => ({
                    title: bookLink(book.id, book.title), detail: line(book.author, book.isbn),
                    control: action("add-copy", { bookId: book.id }),
                }), "Каталог пока пуст."));
            } else if (route === "/staff/circulation") {
                showReservationReaders(section(container, "Бронирования — читатели и книги"));
                container.append(actions(action("issue", {}, undefined, true), action("return"), action("lost")));
                chooseReader(section(container, "Выдачи читателя"), (target, owner) => {
                    showInto(target, async () => loanRows(
                        await list("loans", "/api/loans", { readerId: owner }, { paged: false }), await bookIndex().catch(() => new Map()), true));
                });
                section(container, "Очередь и бронирование").append(actions(action("queue"), action("offer")));
            } else if (route === "/staff/readers") {
                showInto(section(container, "Зарегистрированные читатели"), async () => records(
                    await list("readers", "/api/readers"), reader => ({
                        title: reader.fullName, detail: reader.email,
                        status: reader.isBlocked ? "Заблокирован" : "Активен",
                    }), "В библиотеке пока нет читателей."));
            } else if (route === "/staff/finance") {
                container.append(actions(action("fine", {}, undefined, true), action("confirm-payment")));
                chooseReader(section(container, "Расчёты по читательскому билету"), (target, owner) => financePanels(target, owner, true));
            } else if (route === "/staff/donations") {
                showInto(section(container, "Запросы книг на проверке"), async () => records(
                    await get("donations", "/api/demand-submissions"), item => ({ title: item.title, detail: line(item.author, item.isbn),
                        control: actions(action("approve-demand", { demandId: item.id }), action("reject-demand", { demandId: item.id })) }), "Новых запросов нет."));
                container.append(actions(action("approve-donation", {}, undefined, true), action("receive-donation")));
                showInto(section(container, "Заявки на дарение"), async () =>
                    donationRows(await list("donations", "/api/donations"), true));
            }
        } else {
            container.append(heading("Страница не найдена", "Откройте каталог или вернитесь на главную."),
                actions(link("/", "На главную", "button button-primary")));
        }
    }

    return (route, user) => {
        controller?.abort();
        container.replaceChildren();
        if (route) {
            controller = new AbortController();
            render(route, user, controller.signal);
        }
    };
}
