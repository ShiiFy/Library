# Подключение фронтенда к Library

Готовая [панель проверки](http://127.0.0.1:5173/) запускается вместе со стеком Docker Compose. Панель обращается к API через локальные маршруты `/backend/{service}/…`.

Локальные API опубликованы на `http://localhost`. Разрешены браузерные запросы с `http://localhost:5173` и `http://localhost:3000`. Если порт фронтенда меняется, задайте `Frontend:Origins` в настройках сервисов.

| Сервис | Порт | Основной маршрут |
| --- | ---: | --- |
| Readers | 7257 | `/api/readers` |
| Fines | 7258 | `/api/fines` |
| Payments | 7259 | `/api/payments` |
| Catalog | 7260 | `/api/books` |
| Reviews | 7261 | `/api/reviews` |
| Inventory | 7262 | `/api/copies` |
| Donations | 7263 | `/api/donations`, `/api/book-demands` |
| Recommendations | 7264 | `/api/recommendations/readers/{readerId}` |
| Logging | 7265 | `/api/logs` |
| Auth | 7266 | `/api/auth` |
| Loans | 7267 | `/api/loans` |
| Reservations | 7268 | `/api/reservations` |
| Notifications | 7269 | `/api/notifications` |

Типы полей и ответы доступны в OpenAPI по пути `/openapi/v1.json` на соответствующем порту, например [OpenAPI Auth](http://localhost:7266/openapi/v1.json).

## Вход и профиль

1. `POST /api/auth/register` принимает `email`, `fullName` и `password`. Auth создаёт профиль в Readers с тем же UUID.
2. `POST /api/auth/login` принимает `email`, `password` и `device`. Передавайте полученный `accessToken` в заголовке `Authorization: Bearer <accessToken>`.
3. `GET /api/auth/me` возвращает ID и роль. Профиль доступен через `GET /api/readers/{id}`.
4. `POST /api/auth/refresh` принимает `refreshToken` и возвращает новую пару токенов. Сохраните новый refresh-токен. `POST /api/auth/logout` отзывает текущую сессию.

Каталог, экземпляры, отзывы и список запросов библиотеки можно читать без входа. Остальные пользовательские операции проверяют сессию. Для выдачи, возврата, подтверждения платежа и управления фондом нужна роль `admin` или `librarian`.

## Бронь, выдача и оплата

- Для брони отправьте `POST /api/reservations` с новым UUID в `id` и ID книги в `bookId`. Сотрудник может назначить свободный экземпляр через `POST /api/reservations/books/{bookId}/offer`.
- Для выдачи сотрудник отправляет `POST /api/loans` с `id`, `readerId`, `bookId` и `copyId`. `POST /api/loans/{id}/renew` принимает `requestId`. `POST /api/loans/{id}/return` и `POST /api/loans/{id}/lost` закрывают выдачу.
- `GET /api/fines` возвращает штрафы читателя. `POST /api/payments` принимает `fineId` и `idempotencyKey`. Сотрудник подтверждает заявку через `POST /api/payments/{id}/confirm`.
- При повторе запроса на создание используйте тот же `id` или `idempotencyKey`. Статусы возврата, новой брони, начисления и уведомления могут обновляться с задержкой. Входящие уведомления доступны через `GET /api/notifications`.

Суммы в Fines и Payments передаются десятичными числами. UUID из каталога обозначает издание, а UUID из Inventory — физический экземпляр. Для фронтенда используются маршруты `/api/**`.

## Подключение существующих баз PostgreSQL

По умолчанию Compose использует собственные базы. Для внешней базы добавьте в локальный `.env` строку подключения нужного сервиса, например:

```dotenv
READERS_DB_CONNECTION='Host=host.docker.internal;Port=5432;Database=readers_db;Username=readers_user;Password=...'
```

Остальные переменные имеют такой же формат, например `AUTH_DB_CONNECTION`, `CATALOG_DB_CONNECTION` и `PAYMENTS_DB_CONNECTION`. Укажите имя хоста, доступное из Docker. Если миграции уже применены ко всем используемым базам PostgreSQL, запуск миграций можно отключить через `LIBRARY_MIGRATE_ON_STARTUP=false`.
