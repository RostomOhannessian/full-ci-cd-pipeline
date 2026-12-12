#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 2: breaks a layer rule of the architecture on purpose and watches the architecture tests name it.
.DESCRIPTION
    "dev lab 2 setup", "dev lab 2 run", and "dev lab 2 cleanup" run this script. The lab page (docs/labs/walk-the-boundaries.md) includes the regions below. The lab needs no stack, only the .NET SDK
    that global.json pins. It edits one project file of the working tree, and cleanup restores it with Git.
.PARAMETER Action
    setup restores and builds the architecture tests. run runs them, breaks the rule, and runs them again. cleanup restores the project file that run changed.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateSet('setup', 'run', 'cleanup')] [string] $Action
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path -Path (Join-Path $PSScriptRoot '..' '..' '..')).ProviderPath
Import-Module (Join-Path $root 'scripts' 'modules' 'Dev.Common.psm1')

# The lab prints observations as text for a reader, so it writes to the host on purpose.
function Write-Observation {
    [Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingWriteHost', '', Justification = 'A lab prints what the learner should observe.')]
    param([string] $Text)
    Write-Host "  observe: $Text"
}

$project = 'src/Catalog.Contracts/Catalog.Contracts.csproj'

switch ($Action) {
    'setup' {
        # <setup>
        Write-DevMessage -Level info -Message 'Step 1: restore the tools and the packages, and build the architecture tests.'
        $code = Invoke-DevNativeLive -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('tool', 'restore')
        if ($code -eq 0) { $code = Invoke-DevNativeLive -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('build', 'tests/Catalog.Architecture.Tests', '--configuration', 'Release') }
        # </setup>
        exit $code
    }
    'run' {
        # <green>
        Write-DevMessage -Level info -Message 'Step 2: run the architecture tests on the code as it is.'
        $green = Invoke-DevNative -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('test', '--project', 'tests/Catalog.Architecture.Tests', '--configuration', 'Release', '--no-build')
        Write-Observation "exit code $($green.ExitCode)"
        Write-Observation ($green.Output | Select-String -Pattern 'Passed!|Failed!|total:|succeeded:|failed:' | Select-Object -First 4 | ForEach-Object { $_.Line.Trim() } | Join-String -Separator ' | ')
        # </green>

        # <break>
        Write-DevMessage -Level info -Message 'Step 3: break the rule. Catalog.Contracts must depend on nothing, and you give it a reference to the domain.'
        $text = Get-Content -Path (Join-Path $root $project) -Raw
        $broken = $text -replace '</Project>\s*$', "  <ItemGroup>`n    <ProjectReference Include=`"..\Catalog.Domain\Catalog.Domain.csproj`" />`n  </ItemGroup>`n</Project>`n"
        Set-Content -Path (Join-Path $root $project) -Value $broken -NoNewline
        # </break>

        # <red>
        Write-DevMessage -Level info -Message 'Step 4: run the tests again. The build fails nowhere, because the reference is legal C#. The test names the rule.'
        $red = Invoke-DevNative -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('test', '--project', 'tests/Catalog.Architecture.Tests', '--configuration', 'Release')
        Write-Observation "exit code $($red.ExitCode)"
        foreach ($line in ($red.Output | Select-String -Pattern 'failed |Every_production_project|Catalog.Contracts' | Select-Object -First 6)) { Write-Observation $line.Line.Trim() }
        # </red>
        exit 0
    }
    'cleanup' {
        # <cleanup>
        Write-DevMessage -Level info -Message 'Cleanup: restore the project file and its lock file with Git.'
        $code = Invoke-DevNativeLive -FilePath 'git' -WorkingDirectory $root -ArgumentList @('checkout', '--', 'src/Catalog.Contracts')
        # </cleanup>
        exit $code
    }
}
