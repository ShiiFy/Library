# Library

Лабораторная №2 с панелью проверки и 13 ASP.NET Core API на .NET 9. Readers, Fines и Payments используют проекты `Library.*.Api`. Loans, Reservations и Notifications находятся в `services/`.

## Запуск

Нужны запущенный Docker Desktop с Linux-контейнерами и PowerShell 7. В корне проекта выполните:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1
docker compose ps
```

При первом запуске скрипт генерирует локальный `.env` с ключами и паролем. Compose запускает PostgreSQL и 13 сервисов. Миграции создают отдельную базу для каждого из десяти сервисов PostgreSQL. Loans, Reservations и Notifications хранят данные в отдельных томах SQLite. PostgreSQL доступен внутри сети Compose.

Чтобы повторить сквозную проверку в отдельных базах, сначала остановите обычный стек, если он использует порты 7257–7269:

```powershell
docker compose stop
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1 -ProjectName library-integration
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Test-Integration.ps1 -ProjectName library-integration
docker compose -p library-integration stop
pwsh -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1
```

Тест создаёт отдельные учётные записи и записи в базах тестового проекта. Команда `docker compose down` останавливает стек с сохранением именованных томов.

## Панель проверки

После запуска Compose откройте [панель Library](http://127.0.0.1:5173/). Если API уже запущены, поднимите панель командой `docker compose up -d frontend`.

- **Обзор** показывает готовность всех 13 API. В карточке сервиса можно выполнить запрос и посмотреть ответ.
- **Сквозной сценарий** выполняет пять этапов с реальными запросами. Для запуска войдите как администратор или библиотекарь. Сценарий создаёт записи с пометкой QA в базах запущенного стенда.
- **Журнал запросов** показывает HTTP-статусы, время ответа и данные. Токены и пароли скрываются.

[Адреса и контракты API](docs/integration.md) содержат карту портов, шаги входа и основные операции. Каждый сервис публикует `GET /ready` для проверки базы и `GET /openapi/v1.json` со своей схемой.

Чтобы дать своему локальному аккаунту права администратора, сначала зарегистрируйтесь через Auth и выполните команду с адресом, указанным при регистрации:

```powershell
docker compose exec -T auth dotnet Library.Auth.Api.dll --promote-user "you@example.test"
```

После назначения роли войдите снова. Подтверждение платежа выполняет сотрудник через API в рамках учебного сценария.

## Просмотр данных PostgreSQL

При запущенном Docker Compose откройте `psql` из корня проекта.

```powershell
docker compose exec postgres psql -U library -d auth_db
```

В `psql` команда `\l` показывает базы, `\dt` показывает таблицы текущей базы, а `\d users` показывает столбцы таблицы `users`.

```sql
-- Учётные записи и роли
SELECT "Id", "Email", "FullName", "Role" FROM users LIMIT 20;

-- Профили читателей
\c readers_db
SELECT "Id", "FullName", "LibraryCardNumber", "IsBlocked"
FROM readers LIMIT 20;

-- Последние записи серверного журнала
\c logging_db
SELECT "Service", "Message", "CreatedAtUtc"
FROM logs ORDER BY "CreatedAtUtc" DESC LIMIT 20;
```

Нажмите `q`, если результат открылся в режиме просмотра с пометкой `(END)`. Команда `\q` возвращает в PowerShell. Сессии входа хранятся в `auth_db.sessions`, а история запросов в боковом меню панели хранится в браузере до перезагрузки страницы.

## Сборка без Docker

При установленном .NET SDK 9 или новее решение можно собрать командой `dotnet build Library.sln`. Для запуска отдельных проектов из IDE задайте общие ключи, адреса зависимостей и строки подключения в локальном `integration.settings.json` или в переменных окружения. Переменная `Database__MigrateOnStartup=true` включает применение миграций, если у пользователя PostgreSQL есть нужные права.
