param([Parameter(Mandatory)][string]$HttpFile, [int]$WaitSeconds = 3)
# Minimal .http runner: file variables, "# @name" request variables, {{name.response.body.$.path}}, waits on "(wait" steps.

Add-Type -AssemblyName System.Net.Http
$client = [System.Net.Http.HttpClient]::new()
$vars = @{}
$responses = @{}

$text = Get-Content $HttpFile -Raw
$blocks = [regex]::Split($text, '(?m)^###') | Where-Object { $_.Trim() }

function Resolve-JsonPath($json, [string]$path) {
    $node = $json
    foreach ($m in [regex]::Matches($path.TrimStart('$'), '\.([A-Za-z_][\w]*)|\[(\d+)\]')) {
        if ($m.Groups[1].Success) { $node = $node.($m.Groups[1].Value) } else { $node = @($node)[[int]$m.Groups[2].Value] }
    }
    $node
}
function Expand([string]$s) {
    for ($i = 0; $i -lt 5; $i++) {
        $s = [regex]::Replace($s, '\{\{([^}]+)\}\}', {
            param($m)
            $key = $m.Groups[1].Value.Trim()
            if ($key -match '^(\w+)\.response\.body\.(.+)$') { return [string](Resolve-JsonPath $responses[$Matches[1]] $Matches[2]) }
            if ($vars.ContainsKey($key)) { return $vars[$key] }
            return $m.Value
        })
    }
    $s
}

$step = 0
$log = [System.Collections.Generic.List[object]]::new()
foreach ($block in $blocks) {
    $lines = $block -split "`r?`n"
    $title = $lines[0].Trim()
    foreach ($l in $lines) { if ($l -match '^@(\w+)\s*=\s*(.*)$') { $vars[$Matches[1]] = $Matches[2].Trim() } }
    $vars['run'] = $script:RunId
    $reqIndex = [Array]::FindIndex($lines, [Predicate[string]] { param($l) $l -match '^(GET|POST|PUT|DELETE|PATCH)\s' })
    if ($reqIndex -lt 0) { continue }

    $name = ($lines | Where-Object { $_ -match '^#\s*@name\s+(\w+)' } | ForEach-Object { ($_ -split '\s+')[-1] } | Select-Object -First 1)
    if ($title -match '\(wait') { Start-Sleep $WaitSeconds }

    $method, $url = (Expand $lines[$reqIndex]).Split(' ', 2)
    $msg = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($method), $url.Trim())
    $i = $reqIndex + 1; $contentType = $null
    while ($i -lt $lines.Count -and $lines[$i].Trim()) {
        $h, $v = (Expand $lines[$i]).Split(':', 2)
        if ($h -eq 'Content-Type') { $contentType = $v.Trim() } else { $null = $msg.Headers.TryAddWithoutValidation($h.Trim(), $v.Trim()) }
        $i++
    }
    $body = (($lines[$i..($lines.Count - 1)] | Where-Object { $_ -notmatch '^#' }) -join "`n").Trim()
    if ($body) { $msg.Content = [System.Net.Http.StringContent]::new((Expand $body), [Text.Encoding]::UTF8, $(if ($contentType) { $contentType } else { 'application/json' })) }

    $resp = $client.SendAsync($msg).GetAwaiter().GetResult()
    $content = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $json = $null; if ($content) { try { $json = $content | ConvertFrom-Json } catch { } }
    if ($name) { $responses[$name] = $json }
    $step++
    $log.Add([pscustomobject]@{ Step = $title; Status = [int]$resp.StatusCode; Json = $json })
}
$log
