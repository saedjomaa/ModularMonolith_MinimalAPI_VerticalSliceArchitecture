param([string]$Base = 'http://localhost:5277')
# Needs the API started with a 15-second payment window (Run-ApiChecks.ps1 does this):
#   $env:Billing__PaymentTimeout='00:00:15'; $env:Billing__ExpiryCheckInterval='00:00:02'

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
    [pscustomobject]@{ Id = $id; Token = (New-Token $email 'Student#2026') }
}
function New-PublishedCourse([string]$Title, [int]$Capacity, [decimal]$Price) {
    $id = (Get-Json (Send-Request POST '/courses' @{ title = "$Title $suffix"; price = $Price; capacity = $Capacity } $instructor)).id
    $null = Send-Request POST "/courses/$id/publish" $null $instructor
    $id
}
# Events are eventually consistent: poll until the condition returns something (or time out).
function Wait-For([scriptblock]$Probe, [int]$Seconds = 15) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do { $value = & $Probe; if ($value) { return $value }; Start-Sleep -Milliseconds 300 } while ((Get-Date) -lt $deadline)
    $null
}
function Get-Invoice($Student, [string]$CourseId) {
    $list = Get-Json (Send-Request GET '/billing/invoices/mine' $null $Student.Token)
    $list | Where-Object courseId -eq $CourseId | Select-Object -First 1
}
function Get-EnrollmentStatus($Student, [string]$EnrollmentId) {
    ((Get-Json (Send-Request GET '/enrollments/mine' $null $Student.Token)).enrollments | Where-Object enrollmentId -eq $EnrollmentId).status
}
function Get-ActiveEnrollment($Student, [string]$CourseId) {
    (Get-Json (Send-Request GET '/enrollments/mine' $null $Student.Token)).enrollments | Where-Object { $_.courseId -eq $CourseId -and $_.status -ne 'Cancelled' } | Select-Object -First 1
}
function Get-CancellationMessage($Student, [string]$EnrollmentId) {
    $list = Get-Json (Send-Request GET '/notifications/mine' $null $Student.Token)
    $list | Where-Object { $_.kind -eq 'EnrollmentCancelled' -and $_.enrollmentId -eq $EnrollmentId } | Select-Object -First 1
}

for ($i = 0; $i -lt 60; $i++) { try { if ((Send-Request GET '/health').Status -eq 200) { break } } catch { Start-Sleep 1 } }

$suffix = [guid]::NewGuid().ToString('N').Substring(0, 8)
$instructor = New-Token 'instructor@coursehub.local' 'Instructor#2026'
$s1 = New-Student 'p1'; $s2 = New-Student 'p2'; $s3 = New-Student 'p3'; $s4 = New-Student 'p4'
$s5 = New-Student 'p5'; $s6 = New-Student 'p6'; $s7 = New-Student 'p7'

# --- the temporary 4A endpoint is gone
$r = Send-Request POST '/billing/invoices' @{ enrollmentId = [guid]::NewGuid(); courseId = [guid]::NewGuid(); studentId = $s1.Id; amount = 10 } $instructor
Test-True 'Temporary POST /billing/invoices is removed' ($r.Status -in 404, 405) "$($r.Status)"

# --- A. enroll -> invoice -> pay -> Confirmed (BIL-01, BIL-06)
$courseA = New-PublishedCourse 'Pay course' 1 120.50
$e1 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseA } $s1.Token)
$inv1 = Wait-For { Get-Invoice $s1 $courseA }
Test-True 'EnrollmentCreated -> Billing creates the invoice at the course price (BIL-01)' ($inv1 -and $inv1.enrollmentId -eq $e1.enrollmentId -and $inv1.amount -eq 120.5 -and $inv1.status -eq 'Unpaid') "invoice=$([bool]$inv1) amount=$($inv1.amount) status=$($inv1.status)"
$r = Send-Request POST "/billing/invoices/$($inv1.id)/pay" @{} $s1.Token
Test-True 'Pay succeeds' ($r.Status -eq 200 -and (Get-Json $r).outcome -eq 'Succeeded') "$($r.Status) $((Get-Json $r).outcome)"
$st = Wait-For { $s = Get-EnrollmentStatus $s1 $e1.enrollmentId; if ($s -eq 'Confirmed') { $s } }
Test-True 'PaymentSucceeded -> Enrollment Confirmed (BIL-06)' ($st -eq 'Confirmed') "status=$(Get-EnrollmentStatus $s1 $e1.enrollmentId)"

# --- B. failed payment -> cancelled, seat to waitlist, new invoice for the promoted student (BIL-08, BIL-11)
$courseB = New-PublishedCourse 'Fail course' 1 80
$e2 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseB } $s2.Token)
$w3 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseB } $s3.Token)
$w4 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseB } $s4.Token)
Test-True 's3 and s4 are waitlisted (course full)' ($w3.outcome -eq 'Waitlisted' -and $w4.outcome -eq 'Waitlisted') "$($w3.outcome) $($w4.outcome)"
$inv2 = Wait-For { Get-Invoice $s2 $courseB }
$r = Send-Request POST "/billing/invoices/$($inv2.id)/pay" @{ simulateFailure = $true } $s2.Token
Test-True 'Declined payment -> invoice Failed' ((Get-Json $r).invoiceStatus -eq 'Failed') "$((Get-Json $r).invoiceStatus)"
$st = Wait-For { $s = Get-EnrollmentStatus $s2 $e2.enrollmentId; if ($s -eq 'Cancelled') { $s } }
Test-True 'PaymentFailed -> s2 enrollment Cancelled (BIL-08)' ($st -eq 'Cancelled') "status=$(Get-EnrollmentStatus $s2 $e2.enrollmentId)"
$p3 = Wait-For { Get-ActiveEnrollment $s3 $courseB }
Test-True 'Seat goes to the first waitlisted student: s3 Pending (BIL-08, ENR-04)' ($p3.status -eq 'Pending') "status=$($p3.status)"
$inv3 = Wait-For { Get-Invoice $s3 $courseB }
$window3 = if ($inv3) { ([datetimeoffset]$inv3.dueAt - [datetimeoffset]$inv3.createdAt).TotalSeconds } else { -1 }
Test-True 'Promoted s3 gets their own invoice with the same window (BIL-11)' ($inv3 -and $inv3.status -eq 'Unpaid' -and $inv3.amount -eq 80 -and $window3 -eq 15) "invoice=$([bool]$inv3) window=${window3}s"
$s2Inv = Get-Invoice $s2 $courseB
Test-True 'EnrollmentCancelled leaves the Failed invoice as it is' ($s2Inv.status -eq 'Failed') "status=$($s2Inv.status)"

# --- C. expired payment -> cancelled, seat to waitlist (BIL-04, BIL-08)
$exp = Wait-For { $i = Get-Invoice $s3 $courseB; if ($i.status -eq 'Expired') { $i } } 30
Test-True 's3 does not pay -> invoice Expired by the worker (BIL-04)' ([bool]$exp) "status=$((Get-Invoice $s3 $courseB).status)"
$st = Wait-For { $s = Get-EnrollmentStatus $s3 $p3.enrollmentId; if ($s -eq 'Cancelled') { $s } }
Test-True 'PaymentExpired -> s3 enrollment Cancelled (BIL-08)' ($st -eq 'Cancelled') "status=$(Get-EnrollmentStatus $s3 $p3.enrollmentId)"
$msg3 = Wait-For { Get-CancellationMessage $s3 $p3.enrollmentId }
Test-True 's3 is told the time to pay ran out (NTF-04)' ($msg3.body -like '*time to pay ran out*') "message=$([bool]$msg3)"
$p4 = Wait-For { Get-ActiveEnrollment $s4 $courseB }
Test-True 'Seat goes to the next waitlisted student: s4 Pending' ($p4.status -eq 'Pending') "status=$($p4.status)"
$inv4 = Wait-For { Get-Invoice $s4 $courseB }
Test-True 's4 gets an invoice' ($inv4.status -eq 'Unpaid') "status=$($inv4.status)"

# --- D. refund -> cancelled, the seat stays empty (BIL-09)
$w5 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseA } $s5.Token)
Test-True 's5 waitlisted on the full course A' ($w5.outcome -eq 'Waitlisted') "$($w5.outcome)"
Test-Step 's1 refunds (BIL-05)' (Send-Request POST "/billing/invoices/$($inv1.id)/refund" $null $s1.Token) 204
$st = Wait-For { $s = Get-EnrollmentStatus $s1 $e1.enrollmentId; if ($s -eq 'Cancelled') { $s } }
Test-True 'RefundCompleted -> s1 enrollment Cancelled (BIL-09)' ($st -eq 'Cancelled') "status=$(Get-EnrollmentStatus $s1 $e1.enrollmentId)"
$p5 = Wait-For { Get-ActiveEnrollment $s5 $courseA }
Test-True 'The refunded seat goes to the waitlist: s5 Pending (BIL-09, ENR-04)' ($p5.status -eq 'Pending') "status=$($p5.status)"
$inv5 = Wait-For { Get-Invoice $s5 $courseA }
Test-True 's5 gets their own invoice at the course price' ($inv5.status -eq 'Unpaid' -and $inv5.amount -eq 120.5) "status=$($inv5.status) amount=$($inv5.amount)"
$r6 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseA } $s6.Token)
Test-True 'Course full again: a new student is waitlisted' ($r6.outcome -eq 'Waitlisted') "$($r6.outcome)"
$students = Get-Json (Send-Request GET "/enrollments/courses/$courseA/students" $null $instructor)
Test-True 'Course A: capacity 1, 1 taken (s5)' ($students.capacity -eq 1 -and $students.seatsTaken -eq 1 -and $students.students[0].studentId -eq $s5.Id) "cap=$($students.capacity) taken=$($students.seatsTaken)"

# --- E. the student cancels while unpaid -> invoice cancelled (BIL-10)
$courseE = New-PublishedCourse 'Cancel course' 3 50
$e7 = Get-Json (Send-Request POST '/enrollments' @{ courseId = $courseE } $s7.Token)
$inv7 = Wait-For { Get-Invoice $s7 $courseE }
Test-Step 's7 cancels the enrollment' (Send-Request POST "/enrollments/$($e7.enrollmentId)/cancel" $null $s7.Token) 204
$c7 = Wait-For { $i = Get-Invoice $s7 $courseE; if ($i.status -eq 'Cancelled') { $i } }
Test-True 'EnrollmentCancelled -> unpaid invoice Cancelled (BIL-10)' ([bool]$c7) "status=$((Get-Invoice $s7 $courseE).status)"
Test-Step 'Paying a cancelled invoice -> 409' (Send-Request POST "/billing/invoices/$($inv7.id)/pay" @{} $s7.Token) 409 'Billing.InvoiceClosed'

# --- F. messaging tables
Start-Sleep 3
$pending = Invoke-Sql "SELECT COUNT(*) FROM billing.OutboxMessages WHERE ProcessedAt IS NULL;"
Test-True 'billing.OutboxMessages: everything delivered' ($pending -eq '0') "unprocessed=$pending"
$types = Invoke-Sql "SELECT COUNT(DISTINCT Type) FROM enrollment.InboxMessages WHERE ProcessedAt IS NOT NULL AND Type LIKE 'CourseHub.Billing.Contracts.Events.%';"
Test-True 'enrollment.InboxMessages processed all 4 Billing event types' ($types -eq '4') "types=$types"
$created = Invoke-Sql "SELECT COUNT(DISTINCT Type) FROM billing.InboxMessages WHERE ProcessedAt IS NOT NULL;"
Test-True 'billing.InboxMessages processed EnrollmentCreated and EnrollmentCancelled' ($created -eq '2') "types=$created"
$failedInbox = Invoke-Sql "SELECT COUNT(*) FROM billing.InboxMessages WHERE ProcessedAt IS NULL;"
Test-True 'billing.InboxMessages: everything processed' ($failedInbox -eq '0') "unprocessed=$failedInbox"

$results | Format-Table -AutoSize -Wrap | Out-String -Width 220
"{0} passed, {1} failed" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count
