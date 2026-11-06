# Рекомендации и централизованный журнал
Созданы Library.Recommendations.Api (HTTPS 7264) и Library.Logging.Api (HTTPS 7265).
Структура: Controllers → Services/Interface + Services → Data; входные Contracts, выходные Models/Responses и Models/DbModels разделены. Namespace оформлены блоками.

## Базы и роли
В pgAdmin, Query Tool базы postgres под администратором:
```sql
CREATE ROLE recommendations_user LOGIN PASSWORD 'CHANGE_RECOMMENDATIONS_PASSWORD';
CREATE ROLE logging_user LOGIN PASSWORD 'CHANGE_LOGGING_PASSWORD';
```
Каждую команду создания БД выполните отдельно:
```sql
CREATE DATABASE recommendations_db OWNER recommendations_user;
```
```sql
CREATE DATABASE logging_db OWNER logging_user;
```
В секретах Library.Recommendations.Api:
```json
{"ConnectionStrings":{"RecommendationsDb":"Host=localhost;Port=5432;Database=recommendations_db;Username=recommendations_user;Password=CHANGE_RECOMMENDATIONS_PASSWORD"}}
```
В секретах Library.Logging.Api:
```json
{"ConnectionStrings":{"LoggingDb":"Host=localhost;Port=5432;Database=logging_db;Username=logging_user;Password=CHANGE_LOGGING_PASSWORD"}}
```
В консоли диспетчера пакетов:
```powershell
Add-Migration InitialCreate -Project Library.Recommendations.Api -StartupProject Library.Recommendations.Api
Update-Database -Project Library.Recommendations.Api -StartupProject Library.Recommendations.Api
Add-Migration InitialCreate -Project Library.Logging.Api -StartupProject Library.Logging.Api
Update-Database -Project Library.Logging.Api -StartupProject Library.Logging.Api
```
Таблицы reader_preferences и logs соответственно. Миграции остальных сервисов не требуются.

## Рекомендации
Сервис проверяет ReaderId через Readers, получает каталог и отзывы через API, а предпочтение автора хранит в своей БД.
Книги, которым читатель уже поставил оценку, исключаются. Автор положительно оценённой книги (4–5) или явно выбранный автор получает бонус +2.
Оценка книги сглажена: (сумма оценок + 15) / (количество оценок + 5). Для книги без оценок базовый балл 3. Это балл ранжирования, не оценка по пятибалльной шкале.
Сортировка: балл по убыванию, затем BookId. Возвращаются название, автор, балл и объяснение.
Без предпочтений доступны общие рекомендации. limit от 1 до 50.
История выдач Loans не подключена: API коллеги отсутствует в текущем решении. Исключаются оценённые книги, а не все прочитанные.
Для лабораторного объёма данные загружаются страницами до 10000 записей на источник. Превышение лимита или недоступная зависимость возвращают 503, а не неполный результат. Доступность экземпляров не учитывается.

## Логирование
POST /api/logs принимает событие с уникальным Id. Повтор того же события безопасен, другие данные с тем же Id дают 409.
GET /api/logs поддерживает source (имя сервиса), level, requestId, page, pageSize.
В Shared/RequestLogForwarding.cs реализованы общие очередь и фоновый отправитель HTTP-журнала; это общий исходный файл, не новый микросервис.
Он подключён как linked source в Readers, Fines, Payments, Catalog, Inventory, Reviews, Donations, Recommendations.
После перезапуска этих сервисов запросы отправляются в Logging автоматически. Сам Logging себе запросы не пересылает.
Записываются метод, шаблон маршрута, статус, service и requestId. Тела, пароли, query string не отправляются. Подробные ILogger-сообщения и stack trace остаются в локальном консольном журнале.
Адрес по умолчанию https://localhost:7265. Можно переопределить Services:LoggingBaseUrl в конфигурации каждого отправителя.
Очередь в памяти ограничена 1000 событиями; три попытки отправки с тем же Id. При переполнении, остановке процесса или длительном сбое возможна потеря центральных записей; локальные логи сохраняют независимость от сервиса Logging. Это не надёжный аудит финансовых операций.
Хранение журнала пока без автоматического удаления: для длительного использования потребуется политика хранения.
Авторизация отложена: доступ к журналу и предпочтениям необходимо ограничить после реализации входа.

## Порядок проверки
1. Создайте роли, базы, секреты и миграции.
2. Запустите Logging, Readers, Catalog, Reviews и Recommendations с профилем https.
3. /ready обоих новых сервисов должен вернуть 200 Healthy. /health проверяет только процесс.
4. Откройте HTTP-файлы внутри новых проектов через Ctrl+O.
5. Создайте/возьмите читателя и несколько книг разных авторов. Установите предпочтение автора.
6. Получите рекомендации, проверьте бонус автора и причину. Оцените одну книгу через Reviews и убедитесь, что она исчезла из рекомендаций.
7. limit=0 → 400; неизвестный читатель → 404; недоступный Catalog/Reviews → 503.
8. Отправьте запись в Logging два раза с одинаковыми данными — один Id и одна запись. Измените Message при том же Id → 409.
9. Выполните запрос к Catalog, подождите несколько секунд, GET Logging /api/logs?source=Library.Catalog.Api должен показать запись. RequestId совпадает с X-Request-ID ответа каталога.
10. Остановите Logging и проверьте, что основной API продолжает отвечать. Записи в период сбоя могут не попасть в центральный журнал после исчерпания попыток.
Интеграционные проверки новых БД возможны после их создания пользователем.

## Назначение файлов
Program.cs регистрирует зависимости и HTTP-конвейер.
Data/*DbContext.cs задаёт таблицы и индексы собственной БД.
Models/DbModels/*.cs описывает сохраняемые сущности.
Contracts/*.cs описывает входные поля и ограничения.
Models/Responses/*.cs описывает ответы без EF-сущностей.
Services/Interface/*.cs задаёт контракт бизнес-логики.
Services/*.cs реализует ранжирование или работу с журналом.
Controllers/*.cs публикует HTTP-операции.
Recommendations/Clients/LibraryClient.cs получает страницы каталога, отзывов и проверяет читателя.
Infrastructure/*.cs формирует ProblemDetails для ошибок.
HealthChecks/*.cs проверяет соединение с БД.
Shared/RequestLogForwarding.cs отправляет журнал запросов в фоне.

