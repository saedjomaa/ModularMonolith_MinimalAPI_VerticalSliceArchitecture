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
function Get-Json($r) { $r.Body | ConvertFrom-Json }
function Invoke-Sql([string]$Query) {
    $rows = @(@(sqlcmd -S "(localdb)\MSSQLLocalDB" -d CourseHub -E -h -1 -W -s '|' -Q "SET NOCOUNT ON; $Query") | Where-Object { $_ -and $_.Trim() })
    if ($rows.Count -eq 0) { $rows = @('') }
    return , $rows   # always an array, even for one row
}
function Test-True([string]$Name, [bool]$Condition, [string]$Actual) {
    $results.Add([pscustomobject]@{ Result = $(if ($Condition) { 'PASS' } else { 'FAIL' }); Check = $Name; Actual = $Actual })
}
function Wait-Until([scriptblock]$Condition, [int]$Seconds = 15) {
    for ($i = 0; $i -lt $Seconds * 2; $i++) { if (& $Condition) { return $true }; Start-Sleep -Milliseconds 500 }
    return $false
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$instructor = (Get-Json (Send-Request POST '/users/login' @{ email = 'instructor@coursehub.local'; password = 'Instructor#2026' })).accessToken
$studentEmail = "msg.$suffix@coursehub.local"
$null = Send-Request POST '/users/register' @{ email = $studentEmail; password = 'Student#2026'; fullName = 'Messaging Student'; phoneNumber = '0590000009' }
$student = (Get-Json (Send-Request POST '/users/login' @{ email = $studentEmail; password = 'Student#2026' })).accessToken

$courseId = (Get-Json (Send-Request POST '/courses' @{ title = "Messaging $suffix"; price = 10; capacity = 1 } $instructor)).id
$null = Send-Request POST "/courses/$courseId/publish" $null $instructor

# 1) Enrollment writes EnrollmentCreated to its outbox in the same transaction
$enroll = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseId } $student)
$row = Invoke-Sql "SELECT COUNT(*) FROM enrollment.OutboxMessages WHERE Type LIKE '%EnrollmentCreated,%' AND Content LIKE '%$($enroll.enrollmentId)%';"
Test-True 'EnrollmentCreated stored in enrollment.OutboxMessages' ($row[0].Trim() -eq '1') "rows=$($row[0])"
$processed = Wait-Until { (Invoke-Sql "SELECT COUNT(*) FROM enrollment.OutboxMessages WHERE Content LIKE '%$($enroll.enrollmentId)%' AND ProcessedAt IS NOT NULL;")[0].Trim() -eq '1' }
Test-True 'Enrollment outbox message processed by OutboxProcessor (no subscriber yet)' $processed "processed=$processed"

# 2) Capacity change: Courses outbox -> Enrollment inbox -> handler
$null = Send-Request PUT "/courses/$courseId" @{ title = "Messaging $suffix"; price = 10; capacity = 3 } $instructor
$outbox = Invoke-Sql "SELECT CAST(Id AS nvarchar(36)) FROM courses.OutboxMessages WHERE Type LIKE '%CourseCapacityChanged,%' AND Content LIKE '%$courseId%';"
Test-True 'CourseCapacityChanged stored in courses.OutboxMessages (same transaction as the update)' ($outbox.Count -eq 1) "rows=$($outbox.Count)"
$messageId = $outbox[0].Trim()
$delivered = Wait-Until { (Invoke-Sql "SELECT COUNT(*) FROM enrollment.InboxMessages WHERE Id = '$messageId' AND ProcessedAt IS NOT NULL;")[0].Trim() -eq '1' }
Test-True 'Delivered to enrollment.InboxMessages (same Id) and handled' $delivered "inbox processed=$delivered"
$courseOutboxDone = (Invoke-Sql "SELECT COUNT(*) FROM courses.OutboxMessages WHERE Id = '$messageId' AND ProcessedAt IS NOT NULL;")[0].Trim()
Test-True 'Courses outbox message marked processed' ($courseOutboxDone -eq '1') "processed=$courseOutboxDone"
$view = Get-Json (Send-Request GET "/enrollments/courses/$courseId/students" $null $instructor)
Test-True 'Handler applied the new capacity to enrollment seats' ($view.capacity -eq 3) "capacity=$($view.capacity)"

# 3) Duplicate delivery is ignored (simulate the outbox re-sending the same message)
$null = Invoke-Sql "UPDATE courses.OutboxMessages SET ProcessedAt = NULL WHERE Id = '$messageId';"
$redelivered = Wait-Until { (Invoke-Sql "SELECT COUNT(*) FROM courses.OutboxMessages WHERE Id = '$messageId' AND ProcessedAt IS NOT NULL;")[0].Trim() -eq '1' }
$copies = (Invoke-Sql "SELECT COUNT(*) FROM enrollment.InboxMessages WHERE Id = '$messageId';")[0].Trim()
Test-True 'Re-sent outbox message: delivered again but still ONE inbox row (idempotent)' ($redelivered -and $copies -eq '1') "redelivered=$redelivered inboxRows=$copies"

# 4) A failing message is retried, its error stored, and it stops after MaxAttempts (5)
$badId = [guid]::NewGuid()
$type = 'CourseHub.Courses.Contracts.Events.CourseCapacityChanged, CourseHub.Courses.Contracts'
$null = Invoke-Sql "INSERT INTO enrollment.InboxMessages (Id, Type, Content, OccurredAt, ReceivedAt, Attempts) VALUES ('$badId', '$type', '{not json', SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET(), 0);"
$gaveUp = Wait-Until { (Invoke-Sql "SELECT Attempts FROM enrollment.InboxMessages WHERE Id = '$badId';")[0].Trim() -eq '5' } 20
$bad = Invoke-Sql "SELECT CONCAT(Attempts, '|', CASE WHEN ProcessedAt IS NULL THEN 'pending' ELSE 'processed' END, '|', LEFT(Error, 60)) FROM enrollment.InboxMessages WHERE Id = '$badId';"
Test-True 'Broken message retried 5 times, left unprocessed, error stored' ($gaveUp -and $bad[0] -like '5|pending|*' -and $bad[0].Length -gt 12) "$($bad[0])"
Start-Sleep -Seconds 3
$after = (Invoke-Sql "SELECT Attempts FROM enrollment.InboxMessages WHERE Id = '$badId';")[0].Trim()
Test-True 'No more attempts after MaxAttempts' ($after -eq '5') "attempts=$after"
$null = Invoke-Sql "DELETE FROM enrollment.InboxMessages WHERE Id = '$badId';"   # clean up the simulated poison message

$results | Format-Table -AutoSize -Wrap | Out-String -Width 220
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
