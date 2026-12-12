using System.Text.RegularExpressions;
using Governance.Auditor.Common;

namespace Governance.Auditor.Security;

/// <summary>
/// Terraform runs the same code on every machine (plan section 9, and the Terraform rules of the repository): a stack sets <c>required_version</c>
/// and commits its provider lock file, every provider and every registry module has a version constraint that cannot drift to a new major version, and
/// a module from Git names a commit or a version tag. A module in the repository, named by a relative path, needs none.
/// </summary>
internal sealed partial class TerraformPinningRule : SyncSecurityRule
{
    [GeneratedRegex(@"^[0-9a-f]{40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommitPattern();

    [GeneratedRegex(@"^v?\d+\.\d+(?:\.\d+)?(?:[-+][0-9A-Za-z.+-]*)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VersionTagPattern();

    [GeneratedRegex(@"[?&]ref=(?<ref>[^&""]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RefPattern();

    public override string Id => "terraform-pinning";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];
        var sources = context.TerraformFiles.Where(file => file.Path.EndsWith(".tf", StringComparison.Ordinal) && file.ParseError is null).ToList();

        foreach (var file in sources)
        {
            foreach (var providers in file.AllBlocks.Where(block => block.Type == "terraform").SelectMany(block => block.Blocks).Where(block => block.Type == "required_providers"))
            {
                CheckProviders(file, providers, findings);
            }

            foreach (var module in file.Blocks.Where(block => block.Type == "module"))
            {
                CheckModule(file, module, findings);
            }
        }

        foreach (var directory in sources.GroupBy(file => file.Path[..Math.Max(file.Path.LastIndexOf('/'), 0)], StringComparer.Ordinal).Where(group => Glob.IsMatchAny(context.Policy.Containers.TerraformStacks, group.Key)))
        {
            if (!directory.Any(file => file.Blocks.Any(block => block.Type == "terraform" && block.Attribute("required_version") is not null)))
            {
                findings.Add(Finding.Error(Id, $"The stack '{directory.Key}' sets no 'required_version' in a terraform block, so any Terraform version could run it.", directory.First().Path));
            }

            if (!context.Files.FileExists($"{directory.Key}/.terraform.lock.hcl"))
            {
                findings.Add(Finding.Error(Id, $"The stack '{directory.Key}' has no committed '.terraform.lock.hcl', so a new provider build could change what runs. Run 'terraform init' and commit the lock file.", directory.First().Path));
            }
        }

        return findings;
    }

    private void CheckProviders(HclFile file, HclBlock providers, List<Finding> findings)
    {
        foreach (var attribute in providers.Attributes)
        {
            var provider = providers.Blocks.FirstOrDefault(block => block.Type == attribute.Name);
            var constraint = provider is null ? attribute.Literal : provider.Attribute("version")?.Literal;

            if (constraint is null)
            {
                findings.Add(Finding.Error(Id, $"The provider '{attribute.Name}' has no version constraint. Add 'version = \"~> X.Y\"' to its required_providers entry.", file.Path, attribute.Line));
            }
            else if (!IsPinned(constraint))
            {
                findings.Add(Finding.Error(Id, $"The provider '{attribute.Name}' has the open constraint '{constraint}', which allows a new major version. Use '~>' or an exact version.", file.Path, attribute.Line));
            }
        }
    }

    private void CheckModule(HclFile file, HclBlock module, List<Finding> findings)
    {
        var name = module.Labels.Count > 0 ? module.Labels[0] : "(unnamed)";
        var source = module.Attribute("source")?.Literal;

        if (source is null || source.StartsWith("./", StringComparison.Ordinal) || source.StartsWith("../", StringComparison.Ordinal))
        {
            return;
        }

        if (source.StartsWith("git::", StringComparison.Ordinal) || source.Contains("github.com", StringComparison.Ordinal) || source.StartsWith("http", StringComparison.Ordinal))
        {
            var reference = RefPattern().Match(source) is { Success: true } match ? match.Groups["ref"].Value : null;

            if (reference is null || !(CommitPattern().IsMatch(reference) || VersionTagPattern().IsMatch(reference)))
            {
                findings.Add(Finding.Error(Id, $"The module '{name}' comes from Git without a commit or a version tag. Add '?ref=<commit SHA or vX.Y.Z>' to its source.", file.Path, module.Line));
            }

            return;
        }

        var version = module.Attribute("version")?.Literal;

        if (version is null)
        {
            findings.Add(Finding.Error(Id, $"The registry module '{name}' has no version constraint. Add 'version = \"~> X.Y\"'.", file.Path, module.Line));
        }
        else if (!IsPinned(version))
        {
            findings.Add(Finding.Error(Id, $"The registry module '{name}' has the open constraint '{version}', which allows a new major version. Use '~>' or an exact version.", file.Path, module.Line));
        }
    }

    /// <summary>True when a constraint has an upper bound: an exact version, <c>~&gt;</c>, or a clause with <c>&lt;</c>. A constraint of <c>&gt;=</c> alone lets a new major version in.</summary>
    private static bool IsPinned(string constraint) =>
        constraint.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(clause => clause.StartsWith("~>", StringComparison.Ordinal)
                || clause.StartsWith('=')
                || clause.StartsWith('<')
                || char.IsAsciiDigit(clause[0]));
}
