param([string]$Base = 'http://localhost:5277')

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
$results = [System.Collections.Generic.List[object]]::new()

function New-Message([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null) {
    $msg = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($Method), "$Base$Path")
    if ($Token) { $msg.Headers.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token) }
    if ($null -ne $Body) { $msg.Content = [System.Net.Http.StringContent]::new(($Body | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json') }
    $msg
}

function Send-Request([string]$Method, [string]$Path, $Body = $null, [string]$Token = $null) {
    $resp = $client.SendAsync((New-Message $Method $Path $Body $Token)).GetAwaiter().GetResult()
    [pscustomobject]@{ Status = [int]$resp.StatusCode; Body = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
}

function Get-Code($r) { try { ($r.Body | ConvertFrom-Json).code } catch { '' } }
function Get-Json($r) { $r.Body | ConvertFrom-Json }

function Test-Step([string]$Name, $Response, [int]$Status, [string]$Code = $null) {
    $actual = Get-Code $Response
    $ok = $Response.Status -eq $Status -and (-not $Code -or $actual -eq $Code)
    $results.Add([pscustomobject]@{ Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Step = $Name; Expected = "$Status $Code".Trim(); Actual = "$($Response.Status) $actual".Trim() })
}

function Test-True([string]$Name, [bool]$Condition, [string]$Actual) {
    $results.Add([pscustomobject]@{ Result = $(if ($Condition) { 'PASS' } else { 'FAIL' }); Step = $Name; Expected = 'True'; Actual = $Actual })
}

function New-Token([string]$Email, [string]$Password) { (Get-Json (Send-Request POST '/users/login' @{ email = $Email; password = $Password })).accessToken }

function New-Student([string]$Name) {
    $email = "$Name.$suffix@coursehub.local"
    $id = (Get-Json (Send-Request POST '/users/register' @{ email = $email; password = 'Student#2026'; fullName = "Student $Name"; phoneNumber = '0590000001' })).id
    [pscustomobject]@{ Id = $id; Token = (New-Token $email 'Student#2026'); Name = "Student $Name" }
}

function New-PublishedCourse([string]$Title, [int]$Capacity) {
    $id = (Get-Json (Send-Request POST '/courses' @{ title = "$Title $suffix"; price = 100; capacity = $Capacity } $instructor)).id
    $null = Send-Request POST "/courses/$id/publish" $null $instructor
    $id
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$instructor = New-Token 'instructor@coursehub.local' 'Instructor#2026'
$otherEmail = "teacher.$suffix@coursehub.local"
$otherId = (Get-Json (Send-Request POST '/users/register' @{ email = $otherEmail; password = 'Teacher#2026'; fullName = 'Other Instructor'; phoneNumber = '0592222222' })).id
$null = Send-Request POST "/users/$otherId/promote" $null $instructor
$other = New-Token $otherEmail 'Teacher#2026'

$s1 = New-Student 's1'; $s2 = New-Student 's2'; $s3 = New-Student 's3'; $s4 = New-Student 's4'; $s5 = New-Student 's5'
$courseId = New-PublishedCourse 'Seats course' 2
$draftId = (Get-Json (Send-Request POST '/courses' @{ title = "Draft $suffix"; price = 10; capacity = 5 } $instructor)).id

# --- enroll, capacity, waitlist (ENR-02/03/05/06)
$r = Send-Request POST '/enrollments' @{ courseId = $courseId } $s1.Token
Test-Step 's1 enrolls -> Enrolled/Pending (ENR-01/02)' $r 200
$e1 = Get-Json $r
Test-True 's1 outcome is Enrolled + Pending' ($e1.outcome -eq 'Enrolled' -and $e1.status -eq 'Pending') "$($e1.outcome) $($e1.status)"
Test-Step 's1 enrolls again -> 409 (ENR-05)' (Send-Request POST '/enrollments' @{ courseId = $courseId } $s1.Token) 409 'Enrollment.AlreadyEnrolled'
$null = Send-Request POST '/enrollments' @{ courseId = $courseId } $s2.Token
$r = Send-Request POST '/enrollments' @{ courseId = $courseId } $s3.Token
$w3 = Get-Json $r
Test-True 's3 is waitlisted at position 1 when full (ENR-03)' ($w3.outcome -eq 'Waitlisted' -and $w3.waitlistPosition -eq 1) "$($w3.outcome) pos=$($w3.waitlistPosition)"
Test-Step 's3 joins waitlist again -> 409 (ENR-05)' (Send-Request POST '/enrollments' @{ courseId = $courseId } $s3.Token) 409 'Enrollment.AlreadyWaitlisted'
Test-Step 'Enroll in draft course -> 409 (ENR-06)' (Send-Request POST '/enrollments' @{ courseId = $draftId } $s1.Token) 409 'Enrollment.CourseNotPublished'
Test-Step 'Enroll in unknown course -> 404' (Send-Request POST '/enrollments' @{ courseId = [guid]::NewGuid() } $s1.Token) 404 'Enrollment.CourseNotFound'
Test-Step 'Instructor cannot enroll (students only)' (Send-Request POST '/enrollments' @{ courseId = $courseId } $instructor) 403 'Auth.Forbidden'

# --- instructor view (ENR-07)
$r = Send-Request GET "/enrollments/courses/$courseId/students" $null $instructor
Test-Step 'Owner lists course students (ENR-07)' $r 200
$view = Get-Json $r
Test-True 'View: 2 students (s1,s2) with names + 1 waitlisted (s3)' (
    @($view.students).Count -eq 2 -and @($view.waitlist).Count -eq 1 -and $view.waitlist[0].fullName -eq $s3.Name -and $view.seatsTaken -eq 2) "students=$(@($view.students).Count) waitlist=$(@($view.waitlist).Count) seatsTaken=$($view.seatsTaken) first=$($view.waitlist[0].fullName)"
Test-Step 'Other instructor -> 403 (ENR-07)' (Send-Request GET "/enrollments/courses/$courseId/students" $null $other) 403 'Enrollment.NotCourseOwner'
Test-Step 'Student cannot list course students' (Send-Request GET "/enrollments/courses/$courseId/students" $null $s1.Token) 403 'Auth.Forbidden'

# --- cancel + promotion (ENR-01/04)
Test-Step 's2 cannot cancel s1''s enrollment -> 404' (Send-Request POST "/enrollments/$($e1.enrollmentId)/cancel" $null $s2.Token) 404 'Enrollment.NotFound'
Test-Step 's1 cancels (ENR-01)' (Send-Request POST "/enrollments/$($e1.enrollmentId)/cancel" $null $s1.Token) 204
Test-Step 's1 cancels again -> 409 (ENR-01)' (Send-Request POST "/enrollments/$($e1.enrollmentId)/cancel" $null $s1.Token) 409 'Enrollment.AlreadyCancelled'
$mine3 = Get-Json (Send-Request GET '/enrollments/mine' $null $s3.Token)
$promoted = $mine3.enrollments | Where-Object courseId -eq $courseId
Test-True 's3 promoted from waitlist to Pending (ENR-04)' ($promoted.status -eq 'Pending' -and @($mine3.waitlist).Count -eq 0) "status=$($promoted.status) waitlist=$(@($mine3.waitlist).Count)"
$mine1 = Get-Json (Send-Request GET '/enrollments/mine' $null $s1.Token)
Test-True 's1 sees own enrollment as Cancelled with course title' (($mine1.enrollments | Where-Object courseId -eq $courseId).status -eq 'Cancelled' -and ($mine1.enrollments[0].courseTitle -like 'Seats course*')) "status=$(($mine1.enrollments | Where-Object courseId -eq $courseId).status) title=$($mine1.enrollments[0].courseTitle)"
Test-Step 's1 can enroll again after cancelling -> waitlisted (full)' (Send-Request POST '/enrollments' @{ courseId = $courseId } $s1.Token) 200

# --- capacity change event Courses -> Enrollment (CRS-08 + ENR-04)
$null = Send-Request POST '/enrollments' @{ courseId = $courseId } $s4.Token   # waitlist: s1 (pos 1), s4 (pos 2)
$mine4 = Get-Json (Send-Request GET '/enrollments/mine' $null $s4.Token)
Test-True 's4 waitlisted at position 2' ($mine4.waitlist[0].position -eq 2) "pos=$($mine4.waitlist[0].position)"
Test-Step 'Instructor raises capacity 2 -> 4' (Send-Request PUT "/courses/$courseId" @{ title = "Seats course $suffix"; price = 100; capacity = 4 } $instructor) 204
# Delivered through Courses outbox -> Enrollment inbox in the background: poll up to 15 s.
for ($i = 0; $i -lt 30; $i++) {
    $view = Get-Json (Send-Request GET "/enrollments/courses/$courseId/students" $null $instructor)
    if (@($view.students).Count -eq 4) { break }
    Start-Sleep -Milliseconds 500
}
Test-True 'Both waitlisted students promoted via CourseCapacityChanged' (@($view.students).Count -eq 4 -and @($view.waitlist).Count -eq 0 -and $view.capacity -eq 4) "students=$(@($view.students).Count) waitlist=$(@($view.waitlist).Count) capacity=$($view.capacity)"

# --- leave waitlist
$null = Send-Request POST '/enrollments' @{ courseId = $courseId } $s5.Token  # full again -> waitlisted
Test-Step 's5 leaves waitlist' (Send-Request DELETE "/enrollments/waitlist/$courseId" $null $s5.Token) 204
Test-Step 's5 leaves again -> 404' (Send-Request DELETE "/enrollments/waitlist/$courseId" $null $s5.Token) 404 'Enrollment.NotOnWaitlist'

# --- concurrency (ENR-02): 12 students enroll at the same time into capacity 3
$raceId = New-PublishedCourse 'Race course' 3
$racers = 1..12 | ForEach-Object { New-Student "r$_" }
$tasks = $racers | ForEach-Object { $client.SendAsync((New-Message POST '/enrollments' @{ courseId = $raceId } $_.Token)) }
[System.Threading.Tasks.Task]::WaitAll([System.Threading.Tasks.Task[]]$tasks)
$bodies = $tasks | ForEach-Object { [pscustomobject]@{ Status = [int]$_.Result.StatusCode; Body = $_.Result.Content.ReadAsStringAsync().GetAwaiter().GetResult() } }
$enrolled = @($bodies | Where-Object { $_.Status -eq 200 -and (Get-Json $_).outcome -eq 'Enrolled' }).Count
$waitlisted = @($bodies | Where-Object { $_.Status -eq 200 -and (Get-Json $_).outcome -eq 'Waitlisted' }).Count
$errors = @($bodies | Where-Object { $_.Status -ne 200 } | ForEach-Object { "$($_.Status) $(Get-Code $_)" })
Test-True '12 parallel requests: exactly 3 Enrolled, 9 Waitlisted, no errors (ENR-02)' ($enrolled -eq 3 -and $waitlisted -eq 9 -and $errors.Count -eq 0) "enrolled=$enrolled waitlisted=$waitlisted errors=$($errors -join ',')"
$race = Get-Json (Send-Request GET "/enrollments/courses/$raceId/students" $null $instructor)
$positions = (@($race.waitlist) | ForEach-Object position) -join ','
Test-True 'DB view after race: seatsTaken=3, 3 students, waitlist positions 1..9' ($race.seatsTaken -eq 3 -and @($race.students).Count -eq 3 -and $positions -eq '1,2,3,4,5,6,7,8,9') "seatsTaken=$($race.seatsTaken) students=$(@($race.students).Count) positions=$positions"
$db = sqlcmd -S "(localdb)\MSSQLLocalDB" -d CourseHub -E -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM enrollment.Enrollments WHERE CourseId = '$raceId' AND Status <> 'Cancelled';"
Test-True 'SQL count of active enrollments for race course = 3' ((($db | Select-Object -First 1).Trim()) -eq '3') "sql=$(($db | Select-Object -First 1).Trim())"

$results | Format-Table -AutoSize -Wrap | Out-String -Width 220
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
