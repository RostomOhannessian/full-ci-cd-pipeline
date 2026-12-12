#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 6: replays an idempotent create, and shows what the API does with a reused key, a missing key, and a key with a different body.
.DESCRIPTION
    "dev lab 6 setup", "dev lab 6 run", and "dev lab 6 cleanup" run this script. The lab page (docs/labs/replay-an-idempotent-request.md) includes the regions below.
.PARAMETER Action
    setup starts the stack, migrates the database, and starts the API. run sends the requests. cleanup stops the API and removes the stack with its data.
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
        Write-DevMessage -Level info -Message 'Step 1: start the stack, apply the migrations, and start the API.'
        $code = Start-LabStack
        if ($code -eq 0) { $code = Start-LabApi }
        # </setup>
        exit $code
    }
    'run' {
        $token = Get-DevApiToken
        $suffix = Get-Random -Minimum 10000 -Maximum 99999
        $category = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $token -Body (@{ name = "Lab 6 $suffix" } | ConvertTo-Json -Compress) -Header @{ 'Idempotency-Key' = "`"lab6-category-$suffix`"" }
        $body = [ordered]@{ sku = "LAB6-$suffix"; name = 'Replayed product'; price = [ordered]@{ amount = '15.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $key = "`"lab6-product-$suffix`""

        # <first>
        Write-DevMessage -Level info -Message 'Step 2: send a create with an Idempotency-Key.'
        $first = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $body -Header @{ 'Idempotency-Key' = $key }
        Write-LabObservation "first send -> $($first.Status), id $($first.Json.id), etag $($first.Headers['etag'])"
        # </first>

        # <replay>
        Write-DevMessage -Level info -Message 'Step 3: send the same request again with the same key, as a client does after a timeout.'
        $replay = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $body -Header @{ 'Idempotency-Key' = $key }
        Write-LabObservation "second send -> $($replay.Status), id $($replay.Json.id), etag $($replay.Headers['etag'])"
        Write-LabObservation "same product: $($first.Json.id -eq $replay.Json.id), products with this SKU in the database: $(Invoke-LabSql -Query "SELECT COUNT(*) FROM catalog.Products WHERE Sku = 'LAB6-$suffix'" | Select-Object -Last 1)"
        # </replay>

        # <reused>
        Write-DevMessage -Level info -Message 'Step 4: reuse the key for a different request. A key names one request, so the API refuses.'
        $other = [ordered]@{ sku = "LAB6-OTHER-$suffix"; name = 'Another product'; price = [ordered]@{ amount = '99.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $reused = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $other -Header @{ 'Idempotency-Key' = $key }
        Write-LabObservation "same key, other body -> $($reused.Status) $($reused.Json.title), type $($reused.Json.type)"
        # </reused>

        # <missing>
        Write-DevMessage -Level info -Message 'Step 5: send a create with no key, and with a key that is not quoted.'
        $none = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $other
        $bare = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $other -Header @{ 'Idempotency-Key' = "lab6-bare-$suffix" }
        Write-LabObservation "no key -> $($none.Status) $($none.Json.title)"
        Write-LabObservation "a key without quotes -> $($bare.Status) $($bare.Json.title)"
        # </missing>

        # <break>
        Write-DevMessage -Level info -Message 'Break it: replay the same request with a token that may only read. A key never gives a caller more rights than its token has.'
        $shopper = Get-DevApiToken -ClientId 'synthetic-shopper'
        $denied = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $shopper -Body $body -Header @{ 'Idempotency-Key' = $key }
        Write-LabObservation "the same request and key with the client synthetic-shopper, which has the role catalog-reader -> $($denied.Status) $($denied.Json.title)"
        # </break>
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
