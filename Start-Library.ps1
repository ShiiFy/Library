param([int]$Offset=0)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$run=Join-Path $root '.run';New-Item $run -ItemType Directory -Force|Out-Null
$ports=@{Readers=7257;Fines=7258;Payments=7259;Catalog=7260;Reviews=7261;Inventory=7262;Donations=7263;Recommendations=7264;Logging=7265;Auth=7266;Loans=7267;Reservations=7268;Notifications=7269}
foreach($name in $ports.Keys){
$relative=if($name-in@('Loans','Reservations','Notifications')){"services/Library.$name/Library.$name.csproj"}else{"Library.$name.Api/Library.$name.Api.csproj"}
$project=Join-Path $root $relative
$port=$ports[$name]+$Offset
$argsList=@('run','--project',$project,'--no-build','--no-launch-profile','--','--environment','Development','--urls',"https://localhost:$port")
foreach($target in $ports.Keys){$url="https://localhost:$($ports[$target]+$Offset)";$argsList+=@("--Services:$target",$url,"--Services:${target}BaseUrl",$url)}
$p=Start-Process dotnet -ArgumentList $argsList -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run "$name-$Offset.log") -RedirectStandardError (Join-Path $run "$name-$Offset.err")
Write-Host "$name https://localhost:$port (launcher $($p.Id))"
}

