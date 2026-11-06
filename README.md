# Library · Читатели и обслуживание выдачи

Лабораторная работа №2. В этой ветке шесть независимых ASP.NET Core API на C# и .NET 10. Каждый сервис запускается отдельным процессом или контейнером и владеет своей SQLite-базой.

| Сервис | Порт | База | Ответственность |
| --- | ---: | --- | --- |
| Readers | 5101 | `readers_db.sqlite` | Профиль, читательский билет, блокировка и лимит выдачи |
| Loans | 5102 | `loans_db.sqlite` | Выдача экземпляра, возврат, продление, потеря и история займов |
| Reservations | 5103 | `reservations_db.sqlite` | Очередь на книгу, отмена и срок получения экземпляра |
| Fines | 5104 | `fines_db.sqlite` | Начисления за просрочку и потерю, ставки, отмена и погашение |
| Payments | 5105 | `payments_db.sqlite` | Попытки оплаты штрафов и обработка результатов |
| Notifications | 5106 | `notifications_db.sqlite` | Входящие уведомления, предпочтения и журнал доставки |

## REST API

На каждом порту доступны `GET /health`, `GET /ready` и документ `GET /openapi/v1.json`, например [OpenAPI Readers](http://localhost:5101/openapi/v1.json). Бизнес-эндпоинты требуют `Authorization: Bearer <JWT>`. Пометка «сотрудник» означает роль `librarian` или `admin`.

| Сервис | Основные эндпоинты |
| --- | --- |
| Readers | `PUT /api/readers/me` создаёт или меняет профиль, `GET /api/readers/me` читает профиль, `GET /api/readers/{id}` читает профиль по ID, `PUT /api/readers/{id}/restrictions` меняет ограничения (сотрудник) |
| Loans | `POST /api/loans` выдаёт книгу (сотрудник), `GET /api/loans` читает историю, `GET /api/loans/{id}` читает заём, `POST /api/loans/{id}/renew` продлевает, `POST /api/loans/{id}/return` и `POST /api/loans/{id}/lost` закрывают заём (сотрудник) |
| Reservations | `POST /api/reservations` создаёт бронь, `GET /api/reservations` читает историю, `POST /api/reservations/{id}/cancel` отменяет, `GET /api/reservations/books/{bookId}/queue` показывает очередь (сотрудник), `POST /api/reservations/books/{bookId}/offer` назначает свободный экземпляр (сотрудник) |
| Fines | `GET /api/fines` и `GET /api/fines/{id}` читают начисления, `POST /api/fines/{id}/cancel` отменяет долг (сотрудник), `GET /api/fines/rules` и `PUT /api/fines/rules` читают и меняют ставки (сотрудник) |
| Payments | `POST /api/payments` создаёт попытку, `GET /api/payments` и `GET /api/payments/{id}` читают историю, `PUT /api/payments/{id}/result` принимает тестовый результат (сотрудник) |
| Notifications | `GET /api/notifications` показывает inbox, `PUT /api/notifications/{id}/read` отмечает прочтение, `GET` и `PUT /api/notifications/preferences` управляют настройками, `GET /api/notifications/attempts?readerId=…` показывает журнал доставки (сотрудник) |

Клиент создаёт UUID `id` для новой выдачи, брони или платежа и передаёт тот же UUID при повторе. При продлении используется поле `requestId`. Остальные JSON-поля и типы описаны в OpenAPI. Даты API передаются в UTC, суммы — целыми в банах (1 MDL = 100 банов). Любой запрос получает `X-Request-Id`; ошибки возвращаются как Problem Details.

## Архитектура

```mermaid
flowchart LR
    Loans -->|доступ к выдаче| Readers
    Loans -->|проверка очереди| Reservations
    Reservations -->|профиль и лимит| Readers
    Reservations -->|состояние экземпляра| Loans
    Payments -->|сумма и состояние штрафа| Fines
    Loans -.->|возврат экземпляра| Reservations
    Loans -.->|просрочка или потеря| Fines
    Payments -.->|запрос погашения| Fines
    Fines -.->|подтверждение погашения| Payments
    Loans -.->|напоминание| Notifications
    Reservations -.->|готовая бронь| Notifications
    Fines -.->|начисление| Notifications
    Payments -.->|результат оплаты| Notifications
```

ASP.NET Core даёт REST, JWT-проверку, OpenAPI и обработку ошибок. EF Core и SQLite позволяют поднять шесть отдельных баз без установки СУБД. Синхронные проверки используют HTTP с таймаутом 3 секунды. Для асинхронных операций сервис сохраняет исходящее сообщение в собственной БД в той же транзакции, что и бизнес-изменение. Фоновый обработчик отправляет его по HTTP и повторяет доставку после сбоя. Получатели проверяют идентификаторы сообщений или текущее состояние операции, поэтому повтор не создаёт второй штраф, оплату или уведомление.

Бизнес-записи и outbox обновляются локальными транзакциями. Межсервисное состояние сходится после доставки событий. Например, одобренный платёж получает статус `processing` и становится `succeeded`, когда Fines подтвердит погашение. Возвращённый экземпляр доступен для новой выдачи после подтверждения обработки возврата сервисом Reservations. Логи JSON содержат время, уровень, сервис, идентификатор запроса и сообщение.
