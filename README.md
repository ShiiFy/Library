# Library

Лабораторная №2 с веб-интерфейсом библиотеки и 13 ASP.NET Core API на .NET 9. Readers, Fines и Payments используют проекты `Library.*.Api`. Loans, Reservations и Notifications находятся в `services/`.

## Запуск

Нужны запущенный Docker Desktop с Linux-контейнерами и Windows PowerShell 5.1 или PowerShell 7. В корне проекта выполните:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1
docker compose ps
```

При первом запуске скрипт генерирует локальный `.env` с ключами и паролем. Compose запускает PostgreSQL и 13 сервисов. Миграции создают отдельную базу для каждого из десяти сервисов PostgreSQL. Loans, Reservations и Notifications хранят данные в отдельных томах SQLite. PostgreSQL доступен внутри сети Compose.

Чтобы повторить сквозную проверку в отдельных базах, сначала остановите обычный стек, если он использует порты 7257–7269:

```powershell
docker compose stop
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1 -ProjectName library-integration
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./Test-Integration.ps1 -ProjectName library-integration
docker compose -p library-integration stop
powershell.exe -NoProfile -ExecutionPolicy Bypass -File ./Start-Library.ps1
```

Тест создаёт отдельные учётные записи и записи в базах тестового проекта. Команда `docker compose down` останавливает стек с сохранением именованных томов.

## Электронная библиотека

После запуска откройте [библиотеку «Лист»](http://127.0.0.1:5173/). Команда `Start-Library.ps1` готовит демонстрационные профили, книги и экземпляры для стандартного локального проекта `library`. Если API уже работают, подготовьте данные командой `powershell.exe -NoProfile -File ./Setup-LibraryDemo.ps1`.

Нажмите **«Войти»** и выберите Ирину Волкову для операций администратора или Марию Соколову, Алексея Орлова либо Елену Морозову для операций читателя. Марии уже выдана книга «Мастер и Маргарита», поэтому её выдачу можно сразу выбрать в форме штрафа. Названия и авторы в каталоге взяты из известных произведений, номера ISBN относятся к демонстрационным данным.

- [**Каталог**](http://127.0.0.1:5173/catalog) показывает издания, наличие и отзывы. Откройте карточку книги, чтобы забронировать её или оставить отзыв.
- [**Мой кабинет**](http://127.0.0.1:5173/reader) содержит читательский билет, выдачи, брони, штрафы, платежи, уведомления и рекомендации.
- [**Подарить книгу**](http://127.0.0.1:5173/donations) позволяет предложить книгу и следить за заявкой.
- [**Рабочее место**](http://127.0.0.1:5173/staff) открывается сотруднику. Здесь находятся фонд, читатели, выдача и возврат, расчёты и обработка дарений.
- В [**диагностике**](http://127.0.0.1:5173/staff/diagnostics) сотрудник может проверить все 13 API, открыть журнал запросов или запустить сквозной сценарий. Сценарий создаёт записи с пометкой QA в базах запущенного стенда. Токены и пароли скрываются в журнале.

[Адреса и контракты API](docs/integration.md) содержат карту портов, шаги входа и основные операции. Каждый сервис публикует `GET /ready` для проверки базы и `GET /openapi/v1.json` со своей схемой.

Демонстрационные профили рассчитаны на локальные базы Docker Compose. При запуске с внешними базами используйте `Start-Library.ps1 -SkipDemoSetup`. Подтверждение платежа в панели относится к учебному сценарию.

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

Нажмите `q`, если результат открылся в режиме просмотра с пометкой `(END)`. Команда `\q` возвращает в PowerShell. Сессии входа хранятся в `auth_db.sessions`. Журнал в разделе «Диагностика» загружается из logging_db, сохраняется после перезагрузки страницы и автоматически обновляется каждые 3 секунды. Предыдущие записи доступны по кнопкам «Новее» и «Старее».

## Сборка без Docker

При установленном .NET SDK 9 или новее решение можно собрать командой `dotnet build Library.sln`. Для запуска отдельных проектов из IDE задайте общие ключи, адреса зависимостей и строки подключения в локальном `integration.settings.json` или в переменных окружения. Переменная `Database__MigrateOnStartup=true` включает применение миграций, если у пользователя PostgreSQL есть нужные права.


