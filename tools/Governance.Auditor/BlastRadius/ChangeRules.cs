using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Governance.Auditor.Common;
using Governance.Auditor.Documents;

namespace Governance.Auditor.BlastRadius;

/// <summary>What the rules that read the content of a change found: findings to print, and the flags, documents, and reviews that the change therefore needs.</summary>
internal sealed record ContentOutcome(IReadOnlyList<Finding> Findings, IReadOnlyList<string> Flags, IReadOnlyList<string> Docs, IReadOnlyList<string> Reviews)
{
    public static ContentOutcome None { get; } = new([], [], [], []);
}

/// <summary>The change that the rules judge: its paths, and a way to read its files at both ends.</summary>
internal sealed record ChangeInput(BlastRadiusMap Map, IReadOnlyList<string> Paths, ChangeContent Content);

/// <summary>A rule of the blast-radius evaluator that reads the content of a change. A rule has a stable ID, so a finding, a test, or a skill can name it.</summary>
internal interface IChangeRule
{
    string Id { get; }

    Task<ContentOutcome> EvaluateAsync(ChangeInput input, CancellationToken cancellationToken);
}

internal static class ChangeRules
{
    public static IReadOnlyList<IChangeRule> All { get; } = [new DestructiveMigrationRule(), new ContractBreakingRule()];

    public static async Task<ContentOutcome> EvaluateAsync(ChangeInput input, CancellationToken cancellationToken)
    {
        List<ContentOutcome> outcomes = [];

        foreach (var rule in All)
        {
            outcomes.Add(await rule.EvaluateAsync(input, cancellationToken));
        }

        return new ContentOutcome(
            [.. outcomes.SelectMany(outcome => outcome.Findings)],
            [.. outcomes.SelectMany(outcome => outcome.Flags).Distinct(StringComparer.Ordinal)],
            [.. outcomes.SelectMany(outcome => outcome.Docs).Distinct(StringComparer.Ordinal)],
            [.. outcomes.SelectMany(outcome => outcome.Reviews).Distinct(StringComparer.Ordinal)]);
    }
}

/// <summary>
/// A migration that removes or narrows what the previous release still uses breaks the rule that every schema stays compatible with the previous release (plan section 8.10,
/// REQ-DATA-008). The rule reads the <c>Up</c> method of every migration that the change adds or changes, and finds a dropped or renamed table or column, a column
/// that is narrowed, a column that is added as NOT NULL without a default, and raw SQL that does the same or that it cannot judge. A destructive change takes two
/// releases, so the change must also hold an ADR or a runbook entry that names the migration. An operation that the base of the change already had is not reported again.
/// </summary>
internal sealed partial class DestructiveMigrationRule : IChangeRule
{
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WhitespacePattern();

    public string Id => "destructive-migration";

    public async Task<ContentOutcome> EvaluateAsync(ChangeInput input, CancellationToken cancellationToken)
    {
        var policy = input.Map.ContentRules.Migrations;
        List<Finding> findings = [];

        foreach (var path in input.Paths.Where(path => Glob.IsMatchAny(policy.Paths, path) && !Glob.IsMatchAny(policy.Exclude, path)))
        {
            if (await input.Content.ReadHeadAsync(path, cancellationToken) is not { } head)
            {
                continue;
            }

            var issues = Judge(head, policy);

            if (input.Content.HasBase && issues.Count > 0 && await input.Content.ReadBaseAsync(path, cancellationToken) is { } before)
            {
                var known = Judge(before, policy).Select(issue => issue.Description).ToHashSet(StringComparer.Ordinal);
                issues = [.. issues.Where(issue => !known.Contains(issue.Description))];
            }

            if (issues.Count == 0)
            {
                continue;
            }

            var evidence = await FindEvidenceAsync(input, policy, path, cancellationToken);
            var id = System.IO.Path.GetFileNameWithoutExtension(path);

            foreach (var issue in issues)
            {
                findings.Add(evidence is null
                    ? Finding.Error(Id, $"The migration {issue.Description}. The previous release may still use what it removes or narrows, so this is a contract step of the expand and contract policy (plan section 8.10). Record the step in an ADR or a runbook entry that names '{id}', and ask for the label migration:contract-phase and for code owner review.", path, issue.Line)
                    : Finding.Warning(Id, $"The migration {issue.Description}. The previous release may still use what it removes or narrows, so this is a contract step. The change records it in {evidence}. It still needs the label migration:contract-phase and code owner review.", path, issue.Line));
            }
        }

        return findings.Count == 0
            ? ContentOutcome.None
            : new ContentOutcome(findings, [policy.Flag], policy.Docs, policy.Reviews);
    }

    /// <summary>An ADR or a runbook file of the change that names the migration by its ID or by its class, so touching an unrelated page does not count.</summary>
    private static async Task<string?> FindEvidenceAsync(ChangeInput input, MigrationRulePolicy policy, string migrationPath, CancellationToken cancellationToken)
    {
        var id = System.IO.Path.GetFileNameWithoutExtension(migrationPath);
        var underscore = id.IndexOf('_', StringComparison.Ordinal);
        var name = underscore >= 0 ? id[(underscore + 1)..] : id;

        foreach (var path in input.Paths.Where(path => Glob.IsMatchAny(policy.EvidencePaths, path)))
        {
            if (await input.Content.ReadHeadAsync(path, cancellationToken) is { } text && (text.Contains(id, StringComparison.Ordinal) || text.Contains(name, StringComparison.Ordinal)))
            {
                return path;
            }
        }

        return null;
    }

    private static List<MigrationIssue> Judge(string source, MigrationRulePolicy policy)
    {
        List<MigrationIssue> issues = [];

        if (MigrationReader.UpCalls(source) is not { } calls)
        {
            return issues;
        }

        var created = calls.Where(call => call.Operation == "CreateTable").Select(call => call.Literal("name", 0)).OfType<string>().ToHashSet(StringComparer.Ordinal);

        foreach (var call in calls)
        {
            var table = call.Literal("table", 1);
            var column = $"the column {Quote(call.Literal("name", 0))}{(table is null ? string.Empty : $" of the table {Quote(table)}")}";

            if (policy.DropOperations.Contains(call.Operation, StringComparer.Ordinal))
            {
                var kind = call.Operation.StartsWith("Drop", StringComparison.Ordinal) ? call.Operation[4..].ToLowerInvariant() : "item";
                issues.Add(new MigrationIssue(call.Line, $"drops {(kind == "column" ? column : $"the {kind} {Quote(call.Literal("name", 0))}")}"));
            }
            else if (policy.RenameOperations.Contains(call.Operation, StringComparer.Ordinal))
            {
                var kind = call.Operation.StartsWith("Rename", StringComparison.Ordinal) ? call.Operation[6..].ToLowerInvariant() : "item";
                issues.Add(new MigrationIssue(call.Line, $"renames {(kind == "column" ? column : $"the {kind} {Quote(call.Literal("name", 0))}")} to {Quote(call.Literal("newName"))}"));
            }
            else if (policy.AlterOperations.Contains(call.Operation, StringComparer.Ordinal))
            {
                issues.AddRange(Narrowing(call, column).Select(reason => new MigrationIssue(call.Line, reason)));
            }
            else if (policy.AddOperations.Contains(call.Operation, StringComparer.Ordinal) && !(table is not null && created.Contains(table)))
            {
                if (call.Arguments.Count(argument => argument.Name is null) > 2)
                {
                    issues.Add(new MigrationIssue(call.Line, $"adds {column} with positional arguments, so the auditor cannot tell whether it has a default"));
                }
                else if (call.Flag("nullable") != true && !call.Has("defaultValue") && !call.Has("defaultValueSql") && !call.Has("computedColumnSql") && call.Flag("rowVersion") != true)
                {
                    issues.Add(new MigrationIssue(call.Line, $"adds {column} as NOT NULL without a default"));
                }
            }
            else if (call.Operation == "Sql")
            {
                var text = string.Join(' ', call.Arguments.Select(argument => argument.Text));

                foreach (var pattern in policy.SqlPatterns)
                {
                    if (Regex.Match(text, pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)) is { Success: true } match)
                    {
                        issues.Add(new MigrationIssue(call.Line, $"runs raw SQL with '{WhitespacePattern().Replace(match.Value, " ")}', which the auditor cannot judge"));
                    }
                }
            }
        }

        return [.. issues.DistinctBy(issue => issue.Description)];
    }

    /// <summary>The ways in which an alter of a column keeps fewer values than the column held before.</summary>
    private static IEnumerable<string> Narrowing(MigrationCall call, string column)
    {
        if (call.Arguments.Count(argument => argument.Name is null) > 2)
        {
            yield return $"alters {column} with positional arguments, so the auditor cannot tell whether it narrows";
            yield break;
        }

        if (call.Flag("nullable") == false && call.Flag("oldNullable") == true)
        {
            yield return $"changes {column} from nullable to NOT NULL";
        }

        var (type, oldType) = (call.Literal("type"), call.Literal("oldType"));

        if (type is not null && oldType is null)
        {
            yield return $"changes the type of {column} without stating the old type, so the auditor cannot tell whether it narrows";
        }
        else if (type is not null && oldType is not null && !SqlTypes.Widens(oldType, type))
        {
            yield return $"changes the type of {column} from {oldType} to {type}, which can lose values";
        }
        else if (type is null && oldType is null && call.TypeArgument is { } clr && call.ClrType("oldClrType") is { } oldClr && !string.Equals(clr, oldClr, StringComparison.Ordinal) && !SqlTypes.ClrWidens(oldClr, clr))
        {
            yield return $"changes the CLR type of {column} from {oldClr} to {clr}, which can lose values";
        }

        foreach (var (name, oldName) in new[] { ("maxLength", "oldMaxLength"), ("precision", "oldPrecision"), ("scale", "oldScale") })
        {
            if (call.Number(name) is { } current && call.Number(oldName) is { } previous && current < previous)
            {
                yield return $"shortens the {name} of {column} from {previous} to {current}";
            }
        }

        if (call.Flag("unicode") == false && call.Flag("oldUnicode") == true)
        {
            yield return $"drops Unicode from {column}";
        }
    }

    private static string Quote(string? name) => name is null ? "'(unknown)'" : $"'{name}'";

    private sealed record MigrationIssue(int Line, string Description);
}

/// <summary>
/// A change to an authored OpenAPI contract asks for the contract lint, the conformance job, the contract tests, and the contract pages, and a possible breaking change is flagged
/// (<see cref="OpenApiChanges"/>). The flag is a warning and not a failure, because the contract may change before the first release, and oasdiff in the conformance job decides.
/// </summary>
internal sealed class ContractBreakingRule : IChangeRule
{
    public string Id => "contract-breaking";

    public async Task<ContentOutcome> EvaluateAsync(ChangeInput input, CancellationToken cancellationToken)
    {
        var policy = input.Map.ContentRules.Contracts;
        List<Finding> findings = [];
        var breaking = false;

        foreach (var path in input.Paths.Where(path => Glob.IsMatchAny(policy.Paths, path)))
        {
            var head = await input.Content.ReadHeadAsync(path, cancellationToken);

            if (head is null)
            {
                findings.Add(Finding.Warning(Id, "The contract was removed, so every caller of it breaks. Record the decision in an ADR.", path));
                breaking = true;
                continue;
            }

            if (!input.Content.HasBase)
            {
                findings.Add(Finding.Note(Id, "The change has no base to compare with, so a breaking change is not looked for. Pass --base.", path));
                continue;
            }

            if (await input.Content.ReadBaseAsync(path, cancellationToken) is not { } before || string.Equals(before, head, StringComparison.Ordinal))
            {
                continue;
            }

            if (!TryRead(before, head, path, findings, out var oldDocument, out var newDocument))
            {
                continue;
            }

            foreach (var change in OpenApiChanges.Breaking(oldDocument, newDocument))
            {
                findings.Add(Finding.Warning(Id, $"A possible breaking change: {change}. oasdiff in the conformance job is the authority, and a deliberate break needs an ADR.", path));
                breaking = true;
            }
        }

        return new ContentOutcome(findings, breaking ? [policy.Flag] : [], breaking ? policy.Docs : [], breaking ? policy.Reviews : []);
    }

    private bool TryRead(string before, string head, string path, List<Finding> findings, out JsonObject oldDocument, out JsonObject newDocument)
    {
        oldDocument = [];
        newDocument = [];

        try
        {
            if (YamlDocument.Parse(before, $"{path} at the base") is JsonObject oldRoot && YamlDocument.Parse(head, path) is JsonObject newRoot)
            {
                (oldDocument, newDocument) = (oldRoot, newRoot);
                return true;
            }

            findings.Add(Finding.Error(Id, "The contract is not a YAML mapping, so a breaking change cannot be looked for.", path));
        }
        catch (GovernanceException exception)
        {
            findings.Add(Finding.Error(Id, exception.Message, path));
        }

        return false;
    }
}
