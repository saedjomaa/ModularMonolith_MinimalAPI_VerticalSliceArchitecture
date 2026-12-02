param([string]$Base = 'http://localhost:5277')

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
$results = [System.Collections.Generic.List[object]]::new()

function Send-Request([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null) {
    $msg = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), "$Base$Path")
    if ($Token) { $msg.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token) }
    if ($null -ne $Body) { $msg.Content = [System.Net.Http.StringContent]::new(($Body | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json') }
    $resp = $client.SendAsync($msg).GetAwaiter().GetResult()
    [pscustomobject]@{ Status = [int]$resp.StatusCode; Body = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
}

function Test-Problem([string]$Name, $Response, [int]$Status, [string]$Code, [string]$ErrorKey = $null) {
    $problems = @()
    $json = $null
    try { $json = $Response.Body | ConvertFrom-Json } catch { $problems += 'body is not JSON' }
    if ($Response.Status -ne $Status) { $problems += "status $($Response.Status)" }
    if ($json) {
        foreach ($field in 'type', 'title', 'status', 'instance', 'code', 'traceId') {
            if (-not $json.PSObject.Properties[$field]) { $problems += "missing $field" }
        }
        if ($json.code -ne $Code) { $problems += "code '$($json.code)'" }
        if ($Status -eq 400) {
            if (-not $json.errors) { $problems += 'missing errors' }
            else {
                $keys = @($json.errors.PSObject.Properties.Name)
                $notCamel = $keys | Where-Object { $_ -and $_ -cmatch '^[A-Z]' }
                if ($notCamel) { $problems += "PascalCase keys: $($notCamel -join ',')" }
                if ($ErrorKey -and $keys -notcontains $ErrorKey) { $problems += "no errors.$ErrorKey (keys: $($keys -join ','))" }
            }
        }
        elseif ($json.PSObject.Properties['errors']) { $problems += 'unexpected errors on non-400' }
    }
    $results.Add([pscustomobject]@{
        Result = $(if ($problems) { 'FAIL' } else { 'PASS' }); Case = $Name; Status = $Response.Status
        Code = $(if ($json) { $json.code } else { '' }); Issues = ($problems -join '; ') })
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$email = "shape.$([guid]::NewGuid().ToString('N').Substring(0, 8))@coursehub.local"
$good = @{ email = $email; password = 'Student#2026'; fullName = 'Shape Tester'; phoneNumber = '0591234567' }
$null = Send-Request POST '/users/register' $good
$student = (Send-Request POST '/users/login' @{ email = $email; password = 'Student#2026' }).Body | ConvertFrom-Json

Test-Problem 'Invalid register (DataAnnotations)' (Send-Request POST '/users/register' @{ email = 'bad'; password = '1'; fullName = ''; phoneNumber = '' }) 400 'Validation.Failed' 'email'
Test-Problem 'Weak password (Identity)' (Send-Request POST '/users/register' @{ email = "w$email"; password = 'abcdefgh'; fullName = 'Weak'; phoneNumber = '0591234567' }) 400 'Users.IdentityValidation' 'password'
Test-Problem 'Whitespace full name (Domain)' (Send-Request PUT '/users/me' @{ fullName = '   x'.Substring(0, 3); phoneNumber = '0591234567' } $student.accessToken) 400 'Validation.Failed' 'fullName'
Test-Problem 'Duplicate email' (Send-Request POST '/users/register' $good) 409 'Users.EmailTaken'
Test-Problem 'Wrong password' (Send-Request POST '/users/login' @{ email = $email; password = 'Wrong#2026' }) 401 'Users.InvalidCredentials'
Test-Problem 'No token' (Send-Request GET '/users/me') 401 'Auth.Unauthorized'
Test-Problem 'Student calls instructor endpoint' (Send-Request POST "/users/$([guid]::NewGuid())/promote" $null $student.accessToken) 403 'Auth.Forbidden'
Test-Problem 'Unknown route' (Send-Request GET '/does-not-exist') 404 'Route.NotFound'
Test-Problem 'Invalid refresh token' (Send-Request POST '/users/refresh' @{ refreshToken = 'garbage' }) 401 'Users.InvalidRefreshToken'

$results | Format-Table -AutoSize -Wrap
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
