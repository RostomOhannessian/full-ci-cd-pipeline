Set-StrictMode -Version Latest

# The calls of the dev command to the catalog API: a token from the Keycloak of the stack, a request that returns the answer even when its status is an error, and the guard that keeps a seed or
# a lab on this machine. `dev seed` and the lab scripts under docs/labs/scripts use them, so a lab shows the requests that a client sends and not a wrapper that hides them (ADR-0048).

Import-Module (Join-Path $PSScriptRoot 'Dev.Common.psm1')
Import-Module (Join-Path $PSScriptRoot 'Dev.Env.psm1')
Import-Module (Join-Path $PSScriptRoot 'Dev.Compose.psm1')

function Test-DevLoopbackUrl {
    <#
    .SYNOPSIS
        Returns true when the address names this machine only. Seed data and labs never reach a shared environment.
    #>
    [CmdletBinding()]
    [OutputType([bool])]
    param([Parameter(Mandatory)] [AllowEmptyString()] [string] $Url)

    $uri = $null
    if (-not [Uri]::TryCreate($Url, [UriKind]::Absolute, [ref] $uri)) { return $false }
    if ($uri.Scheme -notin 'http', 'https') { return $false }

    return $uri.Host -in 'localhost', '127.0.0.1', '[::1]', '::1'
}

function Get-DevApiToken {
    <#
    .SYNOPSIS
        Gets an access token for the API from the Keycloak of the stack, as a confidential client with the client credentials grant, and returns the token text.
    .DESCRIPTION
        The default client is smoke-tests, whose service account has every catalog scope and the role catalog-admin (identity/keycloak/realms/catalog-realm.json). The secret comes from .env,
        and it is never printed.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param(
        [string] $ClientId = 'smoke-tests',
        [string] $RepositoryRoot = (Get-DevRepositoryRoot)
    )

    $environment = Get-DevStackEnvironment -RepositoryRoot $RepositoryRoot
    $secret = $environment['CATALOG_SMOKE_TESTS_SECRET']
    if ($ClientId -ne 'smoke-tests') { $secret = $environment['CATALOG_SYNTHETIC_SHOPPER_SECRET'] }
    $issuer = "http://localhost:$($environment['KEYCLOAK_PORT'])/realms/catalog"

    $body = @{ grant_type = 'client_credentials'; client_id = $ClientId; client_secret = $secret }
    $response = Invoke-RestMethod -Method Post -Uri "$issuer/protocol/openid-connect/token" -Body $body -TimeoutSec 15
    return [string] $response.access_token
}

function Invoke-DevApi {
    <#
    .SYNOPSIS
        Sends one request to the catalog API and returns the status, the headers, and the body, also when the status is an error.
    .DESCRIPTION
        Header names are returned in lower case, and a header with several values is joined with a comma. Json holds the parsed body, or null when the body is empty or is not JSON.
    #>
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)] [string] $Method,
        [Parameter(Mandatory)] [string] $Path,
        [string] $Token,
        [string] $Body,
        [hashtable] $Header = @{},
        [string] $BaseUrl = 'http://127.0.0.1:8080'
    )

    $headers = @{}
    foreach ($name in $Header.Keys) { $headers[$name] = $Header[$name] }
    if ($Token) { $headers['Authorization'] = "Bearer $Token" }

    $request = @{ Method = $Method; Uri = ($BaseUrl.TrimEnd('/') + $Path); Headers = $headers; SkipHttpErrorCheck = $true; SkipHeaderValidation = $true; TimeoutSec = 30 }
    if ($Body) { $request['Body'] = $Body; $request['ContentType'] = 'application/json' }

    $response = Invoke-WebRequest @request
    $received = @{}
    foreach ($name in $response.Headers.Keys) { $received[$name.ToLowerInvariant()] = ($response.Headers[$name] -join ', ') }

    $text = if ($response.Content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($response.Content) } else { [string] $response.Content }
    $json = $null
    if ($text) { try { $json = $text | ConvertFrom-Json -Depth 20 } catch { $json = $null } }

    return [pscustomobject]@{ Status = [int] $response.StatusCode; Headers = $received; Body = $text; Json = $json }
}

Export-ModuleMember -Function Test-DevLoopbackUrl, Get-DevApiToken, Invoke-DevApi
