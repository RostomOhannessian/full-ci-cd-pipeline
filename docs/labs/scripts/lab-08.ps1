#Requires -Version 7.4
<#
.SYNOPSIS
    Lab 8: adds a destructive migration on a scratch branch and watches the blast-radius evaluator flag it.
.DESCRIPTION
    "dev lab 8 setup", "dev lab 8 run", and "dev lab 8 cleanup" run this script. The lab page (docs/labs/flag-a-destructive-migration.md) includes the regions below. The lab needs no stack, only Git and
    the .NET SDK that global.json pins. It works on a scratch branch named lab-8-destructive-migration, makes two commits on it, and cleanup deletes the branch and switches back. The migration is a file
    that the evaluator reads and nothing applies, so no database is involved.
.PARAMETER Action
    setup checks that the working tree is clean and builds the governance tool. run makes the commits and runs the evaluator after each one. cleanup removes the scratch branch.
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

$branch = 'lab-8-destructive-migration'
$migration = 'src/Catalog.Infrastructure/Persistence/Migrations/20261201150000_DropProductNotes.cs'
$adr = 'docs/adr/0999-lab-drop-product-notes.md'
# A commit of the lab uses an identity of its own, so the lab never depends on the Git identity of the machine, and its commits never leave it.
$identity = @('-c', 'user.name=Lab 8', '-c', 'user.email=lab8@users.noreply.github.com')

function Invoke-LabEvaluator {
    param([Parameter(Mandatory)] [string] $Base)

    $result = Invoke-DevNative -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('run', '--project', 'tools/Governance.Auditor', '--configuration', 'Release', '--no-build', '--', 'blast-radius', '--base', $Base, '--head', 'HEAD')
    Write-Observation "exit code $($result.ExitCode)"
    foreach ($line in ($result.Output | Select-String -Pattern '^(error|warning) \[|flags|reviews|label|code owner' | Select-Object -First 8)) { Write-Observation $line.Line.Trim() }
}

switch ($Action) {
    'setup' {
        # <setup>
        Write-DevMessage -Level info -Message 'Step 1: check that no tracked file has a change, and build the governance tool.'
        $dirty = Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('status', '--porcelain', '--untracked-files=no')
        if (@($dirty.Output | Where-Object { $_ }).Count -gt 0) { Write-DevMessage -Level fail -Message 'The working tree has changes. Commit or stash them first, because the lab switches branches.'; exit 1 }
        $code = Invoke-DevNativeLive -FilePath 'dotnet' -WorkingDirectory $root -ArgumentList @('build', 'tools/Governance.Auditor', '--configuration', 'Release')
        # </setup>
        exit $code
    }
    'run' {
        # <branch>
        Write-DevMessage -Level info -Message 'Step 2: remember where you are, and start a scratch branch.'
        $base = (Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('rev-parse', 'HEAD')).Output | Select-Object -First 1
        Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('switch', '--create', $branch) | Out-Null
        Write-Observation "base commit $($base.Substring(0, 7)), branch $branch"
        # </branch>

        # <migration>
        Write-DevMessage -Level info -Message 'Step 3: add a migration whose Up method drops a column, and commit it.'
        $source = @'
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Catalog.Infrastructure.Persistence.Migrations
{
    /// <summary>A lab migration. It removes the description of every product.</summary>
    public partial class DropProductNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Description",
                schema: "catalog",
                table: "Products");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
'@
        Set-Content -Path (Join-Path $root $migration) -Value $source
        Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('add', '--', $migration) | Out-Null
        Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList ($identity + @('commit', '--message', 'lab: drop the description of every product')) | Out-Null
        # </migration>

        # <flag>
        Write-DevMessage -Level info -Message 'Step 4: ask the evaluator about the change since the base commit. It reads the Up method of the new migration.'
        Invoke-LabEvaluator -Base $base
        # </flag>

        # <decide>
        Write-DevMessage -Level info -Message 'Step 5: record the decision in an ADR that names the migration, commit it, and ask again.'
        $record = "---`ntitle: `"Lab: drop the description of every product`"`ndescription: `"A scratch record for lab 8.`"`nstatus: proposed`ndate: 2026-12-01`ndecision-makers: [`"lab`"]`n---`n`n# Lab: drop the description of every product`n`nThe migration 20261201150000_DropProductNotes removes a column. The contract phase of the change is the decision of this record.`n"
        Set-Content -Path (Join-Path $root $adr) -Value $record
        Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('add', '--', $adr) | Out-Null
        Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList ($identity + @('commit', '--message', 'lab: record the decision')) | Out-Null
        Invoke-LabEvaluator -Base $base
        # </decide>
        exit 0
    }
    'cleanup' {
        # <cleanup>
        Write-DevMessage -Level info -Message 'Cleanup: switch back to the branch that you started on, and delete the scratch branch.'
        $previous = (Invoke-DevNative -FilePath 'git' -WorkingDirectory $root -ArgumentList @('rev-parse', '--abbrev-ref', '@{-1}')).Output | Select-Object -First 1
        $code = Invoke-DevNativeLive -FilePath 'git' -WorkingDirectory $root -ArgumentList @('switch', $previous)
        if ($code -eq 0) { $code = Invoke-DevNativeLive -FilePath 'git' -WorkingDirectory $root -ArgumentList @('branch', '--delete', '--force', $branch) }
        # </cleanup>
        exit $code
    }
}
