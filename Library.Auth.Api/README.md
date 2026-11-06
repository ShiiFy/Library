# Auth: регистрация, JWT и сессии
Порт HTTPS 7266. Основа: https://github.com/BiTeRios/GameRequirements/blob/master/GameRequirements.Bll/BL/SessionBL.cs и Helper/Token/TokenService.cs.
Сохранены отдельные пользователь и сессии, access/refresh-пара и ротация refresh. Пароли заменены с SHA256 на PasswordHasher (PBKDF2 с солью). Refresh-токен в БД хранится только в виде SHA256-хеша случайного 48-байтового значения.

## Настройка
В pgAdmin под администратором:
```sql
CREATE ROLE auth_user LOGIN PASSWORD 'CHANGE_AUTH_PASSWORD';
```
Отдельно:
```sql
CREATE DATABASE auth_db OWNER auth_user;
```
Дважды выполните в PowerShell, чтобы получить два разных ключа (не публикуйте их):
```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```
Первый ключ — Jwt:SigningKey, второй — Internal:ProvisioningKey.
В секретах Library.Auth.Api:
```json
{
 "ConnectionStrings":{"AuthDb":"Host=localhost;Port=5432;Database=auth_db;Username=auth_user;Password=CHANGE_AUTH_PASSWORD"},
 "Jwt":{"SigningKey":"FIRST_GENERATED_KEY"},
 "Internal":{"ProvisioningKey":"SECOND_GENERATED_KEY"}
}
```
В существующие секреты Readers добавьте Internal, сохранив ConnectionStrings:
```json
{
 "ConnectionStrings":{"ReadersDb":"YOUR_EXISTING_CONNECTION_STRING"},
 "Internal":{"ProvisioningKey":"SECOND_GENERATED_KEY"}
}
```
Readers принимает PUT /internal/readers/{userId} только с этим ключом. Id нового профиля читателя равен Id учётной записи. Старые читатели автоматически по email не привязываются, чтобы не присвоить чужой профиль. Для переноса старых аккаунтов нужна отдельная подтверждённая процедура.
В консоли диспетчера пакетов:
```powershell
Add-Migration InitialCreate -Project Library.Auth.Api -StartupProject Library.Auth.Api
Update-Database -Project Library.Auth.Api -StartupProject Library.Auth.Api
```
Для Readers миграция не нужна. Перезапустите Readers и запустите Auth.
Если Readers недоступен при регистрации, учётная запись может уже быть сохранена, а ответ будет 503. После восстановления Readers выполните login: он безопасно создаст профиль с тем же ID.

## API и сроки
POST /api/auth/register: email, fullName, password (12..128 символов); ответ 201 с публичным пользователем. Роль всегда Reader; роль в запросе не принимается.
POST /api/auth/login: email, password, device; возвращает accessToken, refreshToken, сроки, userId и sessionId.
Access JWT: HS256, issuer Library.Auth, audience Library.Api, срок 10 минут; claims sub, sid, jti, role.
Refresh: случайный секрет, сессия живёт 30 дней от входа. Обновление не продлевает абсолютный срок сессии.
POST /api/auth/refresh принимает только refreshToken, поэтому работает после истечения accessToken. Старый refresh после успешного обмена больше не действует. Параллельные обмены защищены условным UPDATE; успешно выполнится один.
GET /api/auth/me, GET /api/auth/sessions требуют Authorization: Bearer ACCESS.
POST /api/auth/logout отзывает текущую сессию; POST /logout-all — все.
DELETE /api/auth/sessions/{id} отзывает только свою сессию.
POST /api/auth/change-password принимает currentPassword и newPassword, меняет хеш и отзывает все сессии.
На каждом защищённом запросе Auth проверяет наличие действующей сессии в своей БД. Отзыв немедленно действует в Auth.
30 запросов в минуту с IP на auth-контроллер, далее 429. За reverse proxy необходимо корректно настроить доверенные forwarded headers.
Токены возвращаются JSON для API-клиента; cookie-аутентификация не используется. При создании фронтенда отдельно выберите безопасное хранение refresh (например, HttpOnly cookie с защитой CSRF). Не помещайте токены в URL или логи.
При каждом входе создаётся отдельная сессия устройства. Для повторно предъявленного старого refresh возвращается 401; автоматический отзыв всей семьи при таком повторе не реализован.
Восстановление пароля по почте, подтверждение email и MFA пока не реализованы.

## Границы интеграции
Сервис Auth защищает свои endpoint'ы. Остальные бизнес-API ещё не переведены на JWT и проверки владения ресурсами. Наличие Auth само по себе не защищает Reviews/Payments/Readers и другие сервисы.
Следующий этап: JWT-проверка и роли во всех API, ReaderId из sub, серверная проверка владельца отзыва/платежа/заявки, служебная авторизация межсервисных вызовов. Нужно также определить способ проверки отзыва сессии в других API (онлайн introspection или ограниченное время access).
Нельзя просто раздать пользователям SigningKey: секрет используется только сервером. Для большого числа сервисов предпочтительна асимметричная подпись и публичные ключи проверки.
Никакая роль Staff/Admin не назначается открытым HTTP-запросом.

## Проверка после настройки БД
Откройте Library.Auth.Api.http. register → login → me → sessions → refresh → me с новым access → logout → me 401 → refresh 401.
Повтор email (включая другой регистр) → 409; неверный пароль → 401; короткий пароль → 400.
Создайте две сессии: после logout одной вторая действует. После logout-all обе отклоняются.
После change-password все старые access/refresh отклоняются, новый вход возможен только с новым паролем.
Проверьте повтор старого refresh → 401, одновременные refresh → только один успех.
Проверьте Readers GET /api/readers/{userId}; регистрация и повторные входы не создают несколько профилей.
При неверном provisioning key регистрация/вход не смогут подготовить профиль, ответ 503.
Сборка проверена; интеграционный прогон требует создания auth_db пользователем.

## Файлы
Models/DbModels/AuthUser.cs описывает пользователя и сессию.
Contracts/AuthRequests.cs содержит входные DTO и валидацию.
Models/Responses/AuthResponses.cs содержит безопасные ответы без хешей.
Data/AuthDbContext.cs задаёт таблицы, уникальность email и хеша refresh.
Services/TokenService.cs выпускает JWT и случайные refresh-токены.
Services/AuthService.cs управляет регистрацией, паролями, ротацией и отзывом сессий.
Services/ReaderProvisioner.cs создаёт профиль читателя через HTTP с отдельным ключом.
Services/Interface/IAuthService.cs задаёт контракт бизнес-логики.
Controllers/AuthController.cs публикует auth API.
Program.cs настраивает JWT, проверку сессий, лимиты запросов и ошибки.
Readers/Services/ReaderProvisioningService.cs содержит внутреннюю операцию создания профиля и защищённый HTTP endpoint.

