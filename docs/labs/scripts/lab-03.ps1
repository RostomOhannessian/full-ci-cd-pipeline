#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 3: creates a product through the command path of the API and watches the transactional outbox deliver its events.
.DESCRIPTION
    "dev lab 3 setup", "dev lab 3 run", and "dev lab 3 cleanup" run this script. The lab page (docs/labs/create-a-product-and-watch-the-outbox.md) includes the regions below, which the comments of the
    form "# <name>" and "# </name>" mark. The requests are the ones that a client sends, so the page shows the contract and not a wrapper.
.PARAMETER Action
    setup starts the stack, migrates the database, and starts the API. run sends the requests and reads the outbox. cleanup stops the API and removes the stack with its data.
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
        # <token>
        Write-DevMessage -Level info -Message 'Step 2: get a token for the client smoke-tests from Keycloak. Its service account has the role catalog-admin.'
        $token = Get-DevApiToken
        Write-LabObservation 'a token arrived (its secret stays in .env and is never printed)'
        # </token>

        # <create>
        Write-DevMessage -Level info -Message 'Step 3: create a category and then a product. Each create carries an Idempotency-Key.'
        $suffix = Get-Random -Minimum 10000 -Maximum 99999
        $category = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $token -Body (@{ name = "Lab 3 $suffix" } | ConvertTo-Json -Compress) -Header @{ 'Idempotency-Key' = "`"lab3-category-$suffix`"" }
        Write-LabObservation "POST /api/v1/categories -> $($category.Status), id $($category.Json.id)"
        $body = [ordered]@{ sku = "LAB3-$suffix"; name = 'Lab keyboard'; price = [ordered]@{ amount = '49.90'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $product = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $body -Header @{ 'Idempotency-Key' = "`"lab3-product-$suffix`"" }
        Write-LabObservation "POST /api/v1/products -> $($product.Status), location $($product.Headers['location']), etag $($product.Headers['etag'])"
        # </create>

        # <outbox>
        Write-DevMessage -Level info -Message 'Step 4: read the outbox. The commit wrote one row per domain event in the same transaction as the product.'
        $query = "SELECT TOP 2 EventType, Status, Attempts, CASE WHEN CompletedAt IS NULL THEN 'not yet' ELSE 'done' END AS Delivered FROM catalog.OutboxMessages ORDER BY CreatedAt DESC"
        foreach ($line in (Invoke-LabSql -Query $query)) { Write-LabObservation $line }
        # </outbox>

        # <deliver>
        Write-DevMessage -Level info -Message 'Step 5: wait until the outbox has delivered every row, and count the receipts of the handlers.'
        $deadline = (Get-Date).AddSeconds(60)
        do {
            $pending = [int](Invoke-LabSql -Query 'SELECT COUNT(*) FROM catalog.OutboxMessages WHERE CompletedAt IS NULL' | Select-Object -Last 1)
            if ($pending -eq 0) { break }
            Start-Sleep -Seconds 1
        } while ((Get-Date) -lt $deadline)
        Write-LabObservation "rows not yet delivered: $pending"
        Write-LabObservation "receipts of handlers: $(Invoke-LabSql -Query 'SELECT COUNT(*) FROM catalog.OutboxReceipts' | Select-Object -Last 1)"
        # </deliver>

        # <read>
        Write-DevMessage -Level info -Message 'Step 6: read the product back through the query path. The answer is the same representation and the same ETag.'
        $read = Invoke-DevApi -Method Get -Path "/api/v1/products/$($product.Json.id)" -Token $token
        Write-LabObservation "GET $($product.Headers['location']) -> $($read.Status), etag $($read.Headers['etag']), name '$($read.Json.name)'"
        # </read>

        # <break>
        Write-DevMessage -Level info -Message 'Break it: create a product in a category that does not exist, and count the outbox rows before and after.'
        $before = [int](Invoke-LabSql -Query 'SELECT COUNT(*) FROM catalog.OutboxMessages' | Select-Object -Last 1)
        $bad = [ordered]@{ sku = "LAB3-BAD-$suffix"; name = 'Orphan'; price = [ordered]@{ amount = '1.00'; currency = 'USD' }; categoryId = [guid]::NewGuid().ToString() } | ConvertTo-Json -Compress
        $refused = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $bad -Header @{ 'Idempotency-Key' = "`"lab3-bad-$suffix`"" }
        $after = [int](Invoke-LabSql -Query 'SELECT COUNT(*) FROM catalog.OutboxMessages' | Select-Object -Last 1)
        Write-LabObservation "POST with an unknown category -> $($refused.Status) $($refused.Json.title); outbox rows $before before, $after after"
        # </break>

        # <outage>
        Write-DevMessage -Level info -Message 'Break it again: stop Valkey, create a product, and watch the outbox keep the message until the cache can be told.'
        $compose = Get-DevComposeArgument
        Invoke-DevNative -FilePath 'docker' -ArgumentList ($compose + @('stop', 'valkey')) | Out-Null
        $third = [ordered]@{ sku = "LAB3-OUT-$suffix"; name = 'Created while Valkey is down'; price = [ordered]@{ amount = '5.00'; currency = 'USD' }; categoryId = $category.Json.id } | ConvertTo-Json -Compress
        $outage = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $token -Body $third -Header @{ 'Idempotency-Key' = "`"lab3-outage-$suffix`"" }
        Write-LabObservation "POST while Valkey is down -> $($outage.Status): the commit does not depend on the cache"
        Start-Sleep -Seconds 3
        foreach ($line in (Invoke-LabSql -Query "SELECT TOP 1 EventType, Status, Attempts, LEFT(ISNULL(LastError, 'none'), 70) AS LastError FROM catalog.OutboxMessages ORDER BY CreatedAt DESC")) { Write-LabObservation $line }
        Invoke-DevNative -FilePath 'docker' -ArgumentList ($compose + @('start', 'valkey')) | Out-Null
        $deadline = (Get-Date).AddSeconds(120)
        do {
            $pending = [int](Invoke-LabSql -Query 'SELECT COUNT(*) FROM catalog.OutboxMessages WHERE CompletedAt IS NULL' | Select-Object -Last 1)
            if ($pending -eq 0) { break }
            Start-Sleep -Seconds 2
        } while ((Get-Date) -lt $deadline)
        Write-LabObservation "after Valkey returned, rows not yet delivered: $pending"
        foreach ($line in (Invoke-LabSql -Query "SELECT TOP 1 EventType, Status, Attempts FROM catalog.OutboxMessages ORDER BY CreatedAt DESC")) { Write-LabObservation $line }
        # </outage>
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
