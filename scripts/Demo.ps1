#Requires -Version 5.1
Add-Type -AssemblyName System.Net.Http
$script:LibraryRoot = Split-Path $PSScriptRoot
$script:LibraryServices = @('Readers', 'Loans', 'Reservations', 'Fines', 'Payments', 'Notifications')
$script:DemoSigningKey = 'library-local-demo-jwt-signing-key-2026-only'
$script:DemoInternalKey = 'library-local-demo-internal-key-2026-only'

function New-LibraryDemoToken {
    param(
        [Parameter(Mandatory)][guid] $Subject,
        [ValidateSet('reader', 'librarian', 'admin')][string] $Role = 'reader',
        [string] $SigningKey = $script:DemoSigningKey
    )

    $encode = { param([byte[]] $Bytes) [Convert]::ToBase64String($Bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') }
    $header = & $encode ([Text.Encoding]::UTF8.GetBytes('{"alg":"HS256","typ":"JWT"}'))
    $claims = @{
        iss = 'library-demo'
        aud = 'library-api'
        sub = $Subject.ToString()
        role = $Role
        iat = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
        exp = [DateTimeOffset]::UtcNow.AddHours(1).ToUnixTimeSeconds()
    } | ConvertTo-Json -Compress
    $payload = & $encode ([Text.Encoding]::UTF8.GetBytes($claims))
    $body = "$header.$payload"
    $hmac = [Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($SigningKey))
    try {
        $signature = & $encode ($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($body)))
        "$body.$signature"
    } finally {
        $hmac.Dispose()
    }
}

function Start-LibraryService {
    param([hashtable] $Run, [string] $Name)

    $project = "Library.$Name"
    $serviceDir = Join-Path $script:LibraryRoot "services/$project"
    $dll = Join-Path $serviceDir "bin/Debug/net10.0/$project.dll"
    if (-not (Test-Path -LiteralPath $dll)) { throw "Build Library.sln first. Missing $dll" }
    $environment = @{
        ASPNETCORE_ENVIRONMENT = 'Development'
        DOTNET_ENVIRONMENT = 'Development'
        URLS = $Run.Urls[$Name]
        Data__Directory = (Join-Path $Run.Directory 'data')
        Auth__Authority = ''
        Auth__Issuer = ''
        Auth__SigningKey = ''
        Auth__Audience = 'library-api'
        Auth__RoleClaim = 'role'
        Auth__InternalKey = $Run.InternalKey
        Auth__DemoSigningKey = $Run.SigningKey
        Demo__Inventory = 'true'
        Jobs__IntervalSeconds = '1'
        Loans__DurationSeconds = [string]$Run.LoanSeconds
        Loans__ReminderLeadSeconds = [string]$Run.LoanSeconds
        Reservations__PickupSeconds = [string]$Run.PickupSeconds
    }
    foreach ($target in $script:LibraryServices) { $environment["Services__$target"] = $Run.Urls[$target] }
    $arguments = @{
        FilePath = 'dotnet'
        ArgumentList = ('"{0}"' -f $dll)
        Environment = $environment
        WorkingDirectory = $serviceDir
        RedirectStandardOutput = (Join-Path $Run.Directory "$Name.log")
        RedirectStandardError = (Join-Path $Run.Directory "$Name.err.log")
        PassThru = $true
    }
    if ($IsWindows) { $arguments.WindowStyle = 'Hidden' }
    $Run.Processes[$Name] = Start-Process @arguments
}

function Stop-LibraryService {
    param([hashtable] $Run, [string] $Name)

    $process = $Run.Processes[$Name]
    if ($null -ne $process) {
        if (-not $process.HasExited) {
            $process.Kill()
            $process.WaitForExit()
        }
        $process.Dispose()
        $Run.Processes.Remove($Name)
    }
}

function New-LibraryHttpClient {
    param([int] $TimeoutSeconds)

    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.UseProxy = $false
    $client = [Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds($TimeoutSeconds)
    $client
}

function Wait-LibraryReady {
    param([hashtable] $Urls, [string[]] $Names = $script:LibraryServices)

    $client = New-LibraryHttpClient -TimeoutSeconds 5
    try {
        foreach ($name in $Names) {
            $deadline = [DateTime]::UtcNow.AddSeconds(45)
            $ready = $false
            $lastError = ''
            do {
                try {
                    $json = $client.GetStringAsync("$($Urls[$name])/ready").GetAwaiter().GetResult()
                    $ready = (ConvertFrom-Json -InputObject $json).status -eq 'ready'
                    if ($ready) { break }
                } catch {
                    $lastError = $_.Exception.Message
                }
                Start-Sleep -Milliseconds 200
            } while ([DateTime]::UtcNow -lt $deadline)
            if (-not $ready) { throw "$name did not become ready at $($Urls[$name]). $lastError" }
        }
    } finally {
        $client.Dispose()
    }
}

function New-LibraryRun {
    param(
        [int] $BasePort = 5100,
        [int] $LoanSeconds = 15,
        [int] $PickupSeconds = 172800,
        [string] $Name = 'local',
        [string] $InternalKey = $script:DemoInternalKey,
        [string] $SigningKey = $script:DemoSigningKey
    )

    $urls = @{}
    for ($index = 0; $index -lt $script:LibraryServices.Count; $index++) {
        $urls[$script:LibraryServices[$index]] = "http://127.0.0.1:$($BasePort + $index + 1)"
    }
    $directory = Join-Path $script:LibraryRoot ".run/$Name"
    [void][IO.Directory]::CreateDirectory($directory)
    @{
        Urls = $urls
        Directory = $directory
        LoanSeconds = $LoanSeconds
        PickupSeconds = $PickupSeconds
        SigningKey = $SigningKey
        InternalKey = $InternalKey
        Processes = @{}
    }
}
