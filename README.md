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

## Запуск на ноутбуке

### Docker Compose

Нужны Git и запущенный Docker Desktop либо Docker Engine с Compose. Выполните команды в PowerShell из корня проекта.

```powershell
docker compose --env-file .env.example up --build -d
docker compose --env-file .env.example ps
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\Smoke.ps1 -Existing
```

Демонстрация в Docker работает со встроенным Windows PowerShell 5.1 (`powershell.exe`) и использует порты 5101–5106. В PowerShell 7 можно выполнить `pwsh -NoProfile -File ./tests/Smoke.ps1 -Existing`. После демонстрации команда `docker compose --env-file .env.example down` останавливает сервисы и сохраняет данные в шести именованных томах. На первом запуске Docker скачивает образы и пакеты NuGet. `Dockerfile` собирает сервисы с SDK 10 и запускает их на ASP.NET Core 10 внутри контейнеров. Для демонстрации подходит ноутбук с .NET 9.

### .NET SDK

Нужны .NET SDK 10 и PowerShell 7.4+. Выполните сборку и запуск в первой консоли.

```powershell
dotnet build Library.sln
pwsh -NoProfile -File ./scripts/Start-Local.ps1
```

Для проверки откройте вторую консоль.

```powershell
pwsh -NoProfile -File ./tests/Smoke.ps1 -Existing
```

`Start-Local.ps1` выводит адреса API, сохраняет локальные данные и логи в `.run/local/` и останавливает сервисы по Ctrl+C. Для изолированного теста выполните `pwsh -NoProfile -File ./tests/Smoke.ps1` после сборки. Он сам запускает шесть процессов на портах 5201–5206, временно отключает Notifications, проверяет повторную доставку и повторно запускает Readers для проверки сохранности данных. Тестовые данные и журналы лежат в отдельном каталоге `.run/smoke-…/`.

## Как посмотреть результат

Проверьте готовность всех шести API в PowerShell.

```powershell
5101..5106 | ForEach-Object {
    Invoke-RestMethod "http://127.0.0.1:$_/ready" -UseBasicParsing
}
```

`/health` показывает, что процесс отвечает, а `/ready` проверяет подключение к его базе. [OpenAPI Readers](http://127.0.0.1:5101/openapi/v1.json) открывается в браузере и показывает маршруты и форматы запросов в JSON.

`Smoke.ps1 -Existing` проводит бизнес-сценарий и выводит таблицу с итоговым состоянием и UUID записи каждого сервиса. Строка `Readers` содержит ID читателя, который взял книгу и затем оплатил штраф. Подставьте его, чтобы прочитать историю и уведомления этого читателя. Для примера откройте Windows PowerShell с разрешением запуска скриптов для текущего процесса командой `powershell.exe -NoProfile -ExecutionPolicy Bypass`.

```powershell
. .\scripts\Demo.ps1
$readerId = '<ID из строки Readers>'
$headers = @{ Authorization = "Bearer $(New-LibraryDemoToken -Subject $readerId)" }

Invoke-RestMethod http://127.0.0.1:5102/api/loans -Headers $headers -UseBasicParsing
Invoke-RestMethod http://127.0.0.1:5104/api/fines -Headers $headers -UseBasicParsing
Invoke-RestMethod http://127.0.0.1:5105/api/payments -Headers $headers -UseBasicParsing
Invoke-RestMethod http://127.0.0.1:5106/api/notifications -Headers $headers -UseBasicParsing
```

Для демонстрации структурированных логов откройте журнал Loans.

```powershell
docker compose --env-file .env.example logs --tail 20 loans
```

## Что показать на защите

Скрипт показывает создание читательских билетов, запрет выдачи заблокированному читателю, лимит займов и недоступность выданного экземпляра. Пока книга у первого читателя, ещё двое встают в очередь. После просроченного возврата первый участник очереди получает уведомление, а заёмщик получает штраф. Отмена готовой брони передаёт экземпляр следующему участнику. Он получает книгу и продлевает срок. Заёмщик проверяет отказ тестовой оплаты, затем успешно погашает штраф и видит уведомление в своём inbox.

В демонстрации срок выдачи сокращён до 15 секунд. Для ручного вызова из PowerShell создайте короткоживущий JWT и профиль.

```powershell
. ./scripts/Demo.ps1
$id = [guid]::NewGuid()
$token = New-LibraryDemoToken -Subject $id
$headers = @{ Authorization = "Bearer $token" }
Invoke-RestMethod http://localhost:5101/api/readers/me -Method Put -Headers $headers -ContentType 'application/json' -Body '{"name":"Анна","email":"anna@example.test"}'
```

Для операций сотрудника задайте `-Role librarian` при выпуске токена. Демо-фонд знает книгу `10000000-0000-0000-0000-000000000001` и экземпляры `20000000-0000-0000-0000-000000000001`, `20000000-0000-0000-0000-000000000002`. Параметры демо включаются только в окружении Development. Оплата имитируется через API сотрудника. Уведомления доставляются во внутренний inbox.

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

[Контракт интеграции для коллеги](docs/integration.md)
