param([string]$Base = 'http://localhost:5277')

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
$results = [System.Collections.Generic.List[object]]::new()

function Send-Request([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null) {
    $msg = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), "$Base$Path")
    if ($Token) { $msg.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token) }
    if ($null -ne $Body) {
        $msg.Content = [System.Net.Http.StringContent]::new(($Body | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json')
    }
    $resp = $client.SendAsync($msg).GetAwaiter().GetResult()
    $text = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    [pscustomobject]@{ Status = [int]$resp.StatusCode; Body = $text }
}

function Test-Step([string]$Name, [int]$Expected, $Response) {
    $ok = $Response.Status -eq $Expected
    $detail = if ($ok) { '' } else { $Response.Body }
    $results.Add([pscustomobject]@{ Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Step = $Name; Expected = $Expected; Actual = $Response.Status; Detail = $detail })
}

# wait for the API
for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$email = "student.$([guid]::NewGuid().ToString('N').Substring(0, 8))@coursehub.local"
$password = 'Student#2026'
$register = @{ email = $email; password = $password; fullName = 'Test Student'; phoneNumber = '0591234567' }

$r = Send-Request POST '/users/register' $register;                         Test-Step 'Register new student (USR-01)' 201 $r
$studentId = ($r.Body | ConvertFrom-Json).id
Test-Step 'Register duplicate email (USR-02)' 409 (Send-Request POST '/users/register' $register)
Test-Step 'Register invalid input (validation)' 400 (Send-Request POST '/users/register' @{ email = 'not-an-email'; password = '1'; fullName = ''; phoneNumber = '' })

$r = Send-Request POST '/users/login' @{ email = $email; password = $password }; Test-Step 'Login student' 200 $r
$student = $r.Body | ConvertFrom-Json
Test-Step 'Login wrong password' 401 (Send-Request POST '/users/login' @{ email = $email; password = 'Wrong#2026' })

$r = Send-Request GET '/users/me' $null $student.accessToken;               Test-Step 'Get my profile (USR-05)' 200 $r
$roles = (($r.Body | ConvertFrom-Json).roles) -join ','
$results.Add([pscustomobject]@{ Result = $(if ($roles -eq 'Student') { 'PASS' } else { 'FAIL' }); Step = 'New user has Student role (USR-03)'; Expected = 'Student'; Actual = $roles; Detail = '' })
Test-Step 'Get my profile without token' 401 (Send-Request GET '/users/me')

Test-Step 'Update my profile (USR-05)' 204 (Send-Request PUT '/users/me' @{ fullName = 'Updated Student'; phoneNumber = '0597654321' } $student.accessToken)
$name = ((Send-Request GET '/users/me' $null $student.accessToken).Body | ConvertFrom-Json).fullName
$results.Add([pscustomobject]@{ Result = $(if ($name -eq 'Updated Student') { 'PASS' } else { 'FAIL' }); Step = 'Profile update persisted'; Expected = 'Updated Student'; Actual = $name; Detail = '' })

Test-Step 'Student calls instructor endpoint' 403 (Send-Request POST "/users/$studentId/promote" $null $student.accessToken)

$r = Send-Request POST '/users/login' @{ email = 'instructor@coursehub.local'; password = 'Instructor#2026' }; Test-Step 'Login seeded instructor (USR-04)' 200 $r
$instructor = $r.Body | ConvertFrom-Json

Test-Step 'Instructor promotes student (USR-06)' 204 (Send-Request POST "/users/$studentId/promote" $null $instructor.accessToken)
Test-Step 'Promote again -> already instructor' 409 (Send-Request POST "/users/$studentId/promote" $null $instructor.accessToken)
Test-Step 'Promote unknown user' 404 (Send-Request POST "/users/$([guid]::NewGuid())/promote" $null $instructor.accessToken)

$r = Send-Request POST '/users/refresh' @{ refreshToken = $student.refreshToken }; Test-Step 'Refresh token' 200 $r
$refreshed = $r.Body | ConvertFrom-Json
Test-Step 'Refreshed token has Instructor role' 404 (Send-Request POST "/users/$([guid]::NewGuid())/promote" $null $refreshed.accessToken)
Test-Step 'Refresh with invalid token' 401 (Send-Request POST '/users/refresh' @{ refreshToken = 'garbage' })

$doc = (Send-Request GET '/openapi/v1.json').Body
$hasBearer = $doc -match '"Bearer"' -and $doc -match 'RegisterRequest'
$results.Add([pscustomobject]@{ Result = $(if ($hasBearer) { 'PASS' } else { 'FAIL' }); Step = 'OpenAPI has Bearer scheme + slice schema names'; Expected = 'True'; Actual = $hasBearer; Detail = '' })

$results | Format-Table -AutoSize -Wrap
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
