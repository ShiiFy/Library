#Requires -Version 7.4
param([ValidateRange(1024, 65529)][int] $BasePort = 5100)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Demo.ps1')

$run = New-LibraryRun -BasePort $BasePort
try {
    foreach ($name in $script:LibraryServices) { Start-LibraryService $run $name }
    Wait-LibraryReady $run.Urls
    foreach ($name in $script:LibraryServices) {
        Write-Host ("{0,-14} {1}/openapi/v1.json" -f $name, $run.Urls[$name])
    }
    Write-Host "Logs and databases: $($run.Directory)"
    Write-Host 'Press Ctrl+C to stop the six services.'
    while ($true) {
        foreach ($name in $script:LibraryServices) {
            if ($run.Processes[$name].HasExited) { throw "$name exited. See $($run.Directory)/$name.err.log" }
        }
        Start-Sleep -Seconds 1
    }
} finally {
    foreach ($name in $script:LibraryServices) { Stop-LibraryService $run $name }
}
