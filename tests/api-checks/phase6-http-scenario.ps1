param([string]$HttpFile = (Join-Path $PSScriptRoot '..\..\src\Bootstrapper\CourseHub.Api\CourseHub.Api.http'))
# Runs CourseHub.Api.http end to end and checks each step's result.

for ($i = 0; $i -lt 60; $i++) { try { if ((Invoke-WebRequest 'http://localhost:5277/health' -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200) { break } } catch { Start-Sleep 1 } }

$script:RunId = [string](Get-Random -Minimum 100000 -Maximum 999999)
$log = . "$PSScriptRoot\run-http-file.ps1" -HttpFile $HttpFile
$results = [System.Collections.Generic.List[object]]::new()
function Check([int]$n, [int]$status, [scriptblock]$extra = { $true }, [string]$what = '') {
    $s = $log[$n - 1]
    $ok = $s.Status -eq $status -and (& $extra $s.Json)
    $results.Add([pscustomobject]@{ Result = $(if ($ok) { 'PASS' } else { 'FAIL' }); Step = $s.Step; Expected = "$status $what".Trim(); Actual = $s.Status })
}

Check 1 200 { param($j) [bool]$j.accessToken } 'token'
Check 2 201
Check 3 204
Check 4 201
Check 5 200 { param($j) [bool]$j.accessToken } 'token'
Check 6 200
Check 7 200 { param($j) $j.outcome -eq 'Enrolled' -and $j.status -eq 'Pending' } 'Enrolled/Pending'
Check 8 200 { param($j) @($j).Count -ge 1 -and $j[0].status -eq 'Unpaid' -and $j[0].amount -eq 49.99 } 'Unpaid 49.99'
Check 9 200 { param($j) $j.outcome -eq 'Succeeded' } 'Succeeded'
Check 10 200 { param($j) ($j.enrollments | Select-Object -First 1).status -eq 'Confirmed' } 'Confirmed'
Check 11 200 { param($j) @($j).Count -eq 1 -and $j[0].subject -like '*is confirmed*' } '1 message'
Check 12 200 { param($j) @($j.students).Count -eq 1 } '1 student'
Check 13 204
Check 14 200 { param($j) ($j.enrollments | Select-Object -First 1).status -eq 'Cancelled' } 'Cancelled'
Check 15 200 { param($j) $j.status -eq 'Refunded' -and @($j.attempts).Count -eq 1 } 'Refunded'
Check 16 200 { param($j) @($j).Count -eq 2 -and @($j | Where-Object kind -eq 'EnrollmentCancelled')[0].subject -like '*refund*is complete*' } '2 messages, refund'

$results | Format-Table -AutoSize -Wrap | Out-String -Width 200
"{0} passed, {1} failed (run {2})" -f ($results | Where-Object Result -eq 'PASS').Count, ($results | Where-Object Result -eq 'FAIL').Count, $script:RunId
