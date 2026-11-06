# Передача книг и запросы библиотеки
Сервис Library.Donations.Api, HTTPS 7263. Отдельная БД donations_db и роль donations_user.
Все действия с БД ниже выполняются пользователем; приложение не применяет миграции при запуске.

## Создание БД
В Query Tool базы postgres под администратором выполните:
```sql
CREATE ROLE donations_user LOGIN PASSWORD 'REPLACE_WITH_YOUR_PASSWORD';
```
Затем отдельно, вне транзакции:
```sql
CREATE DATABASE donations_db OWNER donations_user;
```
В секретах Library.Donations.Api:
```json
{
  "ConnectionStrings": {
    "DonationsDb": "Host=localhost;Port=5432;Database=donations_db;Username=donations_user;Password=REPLACE_WITH_YOUR_PASSWORD"
  }
}
```
В консоли диспетчера пакетов:
```powershell
Add-Migration InitialCreate -Project Library.Donations.Api -StartupProject Library.Donations.Api
Update-Database -Project Library.Donations.Api -StartupProject Library.Donations.Api
```
Таблицы donations, book_demands и история миграций. Для Inventory новой миграции не нужно: добавлен только PUT API на существующей схеме.

## Сценарии
1. Пользователь предлагает свою книгу: POST /api/donations. ReaderId проверяется через Readers. ISBN необязателен, если указан — 13 цифр.
2. Сотрудник находит или создаёт запись издания через Catalog. POST /api/donations/{id}/approve с BookId выбирает издание и переводит Pending в Approved. Если указан ISBN предложения, он должен совпасть с каталогом.
3. При отказе сотрудник вызывает /reject с причиной. Отклонять можно Pending.
4. Когда книга фактически принесена, сотрудник вызывает /receive. Сервис переводит Approved в Receiving и обращается к Inventory PUT /api/copies/{donationId}.
5. Фонд проверяет Catalog и создаёт один экземпляр с номером DON-{donationId без дефисов}. После успеха заявка становится Received и получает CopyId.
6. При сетевом сбое заявка остаётся Receiving: повторите /receive. Один и тот же ID экземпляра защищает от дублей даже после потери ответа. Изменение данных существующего экземпляра этим PUT запрещено.
7. Для книги, которой не хватает, библиотека публикует POST /api/book-demands. Здесь только сведения об издании, общее количество заинтересованных и примечание. Имена/ID искателей не хранятся и не возвращаются. Не вписывайте их в свободное примечание.
8. Донор отвечает обычной заявкой с DemandId. Для запроса с ISBN предложение обязано иметь тот же ISBN. Несколько людей могут предложить экземпляры по одному запросу.
9. GET /api/book-demands возвращает открытые запросы с InterestedCount и ReceivedCopies. Полученные экземпляры считаются из принятых заявок, повторный приём не увеличивает число.
10. PUT /api/book-demands/{id} позволяет сотруднику обновить число заинтересованных и закрыть запрос. После закрытия новые предложения к нему отклоняются; уже одобренные можно принять.

InterestedCount — число людей, ожидающих книгу, а не требуемое число экземпляров: одну книгу можно выдавать по очереди. Запрос закрывает сотрудник, автоматического закрытия по числу экземпляров нет.
Проверку отсутствия нужного издания сотрудник делает через поиск Catalog и список экземпляров Inventory. Публичный запрос допускается и при наличии всех экземпляров на руках.

## Выдача искателю
Полученный CopyId передаётся существующему сервису Loans/Reservations для бронирования и выдачи по его обычному процессу. Публичный запрос не раскрывает личность ожидающих и не назначает получателя. Приватная очередь ожидающих и факт выдачи относятся к Loans/Reservations.
Исходников этих сервисов коллеги в решении нет, поэтому автоматическая передача в них не подключена. Нужен их API-контракт; нельзя заменять создание реальной выдачи простым изменением статуса экземпляра в этом сервисе.
Связи с Payments/Fines/Reviews этому процессу не нужны.

## Проверка
Перезапустите обновлённый Inventory. Запустите Readers, Catalog, Inventory, Donations с профилем https.
Откройте Library.Donations.Api.http через Ctrl+O. Подставьте существующий readerId и bookId. ISBN должен совпасть с каталогом.
Проверяйте по порядку: ready 200, запрос библиотеки 201, предложение 201, approve 200 Approved, receive 200 Received, повтор receive — тот же CopyId, Inventory GET — один экземпляр, demand GET — ReceivedCopies=1.
Отдельно: приём Pending → 409; неизвестный ReaderId → 404; чужой ISBN при approve → 400; reject Pending → Rejected; approve отклонённой → 409; ответ на закрытый запрос → 409.
Остановите Inventory между approve и receive: получите 503 и Receiving. Запустите Inventory и повторите receive: Received без дубля.
Запросы /approve, /reject, /receive, POST/PUT book-demands предназначены сотруднику; после подключения авторизации ограничьте их ролью сотрудника. ReaderId до этого передаётся явно. Списки предложений с ReaderId предназначены сотруднику/владельцу, не для анонимной публичной страницы.
Сейчас выполнена проверка сборки; интеграционный прогон Donations требует создания БД пользователем.

## Файлы
- Models/DbModels/Donation.cs хранит предложение, решение сотрудника и результат приёма.
- Models/DbModels/BookDemand.cs хранит публичный запрос библиотеки без данных искателей.
- Contracts/Requests.cs задаёт входные DTO и ограничения.
- Models/Responses/Responses.cs задаёт DTO ответов и пагинацию.
- Data/DonationsDbContext.cs описывает обе таблицы и внутренний внешний ключ DemandId.
- Services/Interface/IDonationService.cs задаёт контракт бизнес-операций.
- Services/DonationService.cs управляет статусами и приёмом с повторными попытками.
- Clients/DependenciesClient.cs вызывает Readers, Catalog и Inventory через HTTP.
- Controllers/DonationsController.cs публикует API предложений и решений сотрудника.
- Controllers/BookDemandsController.cs публикует API запросов библиотеки.
- Infrastructure/ApiException.cs и ApiExceptionHandler.cs преобразуют ожидаемые ошибки и сбои в ProblemDetails.
- HealthChecks/DatabaseHealthCheck.cs проверяет соединение с БД.
- Program.cs подключает зависимости, логи, ошибки, OpenAPI и health.
- appsettings.json содержит адреса зависимостей.
- Properties/launchSettings.json задаёт локальные порты.

