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

function Get-Code($r) { try { ($r.Body | ConvertFrom-Json).code } catch { '' } }

function Test-Step([string]$Name, $Response, [int]$Status, [string]$Code = $null) {
    $actualCode = Get-Code $Response
    $ok = $Response.Status -eq $Status -and (-not $Code -or $actualCode -eq $Code)
    $results.Add([pscustomobject]@{ Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Step = $Name; Expected = "$Status $Code".Trim(); Actual = "$($Response.Status) $actualCode".Trim() })
}

function Test-True([string]$Name, [bool]$Condition, [string]$Actual) {
    $results.Add([pscustomobject]@{ Result = $(if ($Condition) { 'PASS' } else { 'FAIL' }); Step = $Name; Expected = 'True'; Actual = $Actual })
}

function New-Token([string]$Email, [string]$Password) {
    ((Send-Request POST '/users/login' @{ email = $Email; password = $Password }).Body | ConvertFrom-Json).accessToken
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$instructor = New-Token 'instructor@coursehub.local' 'Instructor#2026'

# a student, and a second instructor (registered then promoted)
$studentEmail = "student.$suffix@coursehub.local"; $otherEmail = "teacher.$suffix@coursehub.local"
$null = Send-Request POST '/users/register' @{ email = $studentEmail; password = 'Student#2026'; fullName = 'Phase2 Student'; phoneNumber = '0591111111' }
$otherId = ((Send-Request POST '/users/register' @{ email = $otherEmail; password = 'Teacher#2026'; fullName = 'Other Instructor'; phoneNumber = '0592222222' }).Body | ConvertFrom-Json).id
$null = Send-Request POST "/users/$otherId/promote" $null $instructor
$student = New-Token $studentEmail 'Student#2026'
$other = New-Token $otherEmail 'Teacher#2026'

# create
$title = "Clean Architecture $suffix"
$r = Send-Request POST '/courses' @{ title = $title; description = 'Draft without price'; capacity = 2 } $instructor
Test-Step 'Create draft course without price (CRS-01/02)' $r 201
$courseId = ($r.Body | ConvertFrom-Json).id
Test-Step 'Create with capacity 0 -> validation (CRS-04)' (Send-Request POST '/courses' @{ title = 'Bad'; capacity = 0 } $instructor) 400 'Validation.Failed'
Test-Step 'Student cannot create course' (Send-Request POST '/courses' @{ title = 'Nope'; capacity = 5 } $student) 403 'Auth.Forbidden'
Test-Step 'Anonymous cannot create course' (Send-Request POST '/courses' @{ title = 'Nope'; capacity = 5 }) 401 'Auth.Unauthorized'

# publish rules
Test-Step 'Publish without price -> 409 (CRS-03)' (Send-Request POST "/courses/$courseId/publish" $null $instructor) 409 'Courses.PriceRequired'
Test-Step 'Other instructor cannot update (CRS-05)' (Send-Request PUT "/courses/$courseId" @{ title = 'Hijack'; price = 10; capacity = 2 } $other) 403 'Courses.NotOwner'
Test-Step 'Other instructor cannot publish (CRS-05)' (Send-Request POST "/courses/$courseId/publish" $null $other) 403 'Courses.NotOwner'
Test-Step 'Owner sets price' (Send-Request PUT "/courses/$courseId" @{ title = $title; description = 'Now with price'; price = 49.99; capacity = 2 } $instructor) 204
Test-Step 'Publish with price -> 204 (CRS-03)' (Send-Request POST "/courses/$courseId/publish" $null $instructor) 204
Test-Step 'Publish again -> 409' (Send-Request POST "/courses/$courseId/publish" $null $instructor) 409 'Courses.AlreadyPublished'
Test-Step 'Remove price from published course -> 409 (CRS-03)' (Send-Request PUT "/courses/$courseId" @{ title = $title; capacity = 2 } $instructor) 409 'Courses.PriceRequired'
Test-Step 'Update unknown course -> 404' (Send-Request PUT "/courses/$([guid]::NewGuid())" @{ title = 'X'; price = 1; capacity = 1 } $instructor) 404 'Courses.NotFound'

# visibility
$draftId = ((Send-Request POST '/courses' @{ title = "Draft only $suffix"; price = 10; capacity = 5 } $instructor).Body | ConvertFrom-Json).id
$catalog = (Send-Request GET '/courses?pageSize=100').Body | ConvertFrom-Json
$published = $catalog.items | Where-Object id -eq $courseId
Test-True 'Catalog (anonymous) lists the published course (CRS-06)' ($null -ne $published) "found=$($null -ne $published)"
Test-True 'Catalog hides drafts (CRS-06)' ($null -eq ($catalog.items | Where-Object id -eq $draftId)) "draftListed=$($null -ne ($catalog.items | Where-Object id -eq $draftId))"
Test-True 'Catalog shows instructor name (via IUsersApi)' ($published.instructorName -eq 'Default Instructor') "instructorName=$($published.instructorName)"
Test-True 'Price stored with 2 decimals' ($published.price -eq 49.99) "price=$($published.price)"
Test-Step 'Get published course anonymously' (Send-Request GET "/courses/$courseId") 200
Test-Step 'Get draft anonymously -> 404 (CRS-06)' (Send-Request GET "/courses/$draftId") 404 'Courses.NotFound'
Test-Step 'Get draft as student -> 404 (CRS-06)' (Send-Request GET "/courses/$draftId" $null $student) 404 'Courses.NotFound'
Test-Step 'Get draft as owner -> 200' (Send-Request GET "/courses/$draftId" $null $instructor) 200
$mine = (Send-Request GET '/courses/mine' $null $instructor).Body | ConvertFrom-Json
Test-True 'My courses include draft and published' ((@($mine | Where-Object { $_.id -in @($courseId, $draftId) })).Count -eq 2) "statuses=$((@($mine | Where-Object { $_.id -in @($courseId, $draftId) }) | ForEach-Object status) -join ',')"
Test-Step 'Student cannot list "mine"' (Send-Request GET '/courses/mine' $null $student) 403 'Auth.Forbidden'

# OpenAPI
$doc = (Send-Request GET '/openapi/v1.json').Body | ConvertFrom-Json
$codes = ($doc.paths.'/courses/{courseId}/publish'.post.responses.PSObject.Properties.Name) -join ','
Test-True 'OpenAPI: publish documents 204,401,403,404,409,500' ($codes -eq '204,401,403,404,409,500') $codes

$results | Format-Table -AutoSize -Wrap | Out-String
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
