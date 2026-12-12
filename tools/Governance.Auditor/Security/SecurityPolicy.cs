using System.Text.RegularExpressions;
using Governance.Auditor.Common;
using Governance.Auditor.Documents;

namespace Governance.Auditor.Security;

/// <summary>The typed view of <c>governance/policies/security-policy.yaml</c>. The rules read their settings from here, never from code.</summary>
internal sealed record SecurityPolicy
{
    public const string Path = "governance/policies/security-policy.yaml";

    public required int SchemaVersion { get; init; }

    public string? Description { get; init; }

    public required IReadOnlyList<SecretPattern> SecretPatterns { get; init; }

    public required SecretScanPolicy SecretScan { get; init; }

    public required WorkflowPolicy Workflows { get; init; }

    public required LicensePolicy Licenses { get; init; }

    public required CommitIdentityPolicy CommitIdentity { get; init; }

    public required ContainerPolicy Containers { get; init; }

    public static SecurityPolicy Load(RepositoryFiles files)
    {
        var node = YamlDocument.Parse(files.ReadAllText(Path), Path)
            ?? throw new GovernanceException($"{Path}: the policy is empty.");
        var policy = DocumentJson.Deserialize<SecurityPolicy>(node, Path);

        if (policy.SchemaVersion != 1)
        {
            throw new GovernanceException($"{Path}: schema-version {policy.SchemaVersion} is not supported. This tool reads version 1.");
        }

        // Compile every pattern now, so a broken policy fails loudly before any file is scanned.
        foreach (var pattern in policy.SecretPatterns)
        {
            _ = pattern.Compile();
        }

        foreach (var pattern in policy.CommitIdentity.AllowedEmailPatterns)
        {
            _ = SafeRegex.Create(pattern, Path);
        }

        policy.Containers.Validate();
        return policy;
    }
}

internal sealed record SecretPattern
{
    public required string Id { get; init; }

    public required string Description { get; init; }

    public required string Pattern { get; init; }

    public Regex Compile() => SafeRegex.Create(Pattern, $"{SecurityPolicy.Path} pattern '{Id}'");
}

internal sealed record SecretScanPolicy
{
    public IReadOnlyList<string> ExcludePaths { get; init; } = [];
}

internal sealed record WorkflowPolicy
{
    public IReadOnlyList<string> AllowedSecrets { get; init; } = [];

    public IReadOnlyList<WritePermissionException> AllowedWritePermissions { get; init; } = [];

    public IReadOnlyList<PullRequestTargetException> AllowedPullRequestTarget { get; init; } = [];
}

internal sealed record WritePermissionException
{
    public required string Workflow { get; init; }

    public required string Job { get; init; }

    public required string Permission { get; init; }

    public required string Reason { get; init; }
}

internal sealed record PullRequestTargetException
{
    public required string Workflow { get; init; }

    public required string Reason { get; init; }
}

internal sealed record LicensePolicy
{
    public IReadOnlyList<string> DeniedLicensePrefixes { get; init; } = [];

    public IReadOnlyList<string> AllowedLicenseReferences { get; init; } = [];

    public IReadOnlyList<WindowsNativeRuntime> AllowedWindowsNativeRuntimes { get; init; } = [];
}

/// <summary>A native runtime of the Windows host that no shipped artifact contains, named by exact package and version (ADR-0004).</summary>
internal sealed record WindowsNativeRuntime
{
    public required string Id { get; init; }

    public required string Version { get; init; }

    public required string License { get; init; }
}

internal sealed record CommitIdentityPolicy
{
    public required IReadOnlyList<string> AllowedEmailPatterns { get; init; }
}

/// <summary>What the container, manifest, and infrastructure rules read and allow. A rule that finds no file of its kind passes, so the globs here are what make a rule look at a file.</summary>
internal sealed record ContainerPolicy
{
    /// <summary>Globs of the Dockerfiles.</summary>
    public required IReadOnlyList<string> Dockerfiles { get; init; }

    /// <summary>Globs of the Docker Compose files.</summary>
    public required IReadOnlyList<string> ComposeFiles { get; init; }

    /// <summary>Globs of the Kubernetes manifests that Argo CD owns.</summary>
    public required IReadOnlyList<string> Manifests { get; init; }

    /// <summary>Globs of the Terraform files, variable files included.</summary>
    public required IReadOnlyList<string> Terraform { get; init; }

    /// <summary>Globs of the directories that are Terraform stacks, which each need a committed provider lock file.</summary>
    public required IReadOnlyList<string> TerraformStacks { get; init; }

    /// <summary>Regular expressions for a name that holds a secret, matched without regard to case against the name of a variable, an argument, or an attribute.</summary>
    public required IReadOnlyList<string> SecretNames { get; init; }

    public IReadOnlyList<RootUserException> AllowedRootUsers { get; init; } = [];

    public IReadOnlyList<HostMountException> AllowedHostMounts { get; init; } = [];

    internal void Validate()
    {
        foreach (var name in SecretNames)
        {
            _ = SafeRegex.Create(name, $"{SecurityPolicy.Path} secret name '{name}'");
        }

        if (AllowedRootUsers.Any(entry => string.IsNullOrWhiteSpace(entry.Reason)) || AllowedHostMounts.Any(entry => string.IsNullOrWhiteSpace(entry.Reason)))
        {
            throw new GovernanceException($"{SecurityPolicy.Path}: every exception in 'containers' needs a reason.");
        }
    }
}

/// <summary>A Dockerfile that need not set a non-root user, with the reason. It is for an image that no environment runs as a service.</summary>
internal sealed record RootUserException
{
    public required string Path { get; init; }

    public required string Reason { get; init; }
}

/// <summary>A bind mount of a host path that a service may keep, with the reason. It names the file, the service, and the source exactly.</summary>
internal sealed record HostMountException
{
    public required string Path { get; init; }

    public required string Service { get; init; }

    public required string Source { get; init; }

    public required string Reason { get; init; }
}

internal static class SafeRegex
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public static Regex Create(string pattern, string source)
    {
        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant, Timeout);
        }
        catch (ArgumentException exception)
        {
            throw new GovernanceException($"{source}: the regular expression is not valid. {exception.Message}", exception);
        }
    }
}
