# Каталог, отзывы и фонд

Проекты добавлены в Library.sln. Целевая платформа — .NET 9. Базы данных и миграции автоматически не создаются. Сервисы используют собственные БД PostgreSQL; внешние идентификаторы проверяются по HTTP без межсервисных SQL-запросов.

## Подготовка
1. Откройте Library.sln в VS 2022.
2. Создайте базы catalog_db, reviews_db, inventory_db. Рекомендуются отдельные пользователи catalog_user, reviews_user, inventory_user, каждый владеет только своей БД. Для учебного локального запуска допустим ваш существующий пользователь PostgreSQL.
3. В каждом новом проекте: ПКМ → Управление секретами пользователя. Вставьте соответствующий объект, заменив USER и PASSWORD:
   - Catalog: {"ConnectionStrings":{"CatalogDb":"Host=localhost;Port=5432;Database=catalog_db;Username=USER;Password=PASSWORD"}}
   - Reviews: {"ConnectionStrings":{"ReviewsDb":"Host=localhost;Port=5432;Database=reviews_db;Username=USER;Password=PASSWORD"}}
   - Inventory: {"ConnectionStrings":{"InventoryDb":"Host=localhost;Port=5432;Database=inventory_db;Username=USER;Password=PASSWORD"}}
4. В консоли диспетчера пакетов выполните по очереди:

```powershell
Add-Migration InitialCreate -Project Library.Catalog.Api -StartupProject Library.Catalog.Api
Update-Database -Project Library.Catalog.Api -StartupProject Library.Catalog.Api
Add-Migration InitialCreate -Project Library.Reviews.Api -StartupProject Library.Reviews.Api
Update-Database -Project Library.Reviews.Api -StartupProject Library.Reviews.Api
Add-Migration InitialCreate -Project Library.Inventory.Api -StartupProject Library.Inventory.Api
Update-Database -Project Library.Inventory.Api -StartupProject Library.Inventory.Api
```

Перед Update-Database посмотрите Up: создаются только таблицы соответствующего нового сервиса. Если InitialCreate уже существует, повторно Add-Migration не выполняйте.

5. Запустите Readers (HTTPS 7257), Catalog (7260), Reviews (7261), Inventory (7262), используя профиль https. Настройте несколько запускаемых проектов в свойствах решения.
6. Откройте NewServices.http. Выполняйте запросы по порядку. После создания копируйте идентификаторы ответов в переменные сверху. readerId — настоящий читатель из Readers. Значения REPLACE нужно обязательно заменить.
7. /health проверяет процесс, /ready — доступность собственной БД; наличие таблиц и внешние сервисы проверяются функциональными запросами. OpenAPI доступен на /openapi/v1.json в Development.

## Проверка
- Создание книги: 201, GET: 200, изменение названия: 200. Повтор ISBN: 409. Неверный ISBN по формату или пустое название: 400.
- Создание экземпляра: 201 со статусом Available. Повтор инвентарного номера: 409. Неизвестный BookId: 404; недоступный каталог: 503.
- Бронирование: 200 Reserved. Повтор той же команды с тем же OperationId: 200. Попытка другого OperationId занять этот экземпляр: 409.
- Выдача с тем же OperationId: 200 OnLoan. Возврат: 200 Available. Чужой OperationId не может вернуть или освободить занятый экземпляр.
- Создание отзыва: 201. Повтор ReaderId+BookId: 409. Rating вне 1..5: 400. Несуществующий читатель/книга: 404.
- Средняя оценка после одного отзыва с Rating=5: count=1, averageRating=5. Измените оценку на 4, проверьте среднюю 4. Удалите отзыв: 204; повторный GET: 404; средняя для книги без отзывов: count=0, averageRating=null.
- Остановите Catalog: существующие экземпляры и отзывы читаются из своих БД, но создание новых возвращает 503. Запустите Catalog и повторите запрос.
- Для проверки конкурентности одновременно отправьте reserve одного свободного экземпляра с двумя разными OperationId: только один получит успех, второй — 409.

## Взаимодействия и границы
Catalog хранит описание издания: название, автор, ISBN (13 цифр). Inventory хранит физические экземпляры с уникальными инвентарными номерами. Reviews хранит одну оценку и текст от читателя на издание, а также рассчитывает среднюю оценку.

Inventory → GET Catalog /api/books/{id} при добавлении экземпляра.
Reviews → GET Catalog /api/books/{id} и GET Readers /api/readers/{id} при создании отзыва.
Чтение списков доступно с page и pageSize (1..100); у экземпляров и отзывов есть bookId, у каталога — search по названию/автору.

Для Loans/Reservations коллеги подготовлен POST Inventory /api/copies/{id}/state с телом {"operationId":"GUID","action":"reserve|checkout|release|return"}.
Один новый OperationId выделяется на цикл бронь → выдача → возврат; Reservations должен передать его Loans при выдаче забронированного экземпляра. Для выдачи без брони Loans генерирует новый OperationId. Возврат использует тот же идентификатор. Повтор команд поддерживается пока экземпляр находится в результате этой команды; постоянного журнала идемпотентности нет. Завершённый OperationId не переиспользуйте. Автоматического истечения брони нет.
Сервисы коллеги пока не изменены: им нужно вызвать этот контракт. Связь с оплатой/штрафами этим трём сервисам не требуется.
Удаление книг и экземпляров не предоставляется, чтобы не разрушать ссылки из других сервисов. Списание и архивирование можно добавить отдельными состояниями позже.
Авторизация пока соответствует стадии проекта: открытое локальное API, ReaderId поступает в запросе. После подключения регистрации необходимо брать ReaderId из токена и ограничить изменение/удаление отзывов владельцем, а операции фонда — сотрудником или доверенным сервисом.

## Назначение файлов
В каждом проекте:
- Program.cs регистрирует зависимости, обработку ошибок, HTTP-клиенты, журналы, OpenAPI и health endpoints.
- Data/*DbContext.cs описывает собственные таблицы, ограничения длины и уникальные индексы.
- Models/DbModels/*.cs описывает сущность хранения.
- Contracts/Create*.cs задаёт входные поля и правила их проверки.
- Models/Responses/*Response.cs задаёт DTO ответа и страницу результатов без выдачи EF-сущностей.
- Services/Interface/I*Service.cs задаёт контракт бизнес-логики.
- Services/*Service.cs выполняет проверки, обращения к зависимостям и операции с собственной БД.
- Controllers/*Controller.cs принимает HTTP-запросы и вызывает бизнес-сервис.
- Clients/DependenciesClient.cs проверяет существование внешнего объекта через HTTP.
- Infrastructure/ApiException.cs представляет ожидаемую ошибку с HTTP-статусом.
- Infrastructure/ApiExceptionHandler.cs преобразует ошибки в ProblemDetails и записывает их в журнал.
- HealthChecks/DatabaseHealthCheck.cs проверяет соединение со своей БД.
- Properties/launchSettings.json задаёт локальные порты и Development.
- appsettings.json задаёт адреса внешних сервисов без паролей.
- Reviews/Contracts/UpdateReviewRequest.cs разрешает менять только оценку и текст отзыва.
- Reviews/Models/Responses/RatingResponse.cs описывает количество оценок и среднюю оценку.
- Inventory/Contracts/StateRequest.cs описывает команду изменения состояния экземпляра.

