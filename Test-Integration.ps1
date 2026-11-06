$ErrorActionPreference='Stop'
$script:passed=0
function Call($method,$port,$path,$body,$expected,$token=$null){
$args=@{Method=$method;Uri="https://localhost:$port$path";SkipCertificateCheck=$true;SkipHttpErrorCheck=$true;TimeoutSec=20}
if($token){$args.Headers=@{Authorization="Bearer $token"}}
if($null-ne$body){$args.ContentType='application/json';$args.Body=ConvertTo-Json $body -Depth 8}
$r=Invoke-WebRequest @args
if([int]$r.StatusCode-ne$expected){throw "$method $port$path expected $expected, got $($r.StatusCode)"}
$script:passed++;Write-Host "PASS $method $port$path $expected"
if($r.Content){$content=if($r.Content-is[byte[]]){[Text.Encoding]::UTF8.GetString($r.Content)}else{$r.Content};try{return ($content|ConvertFrom-Json)}catch{}}
}
$tag=[DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString()
$password=[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$email="qa-integration-$tag@example.com"
$staff=Call POST 7866 '/api/auth/register' @{email=$email;fullName="QA Staff $tag";password=$password} 201
& dotnet run --project "$PSScriptRoot/Library.Auth.Api/Library.Auth.Api.csproj" --no-build --no-launch-profile -- --environment Development --promote-user $email
if($LASTEXITCODE-ne 0){throw 'Promotion failed'}
$login=Call POST 7866 '/api/auth/login' @{email=$email;password=$password;device='Integration QA'} 200
$admin=$login.accessToken
$reader=Call POST 7866 '/api/auth/register' @{email="qa-reader-$tag@example.com";fullName="QA Reader $tag";password=$password} 201
$readerLogin=Call POST 7866 '/api/auth/login' @{email="qa-reader-$tag@example.com";password=$password;device='Integration QA'} 200
$token=$readerLogin.accessToken
Call GET 7857 "/api/readers/$($reader.id)" $null 200 $token|Out-Null
Call GET 7857 "/api/readers/$($staff.id)" $null 403 $token|Out-Null
Call GET 7865 '/api/logs' $null 403 $token|Out-Null
Call POST 7860 '/api/books' @{title='Denied';author='QA';isbn=$tag} 403 $token|Out-Null
$book=Call POST 7860 '/api/books' @{title="QA Integrated $tag";author='QA Integration';isbn=$tag} 201 $admin
$copy=Call POST 7862 '/api/copies' @{bookId=$book.id;inventoryNumber="QA-$tag"} 201 $admin
$reservation=Call POST 7868 '/api/reservations' @{id=[guid]::NewGuid().ToString();bookId=$book.id} 200 $token
Call POST 7868 "/api/reservations/books/$($book.id)/offer" @{copyId=$copy.id} 200 $admin|Out-Null
$state=Call GET 7862 "/api/copies/$($copy.id)" $null 200
if($state.status-ne'Reserved'){throw 'Inventory not reserved'}
$loan=Call POST 7867 '/api/loans' @{id=[guid]::NewGuid().ToString();readerId=$reader.id;bookId=$book.id;copyId=$copy.id} 200 $admin
$state=Call GET 7862 "/api/copies/$($copy.id)" $null 200
if($state.status-ne'OnLoan'){throw 'Inventory not on loan'}
Call POST 7867 "/api/loans/$($loan.id)/lost" @{} 200 $admin|Out-Null
$fine=$null
for($i=0;$i-lt 15;$i++){$page=Call GET 7858 "/api/fines?readerId=$($reader.id)" $null 200 $admin;$fine=$page.items|Where-Object loanId -eq $loan.id|Select-Object -First 1;if($fine){break};Start-Sleep -Milliseconds 1000}
if(-not$fine){throw 'Fine not delivered'}
$payment=Call POST 7859 '/api/payments' @{fineId=$fine.id;idempotencyKey=[guid]::NewGuid().ToString()} 201 $token
Call POST 7859 "/api/payments/$($payment.id)/confirm" @{} 200 $admin|Out-Null
$fine=Call GET 7858 "/api/fines/$($fine.id)" $null 200 $token
if($fine.status-ne'Paid'){throw 'Fine not paid'}
$notices=@()
for($i=0;$i-lt 15;$i++){$notices=@(Call GET 7869 '/api/notifications' $null 200 $token);if($notices|Where-Object kind -eq 'paymentSucceeded'){break};Start-Sleep -Milliseconds 1000}
if(-not($notices|Where-Object kind -eq 'paymentSucceeded')){throw 'Payment notification missing'}
Call GET 7864 "/api/recommendations/readers/$($reader.id)" $null 200 $token|Out-Null
Call GET 7864 "/api/recommendations/readers/$($staff.id)" $null 403 $token|Out-Null
Call GET 7865 '/api/logs?pageSize=5' $null 200 $admin|Out-Null
$new=Call POST 7866 '/api/auth/refresh' @{refreshToken=$readerLogin.refreshToken} 200
Call POST 7866 '/api/auth/refresh' @{refreshToken=$readerLogin.refreshToken} 401|Out-Null
Call POST 7866 '/api/auth/logout' @{} 204 $new.accessToken|Out-Null
Call GET 7869 '/api/notifications' $null 401 $new.accessToken|Out-Null
Call GET 7857 "/api/readers/$($reader.id)" $null 401 $new.accessToken|Out-Null
"PASSED $script:passed"


