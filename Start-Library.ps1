param([string]$ProjectName = 'library')

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & ./Setup-Integration.ps1
    docker compose -p $ProjectName up --build -d
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось запустить Library через Docker Compose.' }
}
finally {
    Pop-Location
}
