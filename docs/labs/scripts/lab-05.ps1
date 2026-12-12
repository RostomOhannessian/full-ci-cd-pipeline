#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 5: triggers the 428 and 412 answers of the optimistic concurrency rules of the API, and the 304 answer of a conditional read.
.DESCRIPTION
    "dev lab 5 setup", "dev lab 5 run", and "dev lab 5 cleanup" run this script. The lab page (docs/labs/trigger-428-and-412.md) includes the regions below.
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

        # <create>
        Write-DevMessage -Level info -Message 'Step 2: create a product and keep the ETag of its first version.'
        $suffix = Get-Random -Minimum 10000 -Maximum 99999
        $category = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $token -Body (@{ name = "Lab 5 $suffix" } | ConvertTo-Json -Compress) -Header @{ 'Idempotency-Key' = "`"lab5-category-$suffix`"" }
        $body = [ordered]@{ sku = "LAB5-$suffix"; name = 'Version one'; price = [ordered]@{ amount = '20.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $created = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $body -Header @{ 'Idempotency-Key' = "`"lab5-product-$suffix`"" }
        $path = "/api/v1/products/$($created.Json.id)"
        $first = $created.Headers['etag']
        Write-LabObservation "POST -> $($created.Status), etag of version one $first"
        # </create>

        # <missing>
        Write-DevMessage -Level info -Message 'Step 3: change the product without If-Match. The API refuses to guess which version you meant.'
        $change = [ordered]@{ name = 'Version two'; price = [ordered]@{ amount = '22.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $missing = Invoke-DevApi -Method Put -Path $path -Token $token -Body $change
        Write-LabObservation "PUT without If-Match -> $($missing.Status) $($missing.Json.title), type $($missing.Json.type)"
        # </missing>

        # <fresh>
        Write-DevMessage -Level info -Message 'Step 4: change it again with the ETag that you hold. It names the version that you read, so the change succeeds.'
        $changed = Invoke-DevApi -Method Put -Path $path -Token $token -Body $change -Header @{ 'If-Match' = $first }
        $second = $changed.Headers['etag']
        Write-LabObservation "PUT with If-Match $first -> $($changed.Status), new etag $second"
        # </fresh>

        # <stale>
        Write-DevMessage -Level info -Message 'Step 5: a second client still holds the first ETag and sends its own change. The version moved on, so the API refuses it.'
        $other = [ordered]@{ name = 'Version two, by another client'; price = [ordered]@{ amount = '25.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $stale = Invoke-DevApi -Method Put -Path $path -Token $token -Body $other -Header @{ 'If-Match' = $first }
        Write-LabObservation "PUT with the stale If-Match $first -> $($stale.Status) $($stale.Json.title), type $($stale.Json.type)"
        $current = Invoke-DevApi -Method Get -Path $path -Token $token
        Write-LabObservation "the product is still '$($current.Json.name)'"
        # </stale>

        # <conditional>
        Write-DevMessage -Level info -Message 'Step 6: a conditional read. The client holds the current ETag, so the API sends no body.'
        $not = Invoke-DevApi -Method Get -Path $path -Token $token -Header @{ 'If-None-Match' = $second }
        Write-LabObservation "GET with If-None-Match $second -> $($not.Status), body length $($not.Body.Length)"
        # </conditional>

        # <break>
        Write-DevMessage -Level info -Message 'Break it: repeat the change that succeeded in step 4, as a client does when it did not see the answer.'
        $retry = Invoke-DevApi -Method Put -Path $path -Token $token -Body $change -Header @{ 'If-Match' = $first }
        Write-LabObservation "the retry with the old ETag -> $($retry.Status): the first attempt took effect, so the old version no longer exists"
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
