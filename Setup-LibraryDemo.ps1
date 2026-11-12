param(
    [ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$ProjectName = 'library',
    [ValidateRange(1,65535)][int]$Port = 5173
)

$ErrorActionPreference = 'Stop'
$panel = "http://127.0.0.1:$Port"
$setupDevice = 'Подготовка демонстрационной библиотеки'
$sessions = @{}
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$client = [System.Net.Http.HttpClient]::new($handler)
$client.Timeout = [TimeSpan]::FromSeconds(8)

Add-Type -AssemblyName System.Net.Http

function Invoke-LibraryApi($Service, $Path, $Method = 'GET', $Body = $null, $Token = $null, [switch]$AllowFailure) {
    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::new($Method), "$panel/backend/$Service$Path")
    try {
        if ($Token) {
            $request.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token)
        }
        if ($null -ne $Body) {
            $json = $Body | ConvertTo-Json -Compress -Depth 5
            $request.Content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
        }
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        try {
            $status = [int]$response.StatusCode
            $content = if ($response.Content) { $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
            if ($AllowFailure) { return @{ StatusCode = $status; Content = $content } }
            if (-not $response.IsSuccessStatusCode) { throw "$Method $Service$Path вернул HTTP $status." }
            if ($content -and $response.Content.Headers.ContentType.MediaType -match 'json') {
                $content | ConvertFrom-Json
            }
        }
        finally {
            $response.Dispose()
        }
    }
    finally {
        $request.Dispose()
    }
}
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.UseProxy = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(8)
    $message = New-Object System.Net.Http.HttpRequestMessage([System.Net.Http.HttpMethod]::new($Method), "$panel/backend/$Service$Path")
    $httpResponse = $null
    try {
        if ($Token) { $message.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $Token) }
        if ($null -ne $Body) {
            $json = $Body | ConvertTo-Json -Compress -Depth 5
            $message.Content = New-Object System.Net.Http.StringContent($json, [Text.Encoding]::UTF8, 'application/json')
        }
        $httpResponse = $client.SendAsync($message).GetAwaiter().GetResult()
        $content = $httpResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $response = [pscustomobject]@{
            StatusCode = [int]$httpResponse.StatusCode
            Content = $content
            Headers = @{ 'Content-Type' = [string]$httpResponse.Content.Headers.ContentType }
        }
        if ($AllowFailure) { return $response }
        if ($response.StatusCode -notin 200..299) { throw "$Method $Service$Path вернул HTTP $($response.StatusCode)." }
        if ($content -and $response.Headers['Content-Type'] -match 'json') { $content | ConvertFrom-Json }
    }
    finally {
        if ($httpResponse) { $httpResponse.Dispose() }
        $message.Dispose()
        $client.Dispose()
    }
}

function New-DemoPassword {
    $bytes = New-Object byte[] 32
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
        return ([BitConverter]::ToString($bytes)).Replace('-', '')
    }
    finally { $rng.Dispose() }
}
function Wait-LibraryApi($Service) {
    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    do {
        try {
            if ((Invoke-LibraryApi $Service '/ready' -AllowFailure).StatusCode -eq 200) { return }
        }
        catch [System.Net.Http.HttpRequestException] {}
        catch [System.Threading.Tasks.TaskCanceledException] {}
        Start-Sleep -Milliseconds 500
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Сервис $Service ещё не готов."
}

function Read-LibraryList($Service, $Path, $Token = $null) {
    $separator = if ($Path.Contains('?')) { '&' } else { '?' }
    $seen = 0
    for ($page = 1; ; $page++) {
        $result = Invoke-LibraryApi $Service "$Path${separator}page=$page&pageSize=100" -Token $Token
        $result.items
        $seen += $result.items.Count
        if ($seen -ge $result.totalCount -or $result.items.Count -eq 0) { return }
    }
}

function Open-DemoSession($Account) {
    $body = @{ email = $Account.email; password = $Account.password; device = $setupDevice }
    $login = Invoke-LibraryApi auth '/api/auth/login' POST $body -AllowFailure
    if ($login.StatusCode -eq 401) {
        Invoke-LibraryApi auth '/api/auth/register' POST @{
            email = $Account.email; password = $Account.password; fullName = $Account.name
        } | Out-Null
        $login = Invoke-LibraryApi auth '/api/auth/login' POST $body -AllowFailure
    }
    if ($login.StatusCode -ne 200) { throw "Auth вернул HTTP $($login.StatusCode) для демонстрационного профиля." }
    $access = ($login.Content | ConvertFrom-Json).accessToken
    $user = Invoke-LibraryApi auth '/api/auth/me' -Token $access
    if ($user.role -eq 'reader' -and $Account.role -eq 'admin') {
        Invoke-LibraryApi auth '/api/auth/logout' POST -Token $access | Out-Null
        docker compose -p $ProjectName exec -T auth dotnet Library.Auth.Api.dll --promote-user $Account.email | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось назначить роль администратора.' }
        $access = (Invoke-LibraryApi auth '/api/auth/login' POST $body).accessToken
        $user = Invoke-LibraryApi auth '/api/auth/me' -Token $access
    }
    if ($user.role -ne $Account.role) { throw 'Роль демонстрационного аккаунта не совпадает с ожидаемой.' }
    foreach ($session in (Invoke-LibraryApi auth '/api/auth/sessions' -Token $access |
        Where-Object { $_.device -eq $setupDevice -and -not $_.isCurrent })) {
        Invoke-LibraryApi auth "/api/auth/sessions/$($session.id)" DELETE -Token $access | Out-Null
    }
    @{ id = $user.id; token = $access }
}

Push-Location $PSScriptRoot
try {
    # Seed only the Compose-managed databases, including on a machine with external database settings.
    foreach ($service in 'auth','readers','catalog','inventory','reviews') {
        $container = docker compose -p $ProjectName ps -q $service
        if ($LASTEXITCODE -ne 0 -or -not $container) { throw "Запустите сервис $service перед подготовкой демонстрационных данных." }
        $environmentJson = docker inspect --format '{{json .Config.Env}}' $container
        if ($LASTEXITCODE -ne 0) { throw "Не удалось проверить настройки сервиса $service." }
        $environment = $environmentJson | ConvertFrom-Json
        if (-not ($environment -match '^ConnectionStrings__\w+Db=Host=postgres;Database=\w+;')) {
            throw "Для $service используется внешняя база. Демонстрационные данные рассчитаны на локальный PostgreSQL Compose."
        }
    }
    $directory = Join-Path $PSScriptRoot ".run/demo/$ProjectName"
    New-Item -Path $directory -ItemType Directory -Force | Out-Null
    docker compose -p $ProjectName up -d --no-build --no-deps frontend
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось запустить фронтенд.' }
    foreach ($service in 'auth','readers','catalog','inventory','reviews','loans') { Wait-LibraryApi $service }

    $accountsFile = Join-Path $directory 'accounts.json'
    if (Test-Path -LiteralPath $accountsFile) {
        $demo = Get-Content -LiteralPath $accountsFile -Raw -Encoding UTF8 | ConvertFrom-Json
    } else {
        $tag = [Guid]::NewGuid().ToString('N').Substring(0, 12)
        $profiles = @(
            @{ key = 'irina'; name = 'Ирина Волкова'; role = 'admin' }
            @{ key = 'maria'; name = 'Мария Соколова'; role = 'reader' }
            @{ key = 'alexey'; name = 'Алексей Орлов'; role = 'reader' }
            @{ key = 'elena'; name = 'Елена Морозова'; role = 'reader' }
        )
        $random = [Security.Cryptography.RandomNumberGenerator]::Create()
        try {
            foreach ($profile in $profiles) {
                $profile.email = "library-$tag-$($profile.key)@example.test"
                $passwordBytes = [byte[]]::new(32)
                $random.GetBytes($passwordBytes)
                $profile.password = [BitConverter]::ToString($passwordBytes).Replace('-', '')
            }
        }
        finally {
            $random.Dispose()
        foreach ($profile in $profiles) {
            $profile.email = "library-$tag-$($profile.key)@example.test"
            $profile.password = (New-DemoPassword)
        }
        $demo = @{ profiles = $profiles; loanId = [Guid]::NewGuid() }
        [IO.File]::WriteAllText($accountsFile, (ConvertTo-Json -InputObject $demo -Depth 5))
    }
    foreach ($profile in $demo.profiles) { $sessions[$profile.key] = Open-DemoSession $profile }

    $catalog = Get-Content -LiteralPath 'frontend/public/demo-catalog.json' -Raw -Encoding UTF8 | ConvertFrom-Json
    $books = @{}
    $copies = @{}
    foreach ($edition in ($catalog | Where-Object { $_.inventoryNumber })) {
        $search = [Uri]::EscapeDataString($edition.title)
        # ISBN survives a previous import made using the Windows ANSI code page.
        $book = Read-LibraryList catalog "/api/books" | Where-Object isbn -eq $edition.isbn | Select-Object -First 1
        if ($book -and ($book.title -cne $edition.title -or $book.author -cne $edition.author)) {
            $book = Invoke-LibraryApi catalog "/api/books/$($book.id)" PUT @{title=$edition.title; author=$edition.author; isbn=$edition.isbn} $sessions.irina.token
        }
        if (-not $book) {
            $book = Invoke-LibraryApi catalog '/api/books' POST @{
                title = $edition.title; author = $edition.author; isbn = $edition.isbn; genre = $edition.genre
            } $sessions.irina.token
        }
        elseif ($edition.genre -and -not $book.genre) {
            $book = Invoke-LibraryApi catalog "/api/books/$($book.id)" PUT @{
                title = $book.title; author = $book.author; isbn = $book.isbn; genre = $edition.genre
            } $sessions.irina.token
        }
        $editionCopies = @(Read-LibraryList inventory "/api/copies?bookId=$($book.id)")
        $copy = $editionCopies | Where-Object inventoryNumber -ceq $edition.inventoryNumber | Select-Object -First 1
        # Repair only known seed numbers corrupted by a previous Windows PowerShell ANSI import.
        foreach ($codePage in 1252,1251) {
            $broken = [Text.Encoding]::GetEncoding($codePage).GetString([Text.Encoding]::UTF8.GetBytes($edition.inventoryNumber))
            $legacy = $editionCopies | Where-Object inventoryNumber -ceq $broken | Select-Object -First 1
            if (-not $legacy) { continue }
            $newNumber = if ($copy) { $edition.inventoryNumber + '-ИМПОРТ-' + $legacy.id.Substring(0,8) } else { $edition.inventoryNumber }
            $encoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($newNumber))
            $oldEncoded = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($broken))
            $copyId = [guid]$legacy.id
            $sql = "UPDATE copies SET `"InventoryNumber`"=convert_from(decode('$encoded','base64'),'UTF8') WHERE `"Id`"='$copyId' AND `"InventoryNumber`"=convert_from(decode('$oldEncoded','base64'),'UTF8');"
            $sql | docker compose -p $ProjectName exec -T postgres psql -v ON_ERROR_STOP=1 -U library -d inventory_db | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Не удалось исправить номер демонстрационного экземпляра.' }
            if (-not $copy) { $copy = $legacy }
        }
        if (-not $copy) {
            $copy = Invoke-LibraryApi inventory '/api/copies' POST @{
                bookId = $book.id; inventoryNumber = $edition.inventoryNumber
            } $sessions.irina.token
        }
        $books[$edition.title] = $book
        $copies[$edition.title] = $copy
    }

    if (-not $books['Мастер и Маргарита'].id -or -not $copies['Мастер и Маргарита'].id) { throw 'Для демонстрационной выдачи отсутствует книга или экземпляр.' }
    $borrowedBook = $books['Мастер и Маргарита']
    Invoke-LibraryApi loans '/api/loans' POST @{
        id = $demo.loanId; readerId = $sessions.maria.id
        bookId = $borrowedBook.id; copyId = $copies['Мастер и Маргарита'].id
    } $sessions.irina.token | Out-Null

    $reviewedBook = $books['Вишнёвый сад']
    $review = Read-LibraryList reviews "/api/reviews?bookId=$($reviewedBook.id)" |
        Where-Object readerId -eq $sessions.elena.id | Select-Object -First 1
    if (-not $review) {
        Invoke-LibraryApi reviews '/api/reviews' POST @{
            bookId = $reviewedBook.id; readerId = $sessions.elena.id; rating = 5
            text = 'Короткая пьеса, к которой хочется вернуться. Особенно запомнился финал.'
        } $sessions.elena.token | Out-Null
    }

    $routes = @'
location = /demo/profiles.json {
    alias /etc/nginx/library-demo/profiles.json;
}
'@
    $route = @'
location = /backend/auth/api/auth/demo/__PROFILE__ {
    if ($request_method != POST) { return 405; }
    if ($local_demo_host = 0) { return 403; }
    if ($http_x_library_demo != "local") { return 403; }
    resolver 127.0.0.11 valid=5s ipv6=off;
    set $demo_auth auth:8080;
    proxy_set_header Content-Type application/json;
    proxy_set_body '__BODY__';
    proxy_pass http://$demo_auth/api/auth/login;
}
'@
    foreach ($profile in $demo.profiles) {
        $payload = @{ email = $profile.email; password = $profile.password; device = 'Library' } |
            ConvertTo-Json -Compress
        $routes += "`n" + $route.Replace('__PROFILE__', $profile.key).Replace('__BODY__', $payload)
    }
    $publicProfiles = @($demo.profiles | Select-Object key,name,role)
    [IO.File]::WriteAllText((Join-Path $directory 'profiles.json'), (ConvertTo-Json -InputObject $publicProfiles))
    [IO.File]::WriteAllText((Join-Path $directory 'routes.conf'), $routes)
    docker compose -p $ProjectName exec -T frontend nginx -t
    if ($LASTEXITCODE -ne 0) { throw 'Проверка настроек Nginx завершилась ошибкой.' }
    docker compose -p $ProjectName exec -T frontend nginx -s reload
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось обновить настройки Nginx.' }
    $profileJson = ConvertTo-Json -InputObject @($demo.profiles | Select-Object key,name,role)
    [IO.File]::WriteAllText((Join-Path $directory 'profiles.json'), $profileJson, (New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText((Join-Path $directory 'routes.conf'), $routes, (New-Object Text.UTF8Encoding($false)))
    docker compose -p $ProjectName exec -T frontend nginx -t
    if ($LASTEXITCODE -ne 0) { throw 'Ошибка конфигурации nginx.' }
    docker compose -p $ProjectName exec -T frontend nginx -s reload
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось обновить nginx.' }
    Write-Host "Демонстрационная библиотека готова. Откройте $panel/."
}
finally {
    foreach ($session in $sessions.Values) {
        try { Invoke-LibraryApi auth '/api/auth/logout' POST -Token $session.token -AllowFailure | Out-Null }
        catch [System.Net.Http.HttpRequestException] {}
        catch [System.Threading.Tasks.TaskCanceledException] {}
    }
    $client.Dispose()
    Pop-Location
}






