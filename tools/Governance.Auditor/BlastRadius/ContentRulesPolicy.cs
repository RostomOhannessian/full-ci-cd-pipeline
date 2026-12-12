namespace Governance.Auditor.BlastRadius;

/// <summary>What the rules that read the content of a change look at and what they ask for. The list of what counts as destructive is data here, and the judgment of a narrowing alter is code.</summary>
internal sealed record ContentRulesPolicy
{
    public required MigrationRulePolicy Migrations { get; init; }

    public required ContractRulePolicy Contracts { get; init; }

    /// <summary>What is wrong with the section itself: a pattern that is not valid, and a list that is empty. The names that it uses are checked against the catalogs by the map.</summary>
    internal IEnumerable<string> Problems()
    {
        foreach (var pattern in Migrations.SqlPatterns)
        {
            string? problem = null;

            try
            {
                _ = new System.Text.RegularExpressions.Regex(pattern, System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException exception)
            {
                problem = $"content-rules.migrations: the pattern '{pattern}' is not valid. {exception.Message}";
            }

            if (problem is not null)
            {
                yield return problem;
            }
        }

        if (Migrations.Paths.Count == 0 || Migrations.EvidencePaths.Count == 0 || Contracts.Paths.Count == 0)
        {
            yield return "content-rules lists no paths for the migrations, their evidence, or the contracts.";
        }
    }
}

/// <summary>The destructive-migration rule: which migration files it reads, which operations are destructive, and what evidence a change must hold.</summary>
internal sealed record MigrationRulePolicy
{
    /// <summary>Globs of the migration files.</summary>
    public required IReadOnlyList<string> Paths { get; init; }

    /// <summary>Globs of files in those folders that are not migrations, such as the designer and the model snapshot.</summary>
    public IReadOnlyList<string> Exclude { get; init; } = [];

    /// <summary>Operations of the migration builder that remove a table or a column. Each is named <c>Drop</c> and the kind.</summary>
    public required IReadOnlyList<string> DropOperations { get; init; }

    /// <summary>Operations that rename a table or a column. Each is named <c>Rename</c> and the kind.</summary>
    public required IReadOnlyList<string> RenameOperations { get; init; }

    /// <summary>Operations that change a column in place, which are destructive when the change narrows it.</summary>
    public required IReadOnlyList<string> AlterOperations { get; init; }

    /// <summary>Operations that add a column, which are destructive when the column is not nullable and has no default.</summary>
    public required IReadOnlyList<string> AddOperations { get; init; }

    /// <summary>Regular expressions for raw SQL that is destructive or that cannot be judged.</summary>
    public required IReadOnlyList<string> SqlPatterns { get; init; }

    /// <summary>Globs of the files that can hold the record of a contract step. One of them must name the migration.</summary>
    public required IReadOnlyList<string> EvidencePaths { get; init; }

    public required string Flag { get; init; }

    public IReadOnlyList<string> Reviews { get; init; } = [];

    public IReadOnlyList<string> Docs { get; init; } = [];
}

/// <summary>The contract rule: which files are authored OpenAPI contracts, and what a possible breaking change asks for.</summary>
internal sealed record ContractRulePolicy
{
    public required IReadOnlyList<string> Paths { get; init; }

    public required string Flag { get; init; }

    public IReadOnlyList<string> Reviews { get; init; } = [];

    public IReadOnlyList<string> Docs { get; init; } = [];
}
