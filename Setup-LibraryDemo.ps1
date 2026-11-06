param(
    [ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$ProjectName = 'library',
    [ValidateRange(1,65535)][int]$Port = 5173
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$panel = "http://127.0.0.1:$Port"
$setupDevice = 'Подготовка демонстрационной библиотеки'
$sessions = @{}

function Invoke-LibraryApi($Service, $Path, $Method = 'GET', $Body = $null, $Token = $null, [switch]$AllowFailure) {
    $request = @{
        Uri = "$panel/backend/$Service$Path"
        Method = $Method
        TimeoutSec = 8
        NoProxy = $true
        SkipHttpErrorCheck = $true
    }
    if ($Token) { $request.Headers = @{ Authorization = "Bearer $Token" } }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json; charset=utf-8'
        $request.Body = $Body | ConvertTo-Json -Compress -Depth 5
    }
    $response = Invoke-WebRequest @request
    if ($AllowFailure) { return $response }
    if ([int]$response.StatusCode -notin 200..299) {
        throw "$Method $Service$Path вернул HTTP $($response.StatusCode)."
    }
    if ($response.Content -and $response.Headers['Content-Type'] -match 'json') {
        $response.Content | ConvertFrom-Json
    }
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
        if (-not $container) { throw "Запустите сервис $service перед подготовкой демонстрационных данных." }
        $environment = docker inspect --format '{{json .Config.Env}}' $container | ConvertFrom-Json
        if (-not ($environment -match '^ConnectionStrings__\w+Db=Host=postgres;Database=\w+;')) {
            throw "Для $service используется внешняя база. Демонстрационные данные рассчитаны на локальный PostgreSQL Compose."
        }
    }
    $directory = Join-Path $PSScriptRoot ".run/demo/$ProjectName"
    New-Item -Path $directory -ItemType Directory -Force | Out-Null
    docker compose -p $ProjectName up -d --no-build --no-deps frontend
    foreach ($service in 'auth','readers','catalog','inventory','reviews','loans') { Wait-LibraryApi $service }

    $accountsFile = Join-Path $directory 'accounts.json'
    if (Test-Path -LiteralPath $accountsFile) {
        $demo = Get-Content -LiteralPath $accountsFile -Raw | ConvertFrom-Json
    } else {
        $tag = [Guid]::NewGuid().ToString('N').Substring(0, 12)
        $profiles = @(
            @{ key = 'irina'; name = 'Ирина Волкова'; role = 'admin' }
            @{ key = 'maria'; name = 'Мария Соколова'; role = 'reader' }
            @{ key = 'alexey'; name = 'Алексей Орлов'; role = 'reader' }
            @{ key = 'elena'; name = 'Елена Морозова'; role = 'reader' }
        )
        foreach ($profile in $profiles) {
            $profile.email = "library-$tag-$($profile.key)@example.test"
            $profile.password = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
        }
        $demo = @{ profiles = $profiles; loanId = [Guid]::NewGuid() }
        $demo | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $accountsFile -Encoding utf8
    }
    foreach ($profile in $demo.profiles) { $sessions[$profile.key] = Open-DemoSession $profile }

    $catalog = Get-Content -LiteralPath 'frontend/public/demo-catalog.json' -Raw | ConvertFrom-Json
    $books = @{}
    $copies = @{}
    foreach ($edition in ($catalog | Where-Object { $_.inventoryNumber })) {
        $search = [Uri]::EscapeDataString($edition.title)
        $book = Read-LibraryList catalog "/api/books?search=$search" | Where-Object isbn -eq $edition.isbn | Select-Object -First 1
        if (-not $book) {
            $book = Invoke-LibraryApi catalog '/api/books' POST @{
                title = $edition.title; author = $edition.author; isbn = $edition.isbn
            } $sessions.irina.token
        }
        $copy = Read-LibraryList inventory "/api/copies?bookId=$($book.id)" |
            Where-Object inventoryNumber -eq $edition.inventoryNumber | Select-Object -First 1
        if (-not $copy) {
            $copy = Invoke-LibraryApi inventory '/api/copies' POST @{
                bookId = $book.id; inventoryNumber = $edition.inventoryNumber
            } $sessions.irina.token
        }
        $books[$edition.title] = $book
        $copies[$edition.title] = $copy
    }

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
            ConvertTo-Json -Compress -EscapeHandling EscapeNonAscii
        $routes += "`n" + $route.Replace('__PROFILE__', $profile.key).Replace('__BODY__', $payload)
    }
    $demo.profiles | Select-Object key,name,role | ConvertTo-Json -AsArray |
        Set-Content -LiteralPath (Join-Path $directory 'profiles.json') -Encoding utf8
    $routes | Set-Content -LiteralPath (Join-Path $directory 'routes.conf') -Encoding utf8
    docker compose -p $ProjectName exec -T frontend nginx -t *> $null
    docker compose -p $ProjectName exec -T frontend nginx -s reload *> $null
    Write-Host "Демонстрационная библиотека готова. Откройте $panel/."
}
finally {
    foreach ($session in $sessions.Values) {
        try { Invoke-LibraryApi auth '/api/auth/logout' POST -Token $session.token -AllowFailure | Out-Null }
        catch [System.Net.Http.HttpRequestException] {}
        catch [System.Threading.Tasks.TaskCanceledException] {}
    }
    Pop-Location
}
