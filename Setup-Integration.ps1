$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$authProject=[xml](Get-Content (Join-Path $root 'Library.Auth.Api/Library.Auth.Api.csproj') -Raw)
$id=$authProject.Project.PropertyGroup.UserSecretsId | Where-Object {$_} | Select-Object -First 1
$path=Join-Path $env:APPDATA "Microsoft/UserSecrets/$id/secrets.json"
$auth=Get-Content $path -Raw | ConvertFrom-Json
if(-not $auth.Jwt.SigningKey -or -not $auth.Internal.ProvisioningKey){throw 'Настройте ключи в секретах Auth.'}
$config=@{
 Auth=@{Issuer='Library.Auth';Audience='Library.Api';SigningKey=$auth.Jwt.SigningKey;InternalKey=$auth.Internal.ProvisioningKey}
 Internal=@{ProvisioningKey=$auth.Internal.ProvisioningKey}
 Frontend=@{Origins=@('http://localhost:5173','http://localhost:3000')}
 Demo=@{Inventory=$false}
 Services=@{}
}
$ports=@{Readers=7257;Fines=7258;Payments=7259;Catalog=7260;Reviews=7261;Inventory=7262;Donations=7263;Recommendations=7264;Logging=7265;Auth=7266;Loans=7267;Reservations=7268;Notifications=7269}
foreach($name in $ports.Keys){$url="https://localhost:$($ports[$name])";$config.Services[$name]=$url;$config.Services["${name}BaseUrl"]=$url}
$config | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $root 'integration.settings.json') -Encoding utf8
Write-Host 'integration.settings.json создан. Ключи в вывод не записаны.'

