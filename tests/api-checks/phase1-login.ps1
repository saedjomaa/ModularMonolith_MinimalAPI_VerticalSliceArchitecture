param([string]$Base = 'http://localhost:5277')

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
$results = [System.Collections.Generic.List[object]]::new()

function Send-Request([string]$Method, [string]$Path, $Body = $null) {
    $msg = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), "$Base$Path")
    if ($null -ne $Body) { $msg.Content = [System.Net.Http.StringContent]::new(($Body | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json') }
    $resp = $client.SendAsync($msg).GetAwaiter().GetResult()
    [pscustomobject]@{ Status = [int]$resp.StatusCode; Body = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
}

function Add-Result([string]$Name, [bool]$Ok, [string]$Actual) {
    $results.Add([pscustomobject]@{ Result = $(if ($Ok) { 'PASS' } else { 'FAIL' }); Check = $Name; Actual = $Actual })
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$email = "login.$([guid]::NewGuid().ToString('N').Substring(0, 8))@coursehub.local"
$null = Send-Request POST '/users/register' @{ email = $email; password = 'Student#2026'; fullName = 'Login Tester'; phoneNumber = '0591234567' }

$r = Send-Request POST '/users/login' @{ email = $email; password = 'Student#2026' }
$json = $r.Body | ConvertFrom-Json
Add-Result 'Login success returns 200' ($r.Status -eq 200) $r.Status
Add-Result 'Body has tokenType/accessToken/refreshToken/expiresIn' ($json.tokenType -eq 'Bearer' -and $json.accessToken -and $json.refreshToken -and $json.expiresIn -gt 0) "tokenType=$($json.tokenType) expiresIn=$($json.expiresIn)"

$code = { param($resp) try { ($resp.Body | ConvertFrom-Json).code } catch { '' } }
$r = Send-Request POST '/users/login' @{ email = "nobody$email"; password = 'Student#2026' }
Add-Result 'Unknown email -> 401 Users.InvalidCredentials' ($r.Status -eq 401 -and (& $code $r) -eq 'Users.InvalidCredentials') "$($r.Status) $(& $code $r)"

$last = $null
for ($n = 1; $n -le 5; $n++) { $last = Send-Request POST '/users/login' @{ email = $email; password = 'Wrong#2026' } }
$r = Send-Request POST '/users/login' @{ email = $email; password = 'Student#2026' }
Add-Result 'After 5 wrong attempts -> 401 Users.LockedOut (even with right password)' ($r.Status -eq 401 -and (& $code $r) -eq 'Users.LockedOut') "$($r.Status) $(& $code $r)"

$results | Format-Table -AutoSize -Wrap | Out-String
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
