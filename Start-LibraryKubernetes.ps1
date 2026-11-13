param(
    [ValidatePattern('^[a-z0-9][a-z0-9_-]*$')][string]$Context = 'library-lab3',
    [switch]$Build,
    [switch]$SkipImageLoad,
    [switch]$SkipDemoSetup
)

$ErrorActionPreference = 'Stop'
if ($Build -and $SkipImageLoad) { throw 'Use -Build without -SkipImageLoad to deploy rebuilt images.' }

function Invoke-Cluster {
    kubectl --context $Context @args
    if ($LASTEXITCODE -ne 0) { throw "kubectl failed for context '$Context'." }
}

function Import-LibraryImages($Directory) {
    $minikube = (Get-Command minikube -CommandType Application -TotalCount 1 -ErrorAction SilentlyContinue).Source
    if (-not $minikube) {
        if ($env:ProgramFiles) {
            $installed = Join-Path $env:ProgramFiles 'Kubernetes/Minikube/minikube.exe'
            if (Test-Path -LiteralPath $installed) { $minikube = $installed }
        }
        if (-not $minikube) { throw 'Minikube is not installed or is missing from PATH.' }
    }

    & ./Setup-Integration.ps1
    $images = @(docker compose config --images | Sort-Object -Unique)
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the Compose image list.' }
    $localImages = @(docker image ls --format '{{.Repository}}:{{.Tag}}')
    if ($LASTEXITCODE -ne 0) { throw 'Could not list local Docker images.' }
    $missingImages = $images | Where-Object { $_ -notin $localImages }
    if ($Build -or ($missingImages | Where-Object { $_ -like 'library-*:lab3' })) {
        docker compose build
        if ($LASTEXITCODE -ne 0) { throw 'Could not build the Library images.' }
    }
    if ('postgres:17-alpine' -notin $localImages) {
        docker compose pull postgres
        if ($LASTEXITCODE -ne 0) { throw 'Could not download the PostgreSQL image.' }
    }

    $nodeArchitecture = Invoke-Cluster get node $Context -o 'jsonpath={.status.nodeInfo.architecture}'
    $archive = Join-Path $Directory "images-$([Guid]::NewGuid().ToString('N')).tar"
    try {
        Write-Host 'Exporting Docker images for Minikube...'
        docker image save --platform "linux/$nodeArchitecture" -o $archive @images
        if ($LASTEXITCODE -ne 0) { throw 'Could not export the Library images.' }
        Write-Host 'Loading images into Minikube. This may take several minutes...'
        & $minikube -p $Context image load $archive --overwrite=true
        if ($LASTEXITCODE -ne 0) { throw 'Could not load the Library images into Minikube.' }
    }
    finally {
        if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
    }
}

function Initialize-LibrarySecret($Directory) {
    $existing = Invoke-Cluster -n library get secret library-secrets --ignore-not-found -o name
    if ($existing) { return }

    $secretFile = Join-Path $Directory 'secrets.env'
    if (-not (Test-Path -LiteralPath $secretFile)) {
        $random = [Security.Cryptography.RandomNumberGenerator]::Create()
        try {
            $lines = foreach ($key in 'LIBRARY_JWT_KEY','LIBRARY_INTERNAL_KEY','LIBRARY_DB_PASSWORD') {
                $bytes = [byte[]]::new(32)
                $random.GetBytes($bytes)
                "$key=$([Convert]::ToBase64String($bytes))"
            }
            [IO.File]::WriteAllLines($secretFile, [string[]]$lines)
        }
        finally {
            $random.Dispose()
        }
    }
    Invoke-Cluster -n library create secret generic library-secrets "--from-env-file=$secretFile"
}

function Initialize-LibraryDemo($Directory) {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $listener.Stop()

    $kubectlCommand = Get-Command kubectl.exe -CommandType Application -ErrorAction Stop |
        Select-Object -First 1
    $kubectl = [string]$kubectlCommand.Source
    if ([string]::IsNullOrWhiteSpace($kubectl)) {
        throw 'Could not resolve kubectl.exe to a single executable path.'
    }
    $arguments = @('--context', $Context, '-n', 'library', 'port-forward', '--address', '127.0.0.1', 'svc/frontend', "${port}:80")
    $processOptions = @{
        FilePath = $kubectl
        ArgumentList = $arguments
        PassThru = $true
        RedirectStandardOutput = Join-Path $Directory 'seed-forward.log'
        RedirectStandardError = Join-Path $Directory 'seed-forward-error.log'
    }
    if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        $processOptions.WindowStyle = 'Hidden'
    }
    $forward = Start-Process @processOptions
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(30)
        $connected = $false
        do {
            if ($forward.HasExited) { throw 'Port forwarding failed. See seed-forward-error.log.' }
            try {
                $response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$port/" -TimeoutSec 2
                $connected = $response.StatusCode -eq 200
            } catch {}
            if (-not $connected) { Start-Sleep -Milliseconds 250 }
        } until ($connected -or [DateTime]::UtcNow -ge $deadline)
        if (-not $connected) { throw 'The frontend did not respond through port forwarding.' }
        & ./Setup-LibraryDemo.ps1 -KubernetesContext $Context -Port $port
    }
    finally {
        if (-not $forward.HasExited) { Stop-Process -Id $forward.Id }
    }

    Invoke-Cluster -n library rollout restart deployment/frontend
    Invoke-Cluster -n library rollout status deployment/frontend --timeout=180s
}

Push-Location $PSScriptRoot
try {
    Invoke-Cluster wait --for=condition=Ready "node/$Context" --timeout=60s
    $directory = Join-Path $PSScriptRoot ".run/kubernetes/$Context"
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    if (-not $SkipImageLoad) { Import-LibraryImages $directory }

    Invoke-Cluster apply -f k8s/namespace.yaml
    Initialize-LibrarySecret $directory
    Invoke-Cluster -n library apply -f k8s/postgres.yaml
    Invoke-Cluster -n library rollout status deployment/postgres --timeout=180s
    Invoke-Cluster apply -k k8s
    if ($Build) {
        Invoke-Cluster -n library rollout restart deployment -l app.kubernetes.io/component=backend
        Invoke-Cluster -n library rollout restart deployment/frontend
    }
    foreach ($deployment in (Invoke-Cluster -n library get deployments -o name)) {
        Invoke-Cluster -n library rollout status $deployment --timeout=300s
    }
    if (-not $SkipDemoSetup) {
        Write-Host 'Preparing demo accounts and catalog...'
        Initialize-LibraryDemo $directory
    }
    Invoke-Cluster -n library get 'deployments,pods,services,pvc'
    Write-Host "Open the Library with: kubectl --context $Context -n library port-forward svc/frontend 5180:80"
}
finally {
    Pop-Location
}
