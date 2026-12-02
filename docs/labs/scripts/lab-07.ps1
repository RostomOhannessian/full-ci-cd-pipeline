#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 7: follows one request through the API by its trace identifier, in the traces and the logs that the API sends to the telemetry stack.
.DESCRIPTION
    "dev lab 7 setup", "dev lab 7 run", and "dev lab 7 cleanup" run this script. The lab page (docs/labs/trace-a-request-end-to-end.md) includes the regions below. The script asks Grafana for the data
    through its API, with the administrator password of .env, which stays on this machine.
.PARAMETER Action
    setup starts the stack, migrates the database, and starts the API. run sends the requests and reads the telemetry. cleanup stops the API and removes the stack with its data.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('setup', 'run', 'cleanup')] [string] $Action
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path -Path (Join-Path $PSScriptRoot '..' '..' '..')).ProviderPath
foreach ($name in 'Dev.Common', 'Dev.Env', 'Dev.Compose', 'Dev.Api') { Import-Module (Join-Path $root 'scripts' 'modules' "$name.psm1") }
Import-Module (Join-Path $PSScriptRoot 'LabApi.psm1')

# Asks Grafana for a data source of a type, and returns the proxied path of its API.
function Get-LabDataSource {
    param([Parameter(Mandatory)] [string] $Type, [Parameter(Mandatory)] [hashtable] $Header, [Parameter(Mandatory)] [int] $Port)

    $sources = Invoke-RestMethod -Uri "http://localhost:$Port/api/datasources" -Headers $Header
    $source = @($sources | Where-Object { $_.type -eq $Type }) | Select-Object -First 1
    return "http://localhost:$Port/api/datasources/proxy/uid/$($source.uid)"
}

switch ($Action) {
    'setup' {
        # <setup>
        Write-DevMessage -Level info -Message 'Step 1: start the stack, apply the migrations, and start the API. The API sends its telemetry to the stack by default.'
        $code = Start-LabStack
        if ($code -eq 0) { $code = Start-LabApi }
        # </setup>
        exit $code
    }
    'run' {
        $token = Get-DevApiToken
        $environment = Get-DevStackEnvironment
        # Grafana listens on 127.0.0.1 only, and its API takes the administrator password as a basic authorization header.
        $grafana = @{ Authorization = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes("admin:$($environment['GRAFANA_ADMIN_PASSWORD'])")) }
        $port = [int]$environment['GRAFANA_PORT']

        # <send>
        Write-DevMessage -Level info -Message 'Step 2: start a trace yourself. A W3C traceparent header names the trace, and the API joins it.'
        $traceId = -join (1..16 | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) })
        $parent = "00-$traceId-$(-join (1..8 | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) }))-01"
        $suffix = Get-Random -Minimum 10000 -Maximum 99999
        $category = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $token -Body (@{ name = "Lab 7 $suffix" } | ConvertTo-Json -Compress) -Header @{ 'Idempotency-Key' = "`"lab7-category-$suffix`""; traceparent = $parent }
        Write-LabObservation "POST /api/v1/categories with trace $traceId -> $($category.Status)"
        # </send>

        # <failure>
        Write-DevMessage -Level info -Message 'Step 3: send a request that fails, with no token. The error body names the trace of the request.'
        $refused = Invoke-DevApi -Method Get -Path '/api/v1/products' -Header @{ traceparent = "00-$traceId-0123456789abcdef-01" }
        Write-LabObservation "GET /api/v1/products without a token -> $($refused.Status) $($refused.Json.title), traceId in the body: $($refused.Json.traceId)"
        Write-LabObservation "the same trace as the one that you started: $($refused.Json.traceId -eq $traceId)"
        # </failure>

        # <traces>
        Write-DevMessage -Level info -Message 'Step 4: ask Tempo for the trace. The exporter sends in batches, so the script waits for the spans.'
        $tempo = Get-LabDataSource -Type 'tempo' -Header $grafana -Port $port
        $spans = @()
        $deadline = (Get-Date).AddSeconds(90)
        do {
            try {
                $trace = Invoke-RestMethod -Uri "$tempo/api/traces/$traceId" -Headers $grafana
                $spans = @($trace.batches | ForEach-Object { $_.scopeSpans } | ForEach-Object { $_.spans })
            }
            catch { $spans = @() }
            if ($spans.Count -ge 3) { break }
            Start-Sleep -Seconds 3
        } while ((Get-Date) -lt $deadline)
        Write-LabObservation "spans in the trace: $($spans.Count)"
        foreach ($name in ($spans | ForEach-Object { $_.name } | Group-Object | Sort-Object Name)) { Write-LabObservation "  $($name.Count) x $($name.Name)" }
        # </traces>

        # <logs>
        Write-DevMessage -Level info -Message 'Step 5: ask Loki for the log records of the same trace.'
        $loki = Get-LabDataSource -Type 'loki' -Header $grafana -Port $port
        $query = [uri]::EscapeDataString("{service_name=`"catalog-api`"} | trace_id=`"$traceId`"")
        $logs = Invoke-RestMethod -Uri "$loki/loki/api/v1/query_range?query=$query&limit=20&since=1h" -Headers $grafana
        $lines = @($logs.data.result | ForEach-Object { $_.values } | ForEach-Object { $_[1] })
        Write-LabObservation "log records with this trace identifier: $($lines.Count)"
        foreach ($line in ($lines | Select-Object -First 3)) { Write-LabObservation "  $($line.Substring(0, [Math]::Min(110, $line.Length)))" }
        # </logs>
        exit 0
    }
    'cleanup' {
        # <cleanup>
        Write-DevMessage -Level info -Message 'Cleanup: stop the API, stop the stack, and delete its data.'
        Stop-LabApi
        $code = Invoke-DevCompose -Action reset
        # </cleanup>
        exit $code
    }
}
