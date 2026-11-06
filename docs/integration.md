# Как подключить ветку readers к сервисам коллеги

Шесть сервисов из `readers` можно запустить отдельным Compose-проектом и связать с проектом коллеги через общую сеть Docker. У каждой стороны остаются свои Dockerfile, настройки сборки и базы. Сервисы обмениваются HTTP-запросами, поэтому часть коллеги может работать на .NET 9, а `readers` — на .NET 10 внутри контейнеров.

## 1. Получить код и создать сеть

Выполните команды в PowerShell после публикации изменений на GitHub.

```powershell
git clone --single-branch --branch readers https://github.com/ShiiFy/Library.git Library.Readers
docker network create library-shared
```

Сеть создаётся один раз на ноутбуке с Docker. Если она уже существует, используйте её. Оба Compose-проекта должны запускаться в одном Docker Engine. Если демо-стек уже занимает порты 5101–5106, сначала остановите его из папки демо командой `docker compose --env-file .env.example stop`.

В папке `Library.Readers` создайте `docker-compose.shared.yml` с таким содержимым:

```yaml
networks:
  default:
    name: library-shared
    external: true
```

В Compose-файл коллеги добавьте внешнюю сеть и подключите к ней сервис фонда. Ниже `inventory` — пример имени сервиса. Сохраните остальные параметры контейнера и его существующие сети, через которые он обращается к каталогу или своей базе.

```yaml
services:
  inventory:
    environment:
      Library__InternalKey: ${LIBRARY_INTERNAL_KEY:?Set LIBRARY_INTERNAL_KEY in .env}
    networks:
      default: {}
      library_shared:
        aliases: [library-stock]

networks:
  library_shared:
    name: library-shared
    external: true
```

`library-stock` — сетевое имя фонда для Loans и Reservations. В примере ниже фонд слушает порт `8080` **внутри** своего контейнера. Если коллега использует другой внутренний порт, подставьте его в URL. Для шлюза коллеги добавьте `library_shared` к его существующим сетям. При интеграции с OIDC проверьте доступность URL поставщика токенов из контейнеров. [Сети между Compose-проектами](https://docs.docker.com/compose/how-tos/networking/#connecting-multiple-compose-projects)

## 2. Согласовать JWT и идентификаторы

Сервис входа коллеги выпускает токен, а ваши API его проверяют. Нужны следующие поля и значения.

| Поле | Соглашение |
| --- | --- |
| `sub` | UUID пользователя. Это же значение используется как `readerId`. |
| `iss` и `aud` | Издатель и аудитория токена. Должны совпадать с настройками принимающего API. |
| `role` | По умолчанию имя claim с ролью. Для операций сотрудника используйте значение `librarian` или `admin`. Имя claim можно настроить. |
| `exp` | Срок действия токена. Для проверки нужен действующий access token. |

После входа клиент выполняет `PUT /api/readers/me` с именем и email. Readers создаёт профиль с ID из `sub` и выдаёт отдельный `cardNumber`. Каталог и фонд передают `bookId` для книги и `copyId` для физического экземпляра. Все эти идентификаторы — UUID. У нескольких экземпляров одной книги общий `bookId` и разные `copyId`. Если у коллеги сейчас числовые ID, нужен стабильный маппинг числового ID в UUID на стороне адаптера или изменение контракта команды.

В папке `Library.Readers` создайте локальный `.env`. В примере Auth коллеги подписывает JWT через **HS256**.

```dotenv
ASPNETCORE_ENVIRONMENT=Production
LIBRARY_DEMO_INVENTORY=false
LIBRARY_INVENTORY_URL=http://library-stock:8080
LIBRARY_INTERNAL_KEY=<случайный внутренний ключ от 32 байт>
LIBRARY_AUTH_ISSUER=<точное значение iss из Auth>
LIBRARY_AUTH_AUDIENCE=<точное значение aud из Auth>
LIBRARY_AUTH_SIGNING_KEY=<ключ HS256 из Auth от 32 байт>
LIBRARY_AUTH_ROLE_CLAIM=role
```

Замените значения в угловых скобках. Ключ подписи должен соответствовать тем же UTF-8 байтам, которыми Auth подписывает токен. Если у коллеги **OIDC discovery**, задайте вместо `LIBRARY_AUTH_ISSUER` и `LIBRARY_AUTH_SIGNING_KEY` параметр `LIBRARY_AUTH_AUTHORITY` с HTTPS-адресом поставщика, доступным контейнерам. Аудитория и имя claim для роли по-прежнему задаются в `.env`.

Один и тот же `LIBRARY_INTERNAL_KEY` должен использоваться в `readers` и адаптере фонда. Он передаётся только между сервисами в `X-Library-Key`. JWT подписывается отдельным ключом. Храните реальные значения локально в `.env`, который исключён из Git. [Проверка JWT в ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/configure-jwt-bearer-authentication)

## 3. Подключить каталог и фонд

Коллеге нужно добавить два маршрута в сервис фонда или в адаптер над его существующим API. Если каталог и фонд разделены, адаптер может запрашивать книгу у каталога. Маршруты проверяют заголовок `X-Library-Key`. В примере настройка ключа на стороне коллеги называется `Library:InternalKey`.

| Запрос | Ответ `200 OK` | Отсутствующая запись |
| --- | --- | --- |
| `GET /internal/inventory/books/{bookId}` | `{ "bookId": "<uuid>" }` | `404` |
| `GET /internal/inventory/copies/{copyId}` | `{ "copyId": "<uuid>", "bookId": "<uuid>", "canCirculate": true }` | `404` |

`canCirculate` означает, что фонд разрешает выдавать экземпляр, например он в обороте и доступен по правилам фонда. Состояние займа хранится в Loans. Если фонду оно нужно, он вызывает `GET http://loans:8080/internal/loans/copies/{copyId}/status` с тем же внутренним ключом. Ответ `{ "available": true }` означает, что экземпляр свободен со стороны Loans. Учитывайте бронь и статус фонда при выборе экземпляра.

После поступления свободного экземпляра сотрудник может вызвать `POST /api/reservations/books/{bookId}/offer` с `{ "copyId": "<uuid>" }`. При обычном возврате Loans сам сообщает очереди об освобождении экземпляра.

## 4. Запустить и подключить шлюз, если он есть

Запустите проект коллеги его обычной командой Compose. Затем выполните команды из папки `Library.Readers`.

```powershell
docker compose -p library-readers-integrated --env-file .env -f docker-compose.yml -f docker-compose.shared.yml config --quiet
docker compose -p library-readers-integrated --env-file .env -f docker-compose.yml -f docker-compose.shared.yml up --build -d
docker compose -p library-readers-integrated --env-file .env -f docker-compose.yml -f docker-compose.shared.yml ps
```

Отдельное имя проекта создаёт отдельные тома для интеграционного запуска. Проверку можно начать с прямых адресов `http://127.0.0.1:5101`–`http://127.0.0.1:5106` на ноутбуке. Шлюз внутри Docker использует следующие адреса общей сети.

| Префикс | Адрес получателя |
| --- | --- |
| `/api/readers` | `http://readers:8080` |
| `/api/loans` | `http://loans:8080` |
| `/api/reservations` | `http://reservations:8080` |
| `/api/fines` | `http://fines:8080` |
| `/api/payments` | `http://payments:8080` |
| `/api/notifications` | `http://notifications:8080` |

Шлюз передаёт исходный путь и заголовок `Authorization: Bearer <token>`. Внутренние маршруты `/internal/**` оставьте внутри Docker-сети. Для связи запросов в логах можно передавать `X-Request-Id` в формате UUID.

## 5. Проверить связку на данных коллеги

1. Проверьте готовность всех шести баз через `GET /ready` на портах 5101–5106.
2. Войдите через Auth коллеги под тестовым читателем и получите его JWT. Передайте токен в `PUT /api/readers/me` с телом `{ "name": "Test Reader", "email": "reader@example.test" }`. Ответ `200` с `id`, совпадающим с `sub`, и `cardNumber` подтверждает связку Auth → Readers.
3. Возьмите из фонда тестовый экземпляр без действующей брони. С токеном сотрудника вызовите `POST /api/loans` с телом `{ "id": "<новый UUID займа>", "readerId": "<id профиля>", "bookId": "<UUID книги>", "copyId": "<UUID экземпляра>" }`. Статус `active` подтверждает, что прошли проверка сотрудника, запрос к фонду, проверка Readers и проверка Reservations.
4. Пока книга у первого читателя, создайте профиль второго читателя и с его токеном вызовите `POST /api/reservations` с телом `{ "id": "<новый UUID брони>", "bookId": "<тот же UUID книги>" }`. Затем сотрудник возвращает экземпляр через `POST /api/loans/{id}/return`. Через несколько секунд у второго читателя в `GET /api/reservations` должна быть бронь `ready`, а в `GET /api/notifications` — уведомление `reservationReady`.
5. Для проверки штрафа можно заранее задать в интеграционном `.env` параметр `LIBRARY_LOAN_SECONDS=15` и подождать истечения срока перед возвратом. Затем `GET /api/fines` с токеном заёмщика покажет начисление. `POST /api/payments` принимает `id` новой попытки и `fineId`. Сотрудник может имитировать одобрение через `PUT /api/payments/{id}/result` с `{ "approved": true }`. После обработки ожидаются `paid` у штрафа и `succeeded` у платежа.

Основные методы и тела запросов есть в [README](../README.md#rest-api) и в `/openapi/v1.json` на каждом порту. `Smoke.ps1 -Existing` рассчитан на отдельный демо-стек с демо-токенами и фиксированными ID. Для проверки подключения используйте токены Auth и записи фонда коллеги, как описано выше.

### Если запрос завершился ошибкой

| Ответ | Что проверить |
| --- | --- |
| `401` на бизнес-API | Заголовок Bearer, срок JWT, `iss`, `aud`, подпись и UUID в `sub`. |
| `403` при выдаче | В JWT сотрудника есть `librarian` или `admin` в настроенном поле роли. |
| `404` при выдаче | Профиль создан, книга и экземпляр существуют, а `copyId` относится к указанному `bookId`. |
| `409` при выдаче | Лимит читателя, блокировку, активный заём, бронь и разрешение `canCirculate`. |
| `503` или `504` при запросе к фонду | Сетевое имя и внутренний порт, наличие контейнера в `library-shared`, заголовок и совпадение внутреннего ключа. |

Посмотрите логи, чтобы проверить выдачу и бронь.

```powershell
docker compose -p library-readers-integrated --env-file .env -f docker-compose.yml -f docker-compose.shared.yml logs --tail 50 loans reservations
```

## Правила и доставка

- По умолчанию срок выдачи составляет 14 дней, срок получения брони — 2 дня. Продление допускается до двух раз до истечения срока и при отсутствии брони другого читателя. Сроки и период фоновых задач настраиваются через переменные окружения.
- Fines начисляет штраф при закрытии займа за каждый начавшийся день просрочки и фиксированную надбавку за потерю. Сотрудник может изменить ставки через `PUT /api/fines/rules`.
- Оплата в этой ветке демонстрационная. Для реального провайдера потребуется адаптер с проверкой подписи callback. Уведомления отображаются во встроенном ящике.
- Каждый сервис владеет своей SQLite-базой. Контейнеры обмениваются данными через API. Схема создаётся при первом запуске; для изменений схемы существующих баз понадобятся миграции.
