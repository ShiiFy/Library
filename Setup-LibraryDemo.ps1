param(
    [ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$ProjectName = 'library',
    [ValidateRange(1,65535)][int]$Port = 5173,
    [ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$KubernetesContext
)

$ErrorActionPreference = 'Stop'
$panel = "http://127.0.0.1:$Port"
$setupDevice = 'Подготовка демонстрационной библиотеки'
$sessions = @{}
$kube = @('--context', $KubernetesContext, '-n', 'library')
Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$handler.UseProxy = $false
$client = [System.Net.Http.HttpClient]::new($handler)
$requestTimeoutSeconds = if ($KubernetesContext) { 30 } else { 8 }
$client.Timeout = [TimeSpan]::FromSeconds($requestTimeoutSeconds)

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
        try {
            $response = $client.SendAsync($request).GetAwaiter().GetResult()
        }
        catch [System.Threading.Tasks.TaskCanceledException] {
            throw [TimeoutException]::new("$Method $Service$Path не ответил за $requestTimeoutSeconds сек.", $_.Exception)
        }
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

function Wait-LibraryApi($Service) {
    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    do {
        try {
            if ((Invoke-LibraryApi $Service '/ready' -AllowFailure).StatusCode -eq 200) { return }
        }
        catch [System.Net.Http.HttpRequestException] {}
        catch [TimeoutException] {}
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

function Get-LegacyText([string]$Value) {
    $bytes = [Text.Encoding]::UTF8.GetBytes($Value)
    foreach ($codePage in 1252, 1251) {
        [Text.Encoding]::GetEncoding($codePage).GetString($bytes)
    }
}

function Repair-CopyNumber($Copy, [string]$Number) {
    $copyId = [Guid]$Copy.id
    $oldNumber = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Copy.inventoryNumber))
    $newNumber = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Number))
    $sql = "UPDATE copies SET `"InventoryNumber`"=convert_from(decode('$newNumber','base64'),'UTF8') WHERE `"Id`"='$copyId' AND `"InventoryNumber`"=convert_from(decode('$oldNumber','base64'),'UTF8');"
    if ($KubernetesContext) {
        $sql | kubectl @kube exec -i deployment/postgres -- psql -X -v ON_ERROR_STOP=1 -U library -d inventory_db | Out-Null
    } else {
        $sql | docker compose -p $ProjectName exec -T postgres psql -X -v ON_ERROR_STOP=1 -U library -d inventory_db | Out-Null
    }
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось исправить номер демонстрационного экземпляра.' }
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
        if ($KubernetesContext) {
            kubectl @kube exec deployment/auth -- dotnet Library.Auth.Api.dll --promote-user $Account.email | Out-Null
        } else {
            docker compose -p $ProjectName exec -T auth dotnet Library.Auth.Api.dll --promote-user $Account.email | Out-Null
        }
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
    # Seed only databases hosted by the local stack.
    foreach ($service in 'auth','readers','catalog','inventory','reviews') {
        if ($KubernetesContext) {
            $environment = kubectl @kube exec "deployment/$service" -- printenv
            if ($LASTEXITCODE -ne 0) { throw "Не удалось проверить настройки сервиса $service." }
        } else {
            $container = docker compose -p $ProjectName ps -q $service
            if ($LASTEXITCODE -ne 0 -or -not $container) { throw "Запустите сервис $service перед подготовкой демонстрационных данных." }
            $environmentJson = docker inspect --format '{{json .Config.Env}}' $container
            if ($LASTEXITCODE -ne 0) { throw "Не удалось проверить настройки сервиса $service." }
            $environment = $environmentJson | ConvertFrom-Json
        }
        if (-not ($environment -match '^ConnectionStrings__\w+Db=Host=postgres;Database=\w+;')) {
            throw "Для $service используется внешняя база. Демонстрационные данные рассчитаны на локальный PostgreSQL."
        }
    }
    $directory = if ($KubernetesContext) { Join-Path $PSScriptRoot ".run/kubernetes/$KubernetesContext/demo" }
        else { Join-Path $PSScriptRoot ".run/demo/$ProjectName" }
    New-Item -Path $directory -ItemType Directory -Force | Out-Null
    if (-not $KubernetesContext) {
        docker compose -p $ProjectName up -d --no-build --no-deps frontend
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось запустить фронтенд.' }
    }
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
        }
        $demo = @{ profiles = $profiles; loanId = [Guid]::NewGuid() }
        [IO.File]::WriteAllText($accountsFile, (ConvertTo-Json -InputObject $demo -Depth 5))
    }
    foreach ($profile in $demo.profiles) { $sessions[$profile.key] = Open-DemoSession $profile }

    $catalog = Get-Content -LiteralPath 'frontend/public/demo-catalog.json' -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($PSVersionTable.PSEdition -eq 'Core') {
        [Text.Encoding]::RegisterProvider([Text.CodePagesEncodingProvider]::Instance)
    }
    $booksByIsbn = @{}
    foreach ($item in (Read-LibraryList catalog '/api/books')) { $booksByIsbn[$item.isbn] = $item }
    $books = @{}
    $copies = @{}
    foreach ($edition in ($catalog | Where-Object { $_.inventoryNumber })) {
        $book = $booksByIsbn[$edition.isbn]
        if (-not $book) {
            $book = Invoke-LibraryApi catalog '/api/books' POST @{
                title = $edition.title; author = $edition.author; isbn = $edition.isbn; genre = $edition.genre
            } $sessions.irina.token
        }
        else {
            $title = if ((Get-LegacyText $edition.title) -ccontains $book.title) { $edition.title } else { $book.title }
            $author = if ((Get-LegacyText $edition.author) -ccontains $book.author) { $edition.author } else { $book.author }
            $genre = if ($book.genre) { $book.genre } else { $edition.genre }
            if ($title -cne $book.title -or $author -cne $book.author -or $genre -cne $book.genre) {
                $book = Invoke-LibraryApi catalog "/api/books/$($book.id)" PUT @{
                    title = $title; author = $author; isbn = $book.isbn; genre = $genre
                } $sessions.irina.token
            }
        }
        $editionCopies = @(Read-LibraryList inventory "/api/copies?bookId=$($book.id)")
        $copy = $editionCopies | Where-Object inventoryNumber -ceq $edition.inventoryNumber | Select-Object -First 1
        $legacyNumbers = @(Get-LegacyText $edition.inventoryNumber)
        foreach ($legacy in ($editionCopies | Where-Object { $_.inventoryNumber -cin $legacyNumbers })) {
            $number = if ($copy) { $edition.inventoryNumber + '-ИМПОРТ-' + $legacy.id.Substring(0, 8) } else { $edition.inventoryNumber }
            Repair-CopyNumber $legacy $number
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

    $borrowedBook = $books['Мастер и Маргарита']
    $existingLoan = Invoke-LibraryApi loans "/api/loans/$($demo.loanId)" -Token $sessions.irina.token -AllowFailure
    if ($existingLoan.StatusCode -eq 404) {
        Invoke-LibraryApi loans '/api/loans' POST @{
            id = $demo.loanId; readerId = $sessions.maria.id
            bookId = $borrowedBook.id; copyId = $copies['Мастер и Маргарита'].id
        } $sessions.irina.token | Out-Null
    } elseif ($existingLoan.StatusCode -eq 200) {
        $loan = $existingLoan.Content | ConvertFrom-Json
        if ($loan.readerId -ne $sessions.maria.id -or $loan.bookId -ne $borrowedBook.id) {
            throw 'Сохранённая демонстрационная выдача относится к другой книге или читателю.'
        }
    } else {
        throw "Не удалось проверить демонстрационную выдачу. HTTP $($existingLoan.StatusCode)."
    }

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
    proxy_set_header Content-Type application/json;
    proxy_set_body '__BODY__';
    __AUTH_PROXY__
}
'@
    $authProxy = if ($KubernetesContext) { 'proxy_pass http://auth:8080/api/auth/login;' } else {
        'resolver 127.0.0.11 valid=5s ipv6=off; set $demo_auth auth:8080; proxy_pass http://$demo_auth/api/auth/login;'
    }
    $route = $route.Replace('__AUTH_PROXY__', $authProxy)
    foreach ($profile in $demo.profiles) {
        $payload = @{ email = $profile.email; password = $profile.password; device = 'Library' } |
            ConvertTo-Json -Compress
        $routes += "`n" + $route.Replace('__PROFILE__', $profile.key).Replace('__BODY__', $payload)
    }
    $publicProfiles = @($demo.profiles | Select-Object key,name,role)
    [IO.File]::WriteAllText((Join-Path $directory 'profiles.json'), (ConvertTo-Json -InputObject $publicProfiles))
    [IO.File]::WriteAllText((Join-Path $directory 'routes.conf'), $routes)
    if ($KubernetesContext) {
        $secretManifest = kubectl @kube create secret generic library-demo "--from-file=$directory/routes.conf" "--from-file=$directory/profiles.json" --dry-run=client -o json
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось подготовить Secret демопрофилей.' }
        $secretManifest | kubectl @kube apply --server-side -f -
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось обновить Secret демопрофилей.' }
    } else {
        docker compose -p $ProjectName exec -T frontend nginx -t
        if ($LASTEXITCODE -ne 0) { throw 'Проверка настроек Nginx завершилась ошибкой.' }
        docker compose -p $ProjectName exec -T frontend nginx -s reload
        if ($LASTEXITCODE -ne 0) { throw 'Не удалось обновить настройки Nginx.' }
        Write-Host "Демонстрационная библиотека готова. Откройте $panel/."
    }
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
