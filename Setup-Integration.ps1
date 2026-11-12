$ErrorActionPreference = 'Stop'

$envFile = Join-Path $PSScriptRoot '.env'
if (Test-Path -LiteralPath $envFile) {
    Write-Host '.env уже существует.'
    return
}

$random = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $jwt = [byte[]]::new(32)
    $internal = [byte[]]::new(32)
    $database = [byte[]]::new(32)
    $random.GetBytes($jwt)
    $random.GetBytes($internal)
    $random.GetBytes($database)

    @(
        "LIBRARY_JWT_KEY=$([Convert]::ToBase64String($jwt))"
        "LIBRARY_INTERNAL_KEY=$([Convert]::ToBase64String($internal))"
        "LIBRARY_DB_PASSWORD=$([Convert]::ToBase64String($database))"
    ) | Set-Content -LiteralPath $envFile -Encoding ascii
    Write-Host 'Создан .env для локального запуска.'
}
finally {
    $random.Dispose()
}

