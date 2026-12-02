Set-StrictMode -Version Latest

# `dev seed`: creates the demonstration catalog of scripts/seed/demo-catalog.json through the command path of the API, with the requests that a client sends. A migration never inserts data, and the
# production overlay is never seeded (plan section 8.4, REQ-DATA-007). Each request carries a key that its item names, so a second run replays the first and creates nothing. The command refuses an API
# address that is not this machine.

Import-Module (Join-Path $PSScriptRoot 'Dev.Common.psm1')
Import-Module (Join-Path $PSScriptRoot 'Dev.Api.psm1')

function Get-DevSeedKey {
    <#
    .SYNOPSIS
        Returns the quoted idempotency key of a seed item, for example "seed-category-desk-accessories".
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [Parameter(Mandatory)] [ValidateSet('category', 'product')] [string] $Kind,
        [Parameter(Mandatory)] [string] $Text
    )

    $slug = ([regex]::Replace($Text.ToLowerInvariant(), '[^a-z0-9]+', '-')).Trim('-')
    return "`"seed-$Kind-$slug`""
}

function Read-DevSeedFile {
    <#
    .SYNOPSIS
        Reads the seed file and checks that every product names a category of the file.
    #>
    [CmdletBinding()]
    param([string] $Path = (Join-Path (Get-DevRepositoryRoot) 'scripts' 'seed' 'demo-catalog.json'))

    $seed = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json -Depth 10
    $names = @($seed.categories | ForEach-Object { $_.name })
    foreach ($product in $seed.products) {
        if ($product.category -notin $names) { throw "The product $($product.sku) names the category '$($product.category)', which the seed file does not define." }
    }

    return $seed
}

function Invoke-DevSeed {
    <#
    .SYNOPSIS
        Sends the seed file to the API and returns 0 when every item exists, or 1 when a request failed.
    .PARAMETER ApiUrl
        The address of the API. It must name this machine.
    .PARAMETER Token
        An access token with the scopes and the role of an administrator. When it is missing, the command asks the Keycloak of the stack for one.
    #>
    [CmdletBinding()]
    [OutputType([int])]
    param(
        [string] $ApiUrl = 'http://127.0.0.1:8080',
        [string] $Token,
        [string] $SeedPath,
        [string] $RepositoryRoot = (Get-DevRepositoryRoot)
    )

    if (-not (Test-DevLoopbackUrl -Url $ApiUrl)) {
        Write-DevMessage -Level fail -Message "seed: '$ApiUrl' is not this machine. Demonstration data is created on a local stack only, and the production overlay is never seeded."
        return 1
    }

    if (-not $SeedPath) { $SeedPath = Join-Path $RepositoryRoot 'scripts' 'seed' 'demo-catalog.json' }
    $seed = Read-DevSeedFile -Path $SeedPath
    if (-not $Token) { $Token = Get-DevApiToken -RepositoryRoot $RepositoryRoot }

    $created = 0
    $existing = 0
    $failed = 0
    $categoryIds = @{}

    foreach ($category in $seed.categories) {
        $body = @{ name = $category.name } | ConvertTo-Json -Compress
        $answer = Invoke-DevApi -Method Post -Path '/api/v1/categories' -Token $Token -Body $body -BaseUrl $ApiUrl -Header @{ 'Idempotency-Key' = (Get-DevSeedKey -Kind category -Text $category.name) }
        if ($answer.Status -eq 201) { $categoryIds[$category.name] = $answer.Json.id; $created++; continue }
        if ($answer.Status -eq 409) {
            $page = Invoke-DevApi -Method Get -Path '/api/v1/categories?pageSize=100' -Token $Token -BaseUrl $ApiUrl
            $match = @($page.Json.items | Where-Object { $_.name -eq $category.name }) | Select-Object -First 1
            if ($match) { $categoryIds[$category.name] = $match.id; $existing++; continue }
        }

        Write-DevMessage -Level fail -Message "seed: category '$($category.name)' answered $($answer.Status)."
        $failed++
    }

    foreach ($product in $seed.products) {
        if (-not $categoryIds.ContainsKey($product.category)) { $failed++; continue }

        $body = [ordered]@{ sku = $product.sku; name = $product.name; description = $product.description; price = [ordered]@{ amount = $product.price.amount; currency = $product.price.currency }; categoryId = $categoryIds[$product.category] } | ConvertTo-Json -Compress -Depth 5
        $answer = Invoke-DevApi -Method Post -Path '/api/v1/products' -Token $Token -Body $body -BaseUrl $ApiUrl -Header @{ 'Idempotency-Key' = (Get-DevSeedKey -Kind product -Text $product.sku) }
        if ($answer.Status -eq 201) { $created++ }
        elseif ($answer.Status -eq 409) { $existing++ }
        else { Write-DevMessage -Level fail -Message "seed: product '$($product.sku)' answered $($answer.Status)."; $failed++ }
    }

    $level = if ($failed -eq 0) { 'ok' } else { 'fail' }
    Write-DevMessage -Level $level -Message "seed: $created created or replayed, $existing already there, $failed failed."
    return ($failed -eq 0 ? 0 : 1)
}

Export-ModuleMember -Function Get-DevSeedKey, Read-DevSeedFile, Invoke-DevSeed
