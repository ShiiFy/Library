param([string]$ProjectName = 'library')

$ErrorActionPreference = 'Stop'
$script:passed = 0

function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    $script:passed++
    Write-Host "PASS $Message"
}

function Call($Method, $Port, $Path, $Body, $Expected, $Token, [hashtable]$Headers = @{}, [switch]$Quiet) {
    $request = @{
        Method = $Method
        Uri = "http://127.0.0.1:$Port$Path"
        Headers = $Headers.Clone()
        NoProxy = $true
        SkipHttpErrorCheck = $true
        TimeoutSec = 20
    }
    if ($Token) { $request.Headers.Authorization = "Bearer $Token" }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json $Body -Depth 8
    }

    $response = Invoke-WebRequest @request
    if ([int]$response.StatusCode -ne $Expected) {
        throw "$Method $Port$Path expected $Expected, got $($response.StatusCode). $($response.Content)"
    }
    if (-not $Quiet) {
        $script:passed++
        Write-Host "PASS $Method $Port$Path $Expected"
    }
    if ($response.Headers['Content-Type'] -match 'json' -and $response.Content) {
        return ($response.Content | ConvertFrom-Json)
    }
}

function Wait-For($Description, [scriptblock]$Probe) {
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    do {
        $result = & $Probe
        if ($result) { return $result }
        Start-Sleep -Milliseconds 500
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Timed out waiting for $Description"
}

foreach ($port in 7257..7269) {
    Wait-For "port $port readiness" {
        try {
            $ready = Invoke-WebRequest "http://127.0.0.1:$port/ready" -NoProxy -TimeoutSec 2 -SkipHttpErrorCheck
            $ready.StatusCode -eq 200
        } catch [System.Net.Http.HttpRequestException] {
            $false
        } catch [System.Threading.Tasks.TaskCanceledException] {
            $false
        }
    } | Out-Null
    Call GET $port '/ready' $null 200 | Out-Null
    Call GET $port '/openapi/v1.json' $null 200 | Out-Null
}

$tag = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString()
$password = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$email = "qa-staff-$tag@example.test"
$staff = Call POST 7266 '/api/auth/register' @{ email = $email; fullName = "QA Staff $tag"; password = $password } 201
docker compose --project-directory $PSScriptRoot -p $ProjectName exec -T auth dotnet Library.Auth.Api.dll --promote-user $email
if ($LASTEXITCODE -ne 0) { throw 'Promotion failed' }
$login = Call POST 7266 '/api/auth/login' @{ email = $email; password = $password; device = 'Integration QA' } 200
$admin = $login.accessToken
$reader = Call POST 7266 '/api/auth/register' @{ email = "qa-reader-$tag@example.test"; fullName = "QA Reader $tag"; password = $password } 201
$readerLogin = Call POST 7266 '/api/auth/login' @{ email = $reader.email; password = $password; device = 'Integration QA' } 200
$token = $readerLogin.accessToken
$next = Call POST 7266 '/api/auth/register' @{ email = "qa-next-$tag@example.test"; fullName = "QA Next $tag"; password = $password } 201
$nextLogin = Call POST 7266 '/api/auth/login' @{ email = $next.email; password = $password; device = 'Integration QA' } 200
$nextToken = $nextLogin.accessToken

$profile = Call GET 7257 "/api/readers/$($reader.id)" $null 200 $token
Check ($profile.id -eq $reader.id) 'Auth and Readers share the same user ID'
Call GET 7257 "/api/readers/$($staff.id)" $null 403 $token | Out-Null
Call GET 7265 '/api/logs' $null 403 $token | Out-Null
Call GET 7267 "/Internal/loans/readers/$($reader.id)/history" $null 401 $admin | Out-Null
Call GET 7257 "/Internal/readers/$($reader.id)/eligibility" $null 401 $admin | Out-Null
Call POST 7260 '/api/books' @{ title = 'Обыкновенная история'; author = 'Иван Гончаров'; isbn = $tag } 403 $token | Out-Null
$preflight = Invoke-WebRequest -Method Options 'http://127.0.0.1:7266/api/auth/login' -NoProxy -Headers @{
    Origin = 'http://localhost:5173'
    'Access-Control-Request-Method' = 'POST'
    'Access-Control-Request-Headers' = 'content-type'
}
Check ($preflight.Headers['Access-Control-Allow-Origin'] -contains 'http://localhost:5173') 'Frontend CORS preflight succeeds'

$book = Call POST 7260 '/api/books' @{ title = 'Обыкновенная история'; author = 'Иван Гончаров'; isbn = $tag; genre = 'Реализм' } 201 $admin
$copy = Call POST 7262 '/api/copies' @{ bookId = $book.id; inventoryNumber = "QA-$tag" } 201 $admin
$reservation = Call POST 7268 '/api/reservations' @{ id = [guid]::NewGuid(); bookId = $book.id } 200 $token
Call POST 7268 "/api/reservations/books/$($book.id)/offer" @{ copyId = $copy.id } 200 $admin | Out-Null
$state = Call GET 7262 "/api/copies/$($copy.id)" $null 200
Check ($state.status -eq 'Reserved' -and $state.operationId -eq $reservation.id) 'Inventory records the reservation'

$loanForm = @{ id = [guid]::NewGuid(); readerId = $reader.id; bookId = $book.id; copyId = $copy.id }
Call POST 7267 '/api/loans' $loanForm 403 $token | Out-Null
$loan = Call POST 7267 '/api/loans' $loanForm 200 $admin
Call POST 7267 '/api/loans' $loanForm 200 $admin | Out-Null
$state = Call GET 7262 "/api/copies/$($copy.id)" $null 200
Check ($state.status -eq 'OnLoan' -and $state.operationId -eq $loan.id) 'Inventory records the loan'
Wait-For 'collected reservation' {
    (Call GET 7268 '/api/reservations' $null 200 $token -Quiet) | Where-Object { $_.id -eq $reservation.id -and $_.status -eq 'collected' }
} | Out-Null

$queued = Call POST 7268 '/api/reservations' @{ id = [guid]::NewGuid(); bookId = $book.id } 200 $nextToken
Call POST 7267 "/api/loans/$($loan.id)/renew" @{ requestId = [guid]::NewGuid() } 409 $token | Out-Null
Call POST 7267 "/api/loans/$($loan.id)/return" $null 200 $admin | Out-Null
Wait-For 'returned copy to be offered to the next reader' {
    (Call GET 7268 '/api/reservations' $null 200 $nextToken -Quiet) | Where-Object { $_.id -eq $queued.id -and $_.status -eq 'ready' }
} | Out-Null
$state = Call GET 7262 "/api/copies/$($copy.id)" $null 200
Check ($state.status -eq 'Reserved' -and $state.operationId -eq $queued.id) 'Return offers the copy to the next reader'
Call POST 7268 "/api/reservations/$($queued.id)/cancel" $null 200 $nextToken | Out-Null
$state = Call GET 7262 "/api/copies/$($copy.id)" $null 200
Check ($state.status -eq 'Available') 'Cancelling the hold releases the copy'

$loanForm.id = [guid]::NewGuid()
$lostLoan = Call POST 7267 '/api/loans' $loanForm 200 $admin
$renewed = Call POST 7267 "/api/loans/$($lostLoan.id)/renew" @{ requestId = [guid]::NewGuid() } 200 $token
Check ($renewed.renewalCount -eq 1) 'Renewal succeeds when nobody is waiting'
Call POST 7267 "/api/loans/$($lostLoan.id)/lost" $null 200 $admin | Out-Null
$fine = Wait-For 'fine for the lost copy' {
    (Call GET 7258 "/api/fines?readerId=$($reader.id)" $null 200 $admin -Quiet).items |
        Where-Object loanId -eq $lostLoan.id | Select-Object -First 1
}
Wait-For 'lost inventory status' {
    (Call GET 7262 "/api/copies/$($copy.id)" $null 200 -Quiet).status -eq 'Lost'
} | Out-Null
Call GET 7258 "/api/fines/$($fine.id)" $null 403 $nextToken | Out-Null
$paymentBody = @{ fineId = $fine.id; idempotencyKey = [guid]::NewGuid() }
Call POST 7259 '/api/payments' $paymentBody 403 $nextToken | Out-Null
$payment = Call POST 7259 '/api/payments' $paymentBody 201 $token
$replay = Call POST 7259 '/api/payments' $paymentBody 200 $token
Check ($replay.id -eq $payment.id) 'Payment creation is idempotent'
Call POST 7259 "/api/payments/$($payment.id)/confirm" $null 200 $admin | Out-Null
$fine = Call GET 7258 "/api/fines/$($fine.id)" $null 200 $token
Check ($fine.status -eq 'Paid') 'Payment settles the fine'
Wait-For 'reservation, fine and payment notifications' {
    $kinds = @(Call GET 7269 '/api/notifications' $null 200 $token -Quiet).kind
    ($kinds -contains 'reservationReady') -and ($kinds -contains 'fineCharged') -and ($kinds -contains 'paymentSucceeded')
} | Out-Null
$inbox = @(Call GET 7269 '/api/notifications' $null 200 $token)
Call PUT 7269 "/api/notifications/$($inbox[0].id)/read" $null 200 $token | Out-Null

$review = Call POST 7261 '/api/reviews' @{ bookId = $book.id; readerId = $reader.id; rating = 5; text = 'Integration review' } 201 $token
Call DELETE 7261 "/api/reviews/$($review.id)" $null 403 $nextToken | Out-Null
Call GET 7261 "/api/reviews/books/$($book.id)/rating" $null 200 | Out-Null
$demand = Call POST 7263 '/api/book-demands' @{ title = $book.title; author = $book.author; isbn = $book.isbn } 201 $admin
Call GET 7263 "/api/book-demands/$($demand.id)" $null 200 | Out-Null
$donation = Call POST 7263 '/api/donations' @{
    readerId = $reader.id; demandId = $demand.id; title = $book.title
    author = $book.author; isbn = $book.isbn; condition = 'Good'
} 201 $token
Call GET 7263 "/api/donations/$($donation.id)" $null 200 $token | Out-Null
Call POST 7263 "/api/donations/$($donation.id)/approve" @{ bookId = $book.id } 200 $admin | Out-Null
$received = Call POST 7263 "/api/donations/$($donation.id)/receive" $null 200 $admin
Call GET 7262 "/api/copies/$($received.copyId)" $null 200 | Out-Null
Check ($received.status -eq 'Received') 'Donation creates a copy in Inventory'

Call PUT 7264 "/api/recommendations/readers/$($reader.id)/preferences" @{ preferredAuthor = $book.author } 200 $token | Out-Null
$recommendations = @(Call GET 7264 "/api/recommendations/readers/$($reader.id)" $null 200 $token)
Check ($recommendations.bookId -notcontains $book.id) 'Recommendations exclude the reader''s borrowed book'
Call GET 7264 "/api/recommendations/readers/$($staff.id)" $null 403 $token | Out-Null
Wait-For 'centralized logs from Loans and Catalog' {
    $logs = Call GET 7265 '/api/logs?source=loans&pageSize=1' $null 200 $admin -Quiet
    $catalogLogs = Call GET 7265 '/api/logs?source=Library.Catalog.Api&pageSize=1' $null 200 $admin -Quiet
    $logs.totalCount -gt 0 -and $catalogLogs.totalCount -gt 0
} | Out-Null
Write-Host 'PASS Logs receives requests from Loans and Catalog'

$new = Call POST 7266 '/api/auth/refresh' @{ refreshToken = $readerLogin.refreshToken } 200
Call POST 7266 '/api/auth/refresh' @{ refreshToken = $readerLogin.refreshToken } 401 | Out-Null
Call POST 7266 '/api/auth/logout' $null 204 $new.accessToken | Out-Null
Call GET 7269 '/api/notifications' $null 401 $new.accessToken | Out-Null
Call GET 7257 "/api/readers/$($reader.id)" $null 401 $new.accessToken | Out-Null

"PASSED $script:passed checks"
