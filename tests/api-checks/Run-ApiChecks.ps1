param(
    # Run only the scripts whose name contains this text, e.g. -Only phase3
    [string]$Only = ''
)
<#
 Runs every API check script against a real CourseHub.Api (LocalDB).
 It builds the solution, starts the API, runs the scripts, and stops the API.
 Billing needs a short payment window to see invoices expire, so the API is started twice:
   1) normal settings  → every script except phase4-billing
   2) 15-second window → phase4-billing
 Stop your own CourseHub.Api first: the port 5277 must be free.
#>

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\..')
$api = Join-Path $root 'src\Bootstrapper\CourseHub.Api'

if (Get-Process CourseHub.Api -ErrorAction SilentlyContinue) {
    throw 'CourseHub.Api is already running. Stop it first (port 5277 must be free).'
}

dotnet build $root -nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

function Start-Api([hashtable]$Environment) {
    foreach ($key in $Environment.Keys) { Set-Item "env:$key" $Environment[$key] }
    $log = Join-Path ([IO.Path]::GetTempPath()) "coursehub-api-$([guid]::NewGuid().ToString('N')).log"
    $process = Start-Process dotnet -ArgumentList 'run', '--no-build', '--project', "`"$api`"", '--launch-profile', 'http' `
        -RedirectStandardOutput $log -PassThru -WindowStyle Hidden
    foreach ($key in $Environment.Keys) { Remove-Item "env:$key" }

    for ($i = 0; $i -lt 90; $i++) {
        try { if ((Invoke-WebRequest 'http://localhost:5277/health' -UseBasicParsing -TimeoutSec 2).StatusCode -eq 200) { return $process } } catch { }
        if ($process.HasExited) { break }
        Start-Sleep 1
    }
    throw "The API did not start. See $log"
}

function Stop-Api($process) {
    Get-Process CourseHub.Api -ErrorAction SilentlyContinue | Stop-Process -Force
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
    Start-Sleep 1
}

function Invoke-Checks([string[]]$Scripts) {
    foreach ($name in $Scripts) {
        if ($Only -and $name -notlike "*$Only*") { continue }
        $output = & (Join-Path $PSScriptRoot $name) | Out-String
        $summary = ($output.Trim() -split "`n")[-1].Trim()
        $failures = $output -split "`n" | Where-Object { $_ -match '^FAIL' }
        [pscustomobject]@{ Script = $name; Summary = $summary; Ok = -not $failures -and $summary -match ' 0 failed' }
        if ($failures) { $failures | ForEach-Object { Write-Host "  $_" -ForegroundColor Red } }
    }
}

$normal = @(
    'phase1-users.ps1', 'phase1-login.ps1', 'phase1-error-shape.ps1',
    'phase2-courses.ps1', 'phase3-enrollment.ps1', 'phase3_5-messaging.ps1',
    'phase5-notifications.ps1', 'phase6-http-scenario.ps1')
$shortWindow = @('phase4-billing.ps1')

$results = @()

$p = Start-Api @{}
try { $results += Invoke-Checks $normal } finally { Stop-Api $p }

if (-not $Only -or ($shortWindow | Where-Object { $_ -like "*$Only*" })) {
    $p = Start-Api @{ 'Billing__PaymentTimeout' = '00:00:15'; 'Billing__ExpiryCheckInterval' = '00:00:02' }
    try { $results += Invoke-Checks $shortWindow } finally { Stop-Api $p }
}

$results | Format-Table Script, Summary -AutoSize | Out-String -Width 200
if ($results | Where-Object { -not $_.Ok }) { Write-Host 'Some checks FAILED.' -ForegroundColor Red; exit 1 }
Write-Host 'All API checks passed.' -ForegroundColor Green
