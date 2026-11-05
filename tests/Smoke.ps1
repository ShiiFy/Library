#Requires -Version 5.1
param(
    [switch] $Existing,
    [ValidateRange(1024, 65529)][int] $BasePort = $(if ($Existing) { 5100 } else { 5200 })
)

$ErrorActionPreference = 'Stop'
if (-not $Existing -and $PSVersionTable.PSVersion -lt [version]'7.4') {
    throw 'Starting .NET processes requires PowerShell 7.4 or newer. Use -Existing to test Docker Compose with Windows PowerShell 5.1.'
}
. (Join-Path (Split-Path $PSScriptRoot) 'scripts/Demo.ps1')
$runArguments = @{
    BasePort = $BasePort
    Name = "smoke-$([guid]::NewGuid().ToString('N'))"
    LoanSeconds = 18
}
if (-not $Existing) {
    $runArguments.SigningKey = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
    $runArguments.InternalKey = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
}
$run = New-LibraryRun @runArguments
$http = New-LibraryHttpClient -TimeoutSeconds 8

function Assert-That([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
}

function Invoke-Library {
    param(
        [string] $Method, [string] $Service, [string] $Path, [string] $Token,
        [object] $Body, [int] $Expected = 200
    )
    $uri = $run.Urls[$Service] + $Path
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), $uri)
    $response = $null
    try {
        if ($Token) { $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token) }
        if ($null -ne $Body) {
            $json = ConvertTo-Json -InputObject $Body -Depth 6 -Compress
            $request.Content = [Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
        }
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
        $status = [int]$response.StatusCode
        $content = if ($null -ne $response.Content) { $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
        Assert-That ($status -eq $Expected) "$Method $Service$Path returned $status, expected ${Expected}. $content"
        Assert-That ($response.Headers.Contains('X-Request-Id')) "$Service did not return a request ID."
        if ($content) { return (ConvertFrom-Json -InputObject $content) }
    } finally {
        if ($null -ne $response) { $response.Dispose() }
        $request.Dispose()
    }
}

function Wait-Until {
    param([scriptblock] $Condition, [string] $Message)
    $deadline = [DateTime]::UtcNow.AddSeconds(35)
    do {
        if (& $Condition) { return }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw $Message
}

try {
    if (-not $Existing) {
        foreach ($name in $script:LibraryServices) { Start-LibraryService $run $name }
    }
    Wait-LibraryReady $run.Urls
    foreach ($name in $script:LibraryServices) {
        $health = Invoke-Library GET $name /health
        Assert-That ($health.service -eq $name.ToLowerInvariant()) "Unexpected health identity for $name."
        $spec = Invoke-Library GET $name /openapi/v1.json
        Assert-That ([bool]($spec.paths.PSObject.Properties.Name -match '^/api/')) "$name has no documented public API."
    }
    Write-Host 'Six health, readiness, and OpenAPI endpoints passed.'

    $first = [guid]::NewGuid()
    $second = [guid]::NewGuid()
    $third = [guid]::NewGuid()
    $alice = New-LibraryDemoToken -Subject $first -SigningKey $run.SigningKey
    $bob = New-LibraryDemoToken -Subject $second -SigningKey $run.SigningKey
    $carol = New-LibraryDemoToken -Subject $third -SigningKey $run.SigningKey
    $staff = New-LibraryDemoToken -Subject ([guid]::NewGuid()) -Role librarian -SigningKey $run.SigningKey
    $book = '10000000-0000-0000-0000-000000000001'
    $copy = '20000000-0000-0000-0000-000000000001'
    $copy2 = '20000000-0000-0000-0000-000000000002'

    $null = Invoke-Library GET Readers /api/readers/me -Expected 401
    $null = Invoke-Library GET Readers /api/readers/me -Token "x$alice" -Expected 401
    $null = Invoke-Library GET Readers "/internal/readers/$first/eligibility" $staff -Expected 401
    $null = Invoke-Library PUT Readers /api/readers/me $alice @{ name = 'Alice'; email = 'bad email' } -Expected 400
    $profile = Invoke-Library PUT Readers /api/readers/me $alice @{ name = 'Alice'; email = 'alice@example.test' }
    $profileAgain = Invoke-Library PUT Readers /api/readers/me $alice @{ name = 'Alice A'; email = 'alice@example.test' }
    Assert-That ($profile.cardNumber -eq $profileAgain.cardNumber) 'Updating a reader changed the library card.'
    $null = Invoke-Library PUT Readers /api/readers/me $bob @{ name = 'Bob'; email = 'bob@example.test' }
    $null = Invoke-Library PUT Readers /api/readers/me $carol @{ name = 'Carol'; email = 'carol@example.test' }
    $null = Invoke-Library GET Readers "/api/readers/$first" $bob -Expected 403

    $loan = [guid]::NewGuid()
    $issue = @{ id = $loan; readerId = $first; bookId = $book; copyId = $copy }
    $null = Invoke-Library POST Loans /api/loans $alice $issue -Expected 403
    $null = Invoke-Library PUT Readers "/api/readers/$first/restrictions" $staff @{ blocked = $true; loanLimit = 1; reason = 'Test block' }
    $null = Invoke-Library POST Loans /api/loans $staff $issue -Expected 409
    $null = Invoke-Library PUT Readers "/api/readers/$first/restrictions" $staff @{ blocked = $false; loanLimit = 1 }

    $null = Invoke-Library PUT Fines /api/fines/rules $staff @{ dailyMinor = 500; lostMinor = 20000; maxMinor = 50000 }
    $issued = Invoke-Library POST Loans /api/loans $staff $issue
    $issuedAgain = Invoke-Library POST Loans /api/loans $staff $issue
    Assert-That ($issued.dueAt -eq $issuedAgain.dueAt) 'Retry changed the due date.'
    $null = Invoke-Library POST Loans /api/loans $staff @{ id = [guid]::NewGuid(); readerId = $second; bookId = $book; copyId = $copy } -Expected 409
    $null = Invoke-Library POST Loans /api/loans $staff @{ id = [guid]::NewGuid(); readerId = $first; bookId = $book; copyId = $copy2 } -Expected 409

    $reservation = [guid]::NewGuid()
    $after = [guid]::NewGuid()
    $null = Invoke-Library POST Reservations /api/reservations $bob @{ id = $reservation; bookId = $book }
    $null = Invoke-Library POST Reservations /api/reservations $carol @{ id = $after; bookId = $book }
    $null = Invoke-Library POST Loans "/api/loans/$loan/renew" $alice @{ requestId = [guid]::NewGuid() } -Expected 409
    Wait-Until {
        @(Invoke-Library GET Notifications /api/notifications $alice | Where-Object kind -eq returnReminder).Count -ge 1
    } 'The return reminder was not delivered.'

    if (-not $Existing) { Stop-LibraryService $run Notifications }
    $pause = ([DateTimeOffset]$issued.dueAt - [DateTimeOffset]::UtcNow).TotalMilliseconds + 500
    if ($pause -gt 0) { Start-Sleep -Milliseconds ([int]$pause) }
    $returned = Invoke-Library POST Loans "/api/loans/$loan/return" $staff
    $null = Invoke-Library POST Loans "/api/loans/$loan/return" $staff
    Assert-That ($returned.status -eq 'returned') 'The loan was not returned.'
    Wait-Until {
        (Invoke-Library GET Reservations /api/reservations $bob | Where-Object id -eq $reservation).status -eq 'ready'
    } 'The first reader did not receive the returned copy.'
    Wait-Until { @(Invoke-Library GET Fines /api/fines $alice).Count -eq 1 } 'A fine was not charged.'
    if (-not $Existing) {
        Wait-Until {
            Select-String -LiteralPath (Join-Path $run.Directory 'Fines.log') -Pattern 'Delivery to Notifications failed' -Quiet
        } 'An unavailable notification target did not trigger an outbox retry.'
        Start-LibraryService $run Notifications
        Wait-LibraryReady $run.Urls -Names Notifications
    }

    $fine = Invoke-Library GET Fines /api/fines $alice
    Assert-That ($fine.status -eq 'outstanding' -and $fine.amountMinor -eq 500) 'The outstanding fine has the wrong amount.'
    $null = Invoke-Library POST Reservations "/api/reservations/$reservation/cancel" $bob
    $ready = Invoke-Library GET Reservations /api/reservations $carol | Where-Object id -eq $after
    Assert-That ($ready.status -eq 'ready' -and $ready.copyId -eq $copy) 'Cancelling a hold did not advance the queue.'
    $null = Invoke-Library POST Loans /api/loans $staff @{ id = [guid]::NewGuid(); readerId = $second; bookId = $book; copyId = $copy } -Expected 409
    $pickup = [guid]::NewGuid()
    $null = Invoke-Library POST Loans /api/loans $staff @{ id = $pickup; readerId = $third; bookId = $book; copyId = $copy }
    Wait-Until {
        (Invoke-Library GET Reservations /api/reservations $carol | Where-Object id -eq $after).status -eq 'collected'
    } 'The reservation was not collected.'
    $renewal = @{ requestId = [guid]::NewGuid() }
    $renewed = Invoke-Library POST Loans "/api/loans/$pickup/renew" $carol $renewal
    $renewedAgain = Invoke-Library POST Loans "/api/loans/$pickup/renew" $carol $renewal
    Assert-That ($renewed.renewalCount -eq 1 -and $renewedAgain.dueAt -eq $renewed.dueAt) 'Renewal was not idempotent.'
    $null = Invoke-Library POST Loans "/api/loans/$pickup/return" $staff
    Write-Host 'Reader access, lending, queue order, renewal, and the overdue fine passed.'

    $null = Invoke-Library PUT Notifications /api/notifications/preferences $alice @{
        returnReminders = $true; reservations = $true; fines = $true; payments = $false
    }
    $failed = [guid]::NewGuid()
    $null = Invoke-Library POST Payments /api/payments $bob @{ id = [guid]::NewGuid(); fineId = $fine.id } -Expected 403
    $null = Invoke-Library POST Payments /api/payments $alice @{ id = $failed; fineId = $fine.id }
    $null = Invoke-Library PUT Payments "/api/payments/$failed/result" $alice @{ approved = $true } -Expected 403
    $declined = Invoke-Library PUT Payments "/api/payments/$failed/result" $staff @{ approved = $false }
    Assert-That ($declined.status -eq 'failed') 'A declined payment did not fail.'
    Wait-Until {
        @(Invoke-Library GET Notifications "/api/notifications/attempts?readerId=$first" $staff |
            Where-Object result -eq suppressed).Count -eq 1
    } 'Notification preferences were not applied.'
    $null = Invoke-Library PUT Notifications /api/notifications/preferences $alice @{
        returnReminders = $true; reservations = $true; fines = $true; payments = $true
    }
    $payment = [guid]::NewGuid()
    $pending = Invoke-Library POST Payments /api/payments $alice @{ id = $payment; fineId = $fine.id }
    Assert-That ($pending.amountMinor -eq $fine.amountMinor) 'The payment did not use the amount quoted by Fines.'
    $null = Invoke-Library PUT Payments "/api/payments/$payment/result" $staff @{ approved = $true }
    $null = Invoke-Library PUT Payments "/api/payments/$payment/result" $staff @{ approved = $true }
    Wait-Until {
        (Invoke-Library GET Payments "/api/payments/$payment" $alice).status -eq 'succeeded'
    } 'The payment did not settle.'
    $settled = Invoke-Library GET Fines "/api/fines/$($fine.id)" $alice
    Assert-That ($settled.status -eq 'paid' -and $settled.paymentId -eq $payment) 'The fine was not paid by the expected payment.'
    Wait-Until {
        $inbox = @(Invoke-Library GET Notifications /api/notifications $alice)
        ($inbox.kind -contains 'fineCharged') -and ($inbox.kind -contains 'paymentSucceeded')
    } 'The fine and payment notifications did not arrive.'
    $notice = Invoke-Library GET Notifications /api/notifications $alice | Where-Object kind -eq paymentSucceeded
    Assert-That (@($notice).Count -eq 1) 'A retry created duplicate payment notifications.'
    $read = Invoke-Library PUT Notifications "/api/notifications/$($notice.id)/read" $alice
    Assert-That ($null -ne $read.readAt) 'The message was not marked as read.'
    Write-Host 'Payment failure, settlement, notification preferences, and inbox passed.'

    if (-not $Existing) {
        Stop-LibraryService $run Readers
        Start-LibraryService $run Readers
        Wait-LibraryReady $run.Urls -Names Readers
        $stored = Invoke-Library GET Readers /api/readers/me $alice
        Assert-That ($stored.cardNumber -eq $profile.cardNumber) 'The profile did not survive a service restart.'
        $files = Get-ChildItem (Join-Path $run.Directory 'data') -Filter '*_db.sqlite'
        Assert-That ($files.Count -eq 6) 'Expected six separate databases.'
        Write-Host 'Outbox retry, database separation, and restart persistence passed.'
    }
    $collected = Invoke-Library GET Reservations /api/reservations $carol | Where-Object id -eq $after
    $confirmed = Invoke-Library GET Payments "/api/payments/$payment" $alice
    Write-Host ''
    Write-Host 'Demo records returned by the APIs'
    @(
        [pscustomobject]@{ Service = 'Readers'; Result = 'card issued'; Id = $profile.id }
        [pscustomobject]@{ Service = 'Loans'; Result = $returned.status; Id = $returned.id }
        [pscustomobject]@{ Service = 'Reservations'; Result = $collected.status; Id = $collected.id }
        [pscustomobject]@{ Service = 'Fines'; Result = "$($settled.status), $($settled.amountMinor / 100) $($settled.currency)"; Id = $settled.id }
        [pscustomobject]@{ Service = 'Payments'; Result = $confirmed.status; Id = $confirmed.id }
        [pscustomobject]@{ Service = 'Notifications'; Result = "$($read.kind), read"; Id = $read.id }
    ) | Format-Table -AutoSize | Out-Host
    Write-Host 'Smoke test passed.'
} catch {
    if ($Existing) {
        Write-Host 'For Docker service logs, run docker compose --env-file .env.example logs --tail 50.'
    } else {
        Write-Host "Logs: $($run.Directory)"
    }
    throw
} finally {
    $http.Dispose()
    if (-not $Existing) {
        foreach ($name in $script:LibraryServices) { Stop-LibraryService $run $name }
    }
}
