#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 4: proves the two cache levels and the invalidation across two nodes of the API.
.DESCRIPTION
    "dev lab 4 setup", "dev lab 4 run", and "dev lab 4 cleanup" run this script. The lab page (docs/labs/prove-two-level-caching.md) includes the regions below. Node A listens on 8080 and node B on 8090.
    Both share the SQL Server database, the Valkey server, and the cache environment, and nothing else.
.PARAMETER Action
    setup starts the stack, migrates the database, and starts both nodes. run sends the requests. cleanup stops both nodes and removes the stack with its data.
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

switch ($Action) {
    'setup' {
        # <setup>
        Write-DevMessage -Level info -Message 'Step 1: start the stack, apply the migrations, and start two nodes of the API.'
        $code = Start-LabStack
        if ($code -eq 0) { $code = Start-LabApi -Name a -PublicPort 8080 -ManagementPort 8081 }
        if ($code -eq 0) { $code = Start-LabApi -Name b -PublicPort 8090 -ManagementPort 8091 }
        # </setup>
        exit $code
    }
    'run' {
        $token = Get-DevApiToken
        $nodeA = 'http://127.0.0.1:8080'
        $nodeB = 'http://127.0.0.1:8090'

        # <write>
        Write-DevMessage -Level info -Message 'Step 2: write a product on node A, and count the keys that the shared cache holds.'
        $suffix = Get-Random -Minimum 10000 -Maximum 99999
        $category = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $token -BaseUrl $nodeA -Body (@{ name = "Lab 4 $suffix" } | ConvertTo-Json -Compress) -Header @{ 'Idempotency-Key' = "`"lab4-category-$suffix`"" }
        $body = [ordered]@{ sku = "LAB4-$suffix"; name = 'Before'; price = [ordered]@{ amount = '10.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $product = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -BaseUrl $nodeA -Body $body -Header @{ 'Idempotency-Key' = "`"lab4-product-$suffix`"" }
        $path = "/api/v1/products/$($product.Json.id)"
        Write-LabObservation "node A created the product -> $($product.Status), etag $($product.Headers['etag'])"
        Write-LabObservation "keys in Valkey before any read: $((Invoke-DevValkey -Command @('info', 'keyspace')).Output -join ' ')"
        # </write>

        # <fill>
        Write-DevMessage -Level info -Message 'Step 3: read the product on node B. The first read fills the cache of node B and the shared cache.'
        $first = Invoke-DevApi -Method Get -Path $path -Token $token -BaseUrl $nodeB
        Write-LabObservation "node B read -> $($first.Status), name '$($first.Json.name)', etag $($first.Headers['etag'])"
        Write-LabObservation "keys in Valkey after the read: $((Invoke-DevValkey -Command @('info', 'keyspace')).Output -join ' ')"
        # </fill>

        # <memory>
        Write-DevMessage -Level info -Message 'Step 4: stop Valkey and read again on node B. The answer comes from the memory of node B, which is the first level.'
        $compose = Get-DevComposeArgument
        Invoke-DevNative -FilePath 'docker' -ArgumentList ($compose + @('stop', 'valkey')) | Out-Null
        $offline = Invoke-DevApi -Method Get -Path $path -Token $token -BaseUrl $nodeB
        Write-LabObservation "node B read with Valkey stopped -> $($offline.Status), name '$($offline.Json.name)'"
        Invoke-DevNative -FilePath 'docker' -ArgumentList ($compose + @('start', 'valkey')) | Out-Null
        Start-Sleep -Seconds 10
        # </memory>

        # <invalidate>
        Write-DevMessage -Level info -Message 'Step 5: rename the product on node A, then read on node B until it shows the new name.'
        $change = [ordered]@{ name = 'After'; price = [ordered]@{ amount = '12.50'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $put = Invoke-DevApi -Method Put -Path $path -Token $token -BaseUrl $nodeA -Body $change -Header @{ 'If-Match' = $product.Headers['etag'] }
        Write-LabObservation "node A changed the product -> $($put.Status), new etag $($put.Headers['etag'])"
        $watch = [Diagnostics.Stopwatch]::StartNew()
        do {
            $seen = Invoke-DevApi -Method Get -Path $path -Token $token -BaseUrl $nodeB
            if ($seen.Json.name -eq 'After') { break }
            Start-Sleep -Milliseconds 200
        } while ($watch.Elapsed.TotalSeconds -lt 30)
        Write-LabObservation "node B shows '$($seen.Json.name)' with etag $($seen.Headers['etag']) after $([int]$watch.Elapsed.TotalMilliseconds) ms"
        # </invalidate>
        exit 0
    }
    'cleanup' {
        # <cleanup>
        Write-DevMessage -Level info -Message 'Cleanup: stop both nodes, stop the stack, and delete its data.'
        Stop-LabApi
        $code = Invoke-DevCompose -Action reset
        # </cleanup>
        exit $code
    }
}
