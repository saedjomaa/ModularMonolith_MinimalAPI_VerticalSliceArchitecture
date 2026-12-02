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
function Get-Code($r) { try { (Get-Json $r).code } catch { '' } }
function Invoke-Sql([string]$Query) { ((sqlcmd -S "(localdb)\MSSQLLocalDB" -d CourseHub -E -b -h -1 -W -Q "SET NOCOUNT ON; $Query") -join ', ').Trim() }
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
    [pscustomobject]@{ Id = $id; Email = $email; Token = (New-Token $email 'Student#2026') }
}
function New-PublishedCourse([string]$Title, [int]$Capacity, [decimal]$Price) {
    $id = (Get-Json (Send-Request POST '/courses' @{ title = $Title; price = $Price; capacity = $Capacity } $instructor)).id
    $null = Send-Request POST "/courses/$id/publish" $null $instructor
    $id
}
function Wait-For([scriptblock]$Probe, [int]$Seconds = 15) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do { $value = & $Probe; if ($value) { return $value }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    $null
}
function Get-Invoice($Student, [string]$CourseId) {
    $list = Get-Json (Send-Request GET '/billing/invoices/mine' $null $Student.Token)
    $list | Where-Object courseId -eq $CourseId | Select-Object -First 1
}
function Get-Messages($Student) {
    $list = Get-Json (Send-Request GET '/notifications/mine' $null $Student.Token)
    $items = [System.Collections.Generic.List[object]]::new()
    foreach ($x in $list) { $items.Add($x) }
    , $items.ToArray()
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$instructor = New-Token 'instructor@coursehub.local' 'Instructor#2026'
$s1 = New-Student 'n1'; $s2 = New-Student 'n2'; $s3 = New-Student 'n3'; $s4 = New-Student 'n4'; $s5 = New-Student 'n5'
$title = "Notify course $suffix"
$course = New-PublishedCourse $title 5 40

# --- NTF-01/02/03: confirmed enrollment -> one message, logged
$e1 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $course } $s1.Token)
$inv1 = Wait-For { Get-Invoice $s1 $course }
Test-True 'No message while the enrollment is Pending' ((Get-Messages $s1).Count -eq 0) "messages=$((Get-Messages $s1).Count)"
$null = Send-Request POST "/billing/invoices/$($inv1.id)/pay" @{} $s1.Token
$m = Wait-For { $list = Get-Messages $s1; if ($list.Count -gt 0) { $list[0] } }
Test-True 'Pay -> Confirmed -> the student gets a message (NTF-01)' ([bool]$m) "message=$([bool]$m)"
Test-True 'Message: kind, course title, student email, linked to the enrollment (NTF-02)' ($m.kind -eq 'EnrollmentConfirmed' -and $m.subject -like "*$title*" -and $m.sentTo -eq $s1.Email -and $m.enrollmentId -eq $e1.enrollmentId -and $m.body -like '*Student n1*') "kind=$($m.kind) subject='$($m.subject)' to=$($m.sentTo)"
$row = Invoke-Sql "SELECT COUNT(*) FROM notifications.MessageLog WHERE EnrollmentId = '$($e1.enrollmentId)';"
Test-True 'notifications.MessageLog has exactly one row for the enrollment (NTF-02)' ($row -eq '1') "rows=$row"

# --- NTF-04: every cancellation sends one message, with its reason
# declined payment → cancelled (BIL-08)
$null = Get-Json (Send-Request POST '/enrollments' @{ courseId = $course } $s2.Token)
$inv2 = Wait-For { Get-Invoice $s2 $course }
$null = Send-Request POST "/billing/invoices/$($inv2.id)/pay" @{ simulateFailure = $true } $s2.Token
$m2 = Wait-For { $list = Get-Messages $s2; if ($list.Count -gt 0) { $list[0] } }
Test-True 'Declined payment -> one cancellation message saying the payment was declined (NTF-04)' ($m2.kind -eq 'EnrollmentCancelled' -and $m2.body -like '*payment was declined*' -and (Get-Messages $s2).Count -eq 1) "kind=$($m2.kind) messages=$((Get-Messages $s2).Count)"

# the student cancels (ENR-01)
$e4 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $course } $s4.Token)
$null = Wait-For { Get-Invoice $s4 $course }
$null = Send-Request POST "/enrollments/$($e4.enrollmentId)/cancel" $null $s4.Token
$m4 = Wait-For { $list = Get-Messages $s4; if ($list.Count -gt 0) { $list[0] } }
Test-True 'Student cancels -> one message: cancelled successfully (NTF-04)' ($m4.kind -eq 'EnrollmentCancelled' -and $m4.body -like '*cancelled successfully*' -and $m4.enrollmentId -eq $e4.enrollmentId) "kind=$($m4.kind) body='$($m4.body -replace "`n", ' ')'"

# pay, then refund (BIL-09): confirmation first, then ONE refund message
$e5 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $course } $s5.Token)
$inv5 = Wait-For { Get-Invoice $s5 $course }
$null = Send-Request POST "/billing/invoices/$($inv5.id)/pay" @{} $s5.Token
$null = Wait-For { $list = Get-Messages $s5; if ($list.Count -gt 0) { $list[0] } }
$null = Send-Request POST "/billing/invoices/$($inv5.id)/refund" $null $s5.Token
$refund = Wait-For { $list = Get-Messages $s5; ($list | Where-Object kind -eq 'EnrollmentCancelled') }
Start-Sleep 3
$all5 = Get-Messages $s5
Test-True 'Refund -> one refund message, plus the earlier confirmation = 2 (NTF-04)' ($refund.subject -like '*refund*is complete*' -and $all5.Count -eq 2) "messages=$($all5.Count) subject='$($refund.subject)'"
$rows5 = Invoke-Sql "SELECT COUNT(*) FROM notifications.MessageLog WHERE EnrollmentId = '$($e5.enrollmentId)';"
Test-True 'notifications.MessageLog: 2 rows for the refunded enrollment (confirmed + cancelled)' ($rows5 -eq '2') "rows=$rows5"

# --- privacy and auth
Test-True "Another student doesn't see s1's message" ((Get-Messages $s3).Count -eq 0) "messages=$((Get-Messages $s3).Count)"
Test-Step 'No token -> 401' (Send-Request GET '/notifications/mine') 401 'Auth.Unauthorized'
$r = Send-Request GET '/notifications/mine' $null $instructor
Test-True 'Instructor can call it (empty list)' ($r.Status -eq 200) "$($r.Status)"

# --- idempotency: run the same inbox message again -> still one message
$inboxId = Invoke-Sql "SELECT TOP 1 Id FROM notifications.InboxMessages WHERE Content LIKE '%$($e1.enrollmentId)%' AND Type LIKE '%EnrollmentConfirmed%';"
$null = Invoke-Sql "UPDATE notifications.InboxMessages SET ProcessedAt = NULL WHERE Id = '$inboxId';"
$reprocessed = Wait-For { $p = Invoke-Sql "SELECT COUNT(*) FROM notifications.InboxMessages WHERE Id = '$inboxId' AND ProcessedAt IS NOT NULL;"; if ($p -eq '1') { $p } }
$row = Invoke-Sql "SELECT COUNT(*) FROM notifications.MessageLog WHERE EnrollmentId = '$($e1.enrollmentId)';"
Test-True 'Same event handled again -> still one logged message (idempotent)' ($reprocessed -and $row -eq '1') "reprocessed=$([bool]$reprocessed) rows=$row"

# --- messaging tables
$outbox = Invoke-Sql "SELECT COUNT(*) FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE s.name = 'notifications' AND t.name = 'OutboxMessages';"
Test-True 'Notifications has an inbox but no outbox table' ($outbox -eq '0') "outboxTables=$outbox"
$pending = Invoke-Sql "SELECT COUNT(*) FROM notifications.InboxMessages WHERE ProcessedAt IS NULL;"
Test-True 'notifications.InboxMessages: everything processed' ($pending -eq '0') "unprocessed=$pending"

$results | Format-Table -AutoSize -Wrap | Out-String -Width 220
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
