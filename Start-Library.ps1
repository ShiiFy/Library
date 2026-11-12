param([string]$ProjectName = 'library', [switch]$SkipDemoSetup)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & ./Setup-Integration.ps1
    docker compose -p $ProjectName up --build -d
    if ($LASTEXITCODE -ne 0) { throw 'Не удалось запустить Library через Docker Compose.' }
    if ($ProjectName -eq 'library' -and -not $SkipDemoSetup) {
        & ./Setup-LibraryDemo.ps1 -ProjectName $ProjectName
    }
}
finally {
    Pop-Location
}

