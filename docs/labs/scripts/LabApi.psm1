Set-StrictMode -Version Latest

# The steps that the labs share when they need the API: start the stack, migrate the database, start one or two nodes of the API, ask the database, and stop it all. A lab script imports this module and
# keeps its own requests in plain sight, so the lab page can include them. The code here is the setup and not the lesson.

$root = (Resolve-Path -Path (Join-Path $PSScriptRoot '..' '..' '..')).ProviderPath
Import-Module (Join-Path $root 'scripts' 'modules' 'Dev.Common.psm1')
Import-Module (Join-Path $root 'scripts' 'modules' 'Dev.Env.psm1')
Import-Module (Join-Path $root 'scripts' 'modules' 'Dev.Compose.psm1')
Import-Module (Join-Path $root 'scripts' 'modules' 'Dev.Api.psm1')

# The folder of the pid and log files of the nodes. It is under .dev, which Git ignores.
function Get-LabStateRoot {
    $folder = Join-Path $root '.dev' 'lab'
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    return $folder
}

function Write-LabObservation {
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingWriteHost', '', Justification = 'A lab prints what the learner should observe.')]
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Text)

    Write-Host "  observe: $Text"
}

function Start-LabStack {
    <#
    .SYNOPSIS
        Starts the API-only stack and applies the migrations that ship to the database of the stack. Returns 0 on success.
    .DESCRIPTION
        The application never migrates (ADR-0033), so a lab applies the migrations with the EF Core tool, as the runbook of the database migration does with the bundle. The stack's sa login is the
        migrator here because the stack is local and disposable.
    #>
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A lab step starts or stops local processes on purpose, and the learner runs it by name.')]
    [CmdletBinding()]
    [OutputType([int])]
    param()

    Initialize-DevEnvironment | Out-Null
    $code = Invoke-DevCompose -Action up
    if ($code -ne 0) { return $code }

    $environment = Get-DevStackEnvironment
    $connection = "Server=localhost,$($environment['SQL_PORT']);Database=catalog;User Id=sa;Password=$($environment['MSSQL_SA_PASSWORD']);Encrypt=True;TrustServerCertificate=True"
    $code = Invoke-DevNativeLive -FilePath 'dotnet' -ArgumentList @('tool', 'restore') -WorkingDirectory $root
    if ($code -ne 0) { return $code }

    return Invoke-DevNativeLive -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @(
        'tool', 'run', 'dotnet-ef', 'database', 'update', '--project', 'src/Catalog.Infrastructure', '--startup-project', 'src/Catalog.Infrastructure', '--context', 'CatalogDbContext', '--connection', $connection)
}

function Start-LabApi {
    <#
    .SYNOPSIS
        Builds the API and starts one node of it in the background, with the settings of the Compose stack, and waits until the probe on its management port says that it is ready.
    .PARAMETER Name
        A short name for the node. It names the pid file and the log file.
    #>
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A lab step starts or stops local processes on purpose, and the learner runs it by name.')]
    [CmdletBinding()]
    [OutputType([int])]
    param(
        [string] $Name = 'a',
        [int] $PublicPort = 8080,
        [int] $ManagementPort = 8081
    )

    $state = Get-LabStateRoot
    $pidFile = Join-Path $state "api-$Name.pid"
    if (Test-Path -Path $pidFile) { Stop-LabApi -Name $Name }

    $code = Invoke-DevNativeLive -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('build', 'src/Catalog.Api/Catalog.Api.csproj', '--configuration', 'Release')
    if ($code -ne 0) { return $code }

    $environment = Get-DevStackEnvironment
    $settings = @{
        ASPNETCORE_ENVIRONMENT                = 'Development'
        Catalog__Database__Password           = $environment['MSSQL_SA_PASSWORD']
        Catalog__Valkey__Password             = $environment['VALKEY_APP_PASSWORD']
        Catalog__Hosting__PublicPort          = "$PublicPort"
        Catalog__Hosting__ManagementPort      = "$ManagementPort"
        OTEL_METRIC_EXPORT_INTERVAL           = '5000'
    }

    $previous = @{}
    foreach ($key in $settings.Keys) { $previous[$key] = [Environment]::GetEnvironmentVariable($key); [Environment]::SetEnvironmentVariable($key, $settings[$key]) }
    try {
        $output = Join-Path $root 'src' 'Catalog.Api' 'bin' 'Release' 'net10.0'
        $process = Start-Process -FilePath 'dotnet' -ArgumentList @((Join-Path $output 'Catalog.Api.dll')) -WorkingDirectory $output -PassThru -WindowStyle Hidden `
            -RedirectStandardOutput (Join-Path $state "api-$Name.log") -RedirectStandardError (Join-Path $state "api-$Name.err.log")
    }
    finally {
        foreach ($key in $previous.Keys) { [Environment]::SetEnvironmentVariable($key, $previous[$key]) }
    }

    Set-Content -Path $pidFile -Value $process.Id
    return (Wait-LabApi -ManagementPort $ManagementPort -PublicPort $PublicPort)
}

function Wait-LabApi {
    <#
    .SYNOPSIS
        Waits until the readiness probe of a node answers 200, for up to two minutes. Returns 0 when it does.
    #>
    [CmdletBinding()]
    [OutputType([int])]
    param([int] $ManagementPort = 8081, [int] $PublicPort = 8080)

    $deadline = (Get-Date).AddMinutes(2)
    while ((Get-Date) -lt $deadline) {
        try {
            $answer = Invoke-DevApi -Method Get -Path '/health/ready' -BaseUrl "http://127.0.0.1:$ManagementPort"
            if ($answer.Status -eq 200) {
                Write-DevMessage -Level ok -Message "The API answers on 127.0.0.1:$PublicPort, and its probes on 127.0.0.1:$ManagementPort."
                return 0
            }
        }
        catch { Write-Verbose "The node is not up yet: $($_.Exception.Message)" }
        Start-Sleep -Seconds 2
    }

    Write-DevMessage -Level fail -Message "The API did not become ready on 127.0.0.1:$ManagementPort. Read .dev/lab/*.log."
    return 1
}

function Stop-LabApi {
    <#
    .SYNOPSIS
        Stops the nodes that Start-LabApi started, one by name or all of them.
    #>
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSUseShouldProcessForStateChangingFunctions', '', Justification = 'A lab step starts or stops local processes on purpose, and the learner runs it by name.')]
    [CmdletBinding()]
    param([string] $Name)

    $filter = if ($Name) { "api-$Name.pid" } else { 'api-*.pid' }
    foreach ($file in (Get-ChildItem -Path (Get-LabStateRoot) -Filter $filter -ErrorAction SilentlyContinue)) {
        $id = [int](Get-Content -Path $file.FullName -Raw)
        $process = Get-Process -Id $id -ErrorAction SilentlyContinue
        if ($process) { Stop-Process -Id $id -ErrorAction SilentlyContinue }
        Remove-Item -Path $file.FullName -Force
        Write-DevMessage -Level info -Message "Stopped the node of $($file.Name)."
    }
}

function Invoke-LabSql {
    <#
    .SYNOPSIS
        Runs a query in the catalog database inside the SQL Server container and returns its lines. The password stays in the container.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory)] [string] $Query)

    if ($Query -match '["`$\\]') { throw 'A lab query holds no double quote, backtick, dollar sign, or backslash.' }
    $result = Invoke-DevComposeExec -Service 'sqlserver' -Script "/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P `"`$MSSQL_SA_PASSWORD`" -d catalog -b -W -s '  ' -Q `"SET NOCOUNT ON; $Query`""
    return @($result.Output | Where-Object { $_ -and $_ -notmatch '^-+(\s+-+)*$' })
}

Export-ModuleMember -Function Write-LabObservation, Start-LabStack, Start-LabApi, Wait-LabApi, Stop-LabApi, Invoke-LabSql
