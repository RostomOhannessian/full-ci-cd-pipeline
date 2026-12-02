using Governance.Auditor.BlastRadius;
using Governance.Auditor.Tests.Support;
using Xunit;

namespace Governance.Auditor.Tests;

/// <summary>The destructive-migration rule of the blast-radius evaluator: what it flags, what it lets through, and what evidence it asks for (plan section 8.10, REQ-DATA-008).</summary>
public sealed class DestructiveMigrationTests
{
    private const string MigrationPath = "src/Catalog.Infrastructure/Persistence/Migrations/20261201120000_DropNotes.cs";

    private const string RealMigrations = "src/Catalog.Infrastructure/Persistence/Migrations/";

    private static string Migration(string up) => ContainerSamples.Text($$"""
        using Microsoft.EntityFrameworkCore.Migrations;

        #nullable disable

        namespace Catalog.Infrastructure.Persistence.Migrations
        {
            /// <summary>A sample. The text migrationBuilder.DropTable(name: "Commented") in this comment is not a call.</summary>
            public partial class DropNotes : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
        {{up}}
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Gone", schema: "catalog");
                    migrationBuilder.DropColumn(name: "Notes", schema: "catalog", table: "Products");
                }
            }
        }
        """);

    private static async Task<CliResult> RunAsync(string up, params (string Path, string Text)[] documents)
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path).Add(MigrationPath, Migration(up));

        foreach (var (path, text) in documents)
        {
            repository.Add(path, text);
        }

        return await CliRunner.RunAsync(repository, ["blast-radius", "--path", MigrationPath, .. documents.SelectMany(document => new[] { "--path", document.Path })]);
    }

    [Theory]
    [Trait("Requirement", "REQ-DATA-008")]
    [InlineData("migrationBuilder.DropTable(name: \"Products\", schema: \"catalog\");", "drops the table 'Products'")]
    [InlineData("migrationBuilder.DropColumn(name: \"Notes\", schema: \"catalog\", table: \"Products\");", "drops the column 'Notes' of the table 'Products'")]
    [InlineData("migrationBuilder.DropColumn(\"Notes\", \"Products\");", "drops the column 'Notes' of the table 'Products'")]
    [InlineData("migrationBuilder.RenameColumn(name: \"Name\", schema: \"catalog\", table: \"Products\", newName: \"Title\");", "renames the column 'Name' of the table 'Products' to 'Title'")]
    [InlineData("migrationBuilder.RenameTable(name: \"Products\", schema: \"catalog\", newName: \"Items\");", "renames the table 'Products' to 'Items'")]
    public async Task A_migration_that_drops_or_renames_a_table_or_a_column_is_a_contract_step_and_fails_without_evidence(string statement, string expected)
    {
        var result = await RunAsync(statement);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains($"error [destructive-migration] {MigrationPath}:", result.Output, StringComparison.Ordinal);
        Assert.Contains($"The migration {expected}", result.Output, StringComparison.Ordinal);
        Assert.Contains("expand and contract policy (plan section 8.10)", result.Output, StringComparison.Ordinal);
        Assert.Contains("names '20261201120000_DropNotes'", result.Output, StringComparison.Ordinal);
        Assert.Contains("flags:   migration, migration-destructive", result.Output, StringComparison.Ordinal);
        Assert.Contains("migration-contract-phase", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-DATA-008")]
    [InlineData("type: \"nvarchar(256)\",\n maxLength: 256,\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"nvarchar(512)\",\n oldMaxLength: 512", "from nvarchar(512) to nvarchar(256), which can lose values")]
    [InlineData("type: \"nvarchar(64)\",\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"nvarchar(max)\"", "from nvarchar(max) to nvarchar(64), which can lose values")]
    [InlineData("type: \"int\",\n nullable: false,\n oldClrType: typeof(long),\n oldType: \"bigint\"", "from bigint to int, which can lose values")]
    [InlineData("type: \"varchar(64)\",\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"nvarchar(64)\"", "from nvarchar(64) to varchar(64), which can lose values")]
    [InlineData("type: \"decimal(10,2)\",\n nullable: false,\n oldClrType: typeof(decimal),\n oldType: \"decimal(18,4)\"", "from decimal(18,4) to decimal(10,2), which can lose values")]
    [InlineData("maxLength: 64,\n nullable: false,\n oldClrType: typeof(string),\n oldMaxLength: 128", "shortens the maxLength of the column 'Notes' of the table 'Products' from 128 to 64")]
    [InlineData("precision: 10,\n nullable: false,\n oldClrType: typeof(decimal),\n oldPrecision: 18", "shortens the precision of the column 'Notes' of the table 'Products' from 18 to 10")]
    [InlineData("nullable: false,\n oldClrType: typeof(string),\n oldNullable: true", "from nullable to NOT NULL")]
    [InlineData("unicode: false,\n nullable: false,\n oldClrType: typeof(string),\n oldUnicode: true", "drops Unicode from the column 'Notes'")]
    [InlineData("type: \"nvarchar(64)\",\n nullable: false,\n oldClrType: typeof(string)", "without stating the old type, so the auditor cannot tell whether it narrows")]
    public async Task An_alter_that_narrows_a_column_is_a_contract_step(string arguments, string expected)
    {
        var result = await RunAsync($"migrationBuilder.AlterColumn<string>(name: \"Notes\", schema: \"catalog\", table: \"Products\", {arguments});");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(expected, result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-DATA-008")]
    [InlineData("type: \"nvarchar(512)\",\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"nvarchar(256)\"")]
    [InlineData("type: \"nvarchar(256)\",\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"varchar(256)\"")]
    [InlineData("type: \"nvarchar(max)\",\n nullable: false,\n oldClrType: typeof(string),\n oldType: \"nvarchar(256)\"")]
    [InlineData("type: \"bigint\",\n nullable: false,\n oldClrType: typeof(int),\n oldType: \"int\"")]
    [InlineData("type: \"decimal(18,4)\",\n nullable: false,\n oldClrType: typeof(decimal),\n oldType: \"decimal(10,2)\"")]
    [InlineData("type: \"nvarchar(256)\",\n nullable: false,\n collation: \"Latin1_General_100_BIN2\",\n oldClrType: typeof(string),\n oldType: \"nvarchar(256)\"")]
    [InlineData("nullable: true,\n oldClrType: typeof(string),\n oldNullable: false")]
    [InlineData("maxLength: 256,\n nullable: false,\n oldClrType: typeof(string),\n oldMaxLength: 128")]
    public async Task An_alter_that_widens_or_only_changes_the_collation_is_an_expand_step_and_passes(string arguments)
    {
        var result = await RunAsync($"migrationBuilder.AlterColumn<string>(name: \"Notes\", schema: \"catalog\", table: \"Products\", {arguments});");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("destructive-migration", result.Output, StringComparison.Ordinal);
        Assert.Contains("flags:   migration", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_new_column_that_is_not_null_and_has_no_default_is_a_contract_step_but_a_nullable_one_or_one_with_a_default_is_not()
    {
        var notNull = await RunAsync("migrationBuilder.AddColumn<string>(name: \"Sku\", schema: \"catalog\", table: \"Products\", type: \"nvarchar(32)\", nullable: false);");
        var implicitNotNull = await RunAsync("migrationBuilder.AddColumn<string>(name: \"Sku\", schema: \"catalog\", table: \"Products\", type: \"nvarchar(32)\");");
        var positional = await RunAsync("migrationBuilder.AddColumn<string>(\"Sku\", \"Products\", \"nvarchar(32)\", null, null);");

        Assert.Contains("adds the column 'Sku' of the table 'Products' as NOT NULL without a default", notNull.Output, StringComparison.Ordinal);
        Assert.Contains("adds the column 'Sku' of the table 'Products' as NOT NULL without a default", implicitNotNull.Output, StringComparison.Ordinal);
        Assert.Contains("with positional arguments", positional.Output, StringComparison.Ordinal);

        foreach (var passing in new[]
        {
            "nullable: true",
            "nullable: false, defaultValue: \"\"",
            "nullable: false, defaultValueSql: \"''\"",
            "nullable: false, computedColumnSql: \"[A] + [B]\"",
            "nullable: false, rowVersion: true",
        })
        {
            var result = await RunAsync($"migrationBuilder.AddColumn<string>(name: \"Sku\", schema: \"catalog\", table: \"Products\", type: \"nvarchar(32)\", {passing});");

            Assert.Equal(0, result.ExitCode);
            Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_column_added_to_a_table_that_the_same_migration_creates_needs_no_default()
    {
        var result = await RunAsync("migrationBuilder.CreateTable(name: \"Labels\", schema: \"catalog\", columns: table => new { Id = table.Column<int>(nullable: false) });\nmigrationBuilder.AddColumn<string>(name: \"Text\", schema: \"catalog\", table: \"Labels\", nullable: false);");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-DATA-008")]
    [InlineData("migrationBuilder.Sql(\"DROP TABLE catalog.Old;\");", "DROP TABLE")]
    [InlineData("migrationBuilder.Sql(@\"ALTER TABLE catalog.Products\n    DROP COLUMN Notes;\");", "DROP COLUMN")]
    [InlineData("migrationBuilder.Sql(\"EXEC sp_rename 'catalog.Products', 'Items';\");", "sp_rename")]
    [InlineData("migrationBuilder.Sql(\"truncate table catalog.Products\");", "truncate table")]
    [InlineData("migrationBuilder.Sql(\"DELETE FROM catalog.Products\");", "DELETE FROM")]
    [InlineData("migrationBuilder.Sql(\"ALTER TABLE catalog.Products ALTER COLUMN Notes nvarchar(10) NOT NULL\");", "ALTER COLUMN")]
    public async Task Raw_sql_that_drops_renames_deletes_or_alters_is_a_contract_step(string statement, string matched)
    {
        var result = await RunAsync(statement);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains($"runs raw SQL with '{matched}', which the auditor cannot judge", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task Raw_sql_that_creates_or_updates_is_not_destructive()
    {
        var result = await RunAsync("migrationBuilder.Sql(\"UPDATE catalog.Products SET Notes = N'' WHERE Notes IS NULL\");\nmigrationBuilder.Sql(\"CREATE INDEX IX_Notes ON catalog.Products (Notes)\");\nmigrationBuilder.DropIndex(name: \"IX_Old\", schema: \"catalog\", table: \"Products\");\nmigrationBuilder.DropPrimaryKey(name: \"PK_Old\", schema: \"catalog\", table: \"Products\");");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task Text_that_only_looks_like_a_call_is_ignored_and_only_the_up_method_is_read()
    {
        var result = await RunAsync(
            "// migrationBuilder.DropTable(name: \"Commented\");\n/* migrationBuilder.DropColumn(name: \"Block\", table: \"T\"); */\nvar text = \"migrationBuilder.DropTable(name: \\\"InString\\\")\";\nvar verbatim = @\"migrationBuilder.RenameTable(name: \"\"A\"\", newName: \"\"B\"\")\";\nmigrationBuilder.CreateIndex(name: \"IX\", table: \"T\", column: \"C\");");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task The_finding_names_the_line_of_the_operation_and_one_finding_is_given_for_each_operation()
    {
        var up = "            migrationBuilder.CreateIndex(name: \"IX\", table: \"T\", column: \"C\");\n            migrationBuilder.DropColumn(name: \"A\", table: \"T\");\n            migrationBuilder.DropColumn(name: \"B\", table: \"T\");";
        var result = await RunAsync(up);
        var lines = Migration(up).Split('\n').ToList();

        Assert.Equal(1, result.ExitCode);
        Assert.Contains($"{MigrationPath}:{lines.FindIndex(line => line.Contains("name: \"A\"", StringComparison.Ordinal)) + 1}:", result.Output, StringComparison.Ordinal);
        Assert.Contains($"{MigrationPath}:{lines.FindIndex(line => line.Contains("name: \"B\"", StringComparison.Ordinal)) + 1}:", result.Output, StringComparison.Ordinal);
        Assert.Contains("failed (2 errors", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task The_designer_and_the_model_snapshot_are_not_migrations()
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path)
            .Add($"{RealMigrations}20261201120000_DropNotes.Designer.cs", Migration("migrationBuilder.DropTable(name: \"Products\");"))
            .Add($"{RealMigrations}CatalogDbContextModelSnapshot.cs", Migration("migrationBuilder.DropTable(name: \"Products\");"));

        var result = await CliRunner.RunAsync(repository, "blast-radius", "--path", $"{RealMigrations}20261201120000_DropNotes.Designer.cs", "--path", $"{RealMigrations}CatalogDbContextModelSnapshot.cs");

        Assert.Equal(0, result.ExitCode);
        Assert.DoesNotContain("migration-destructive", result.Output, StringComparison.Ordinal);
    }

    // Evidence.
    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task An_adr_or_a_runbook_that_names_the_migration_turns_the_error_into_a_warning_that_still_asks_for_the_label_and_the_review()
    {
        const string Statement = "migrationBuilder.DropColumn(name: \"Notes\", schema: \"catalog\", table: \"Products\");";

        var adr = await RunAsync(Statement, ("docs/adr/0099-drop-notes.md", "The contract step of 20261201120000_DropNotes drops Products.Notes after release 0.4 stopped writing it."));
        var runbook = await RunAsync(Statement, ("docs/runbooks/drop-notes.md", "Roll out DropNotes after the expand step."));

        foreach (var result in new[] { adr, runbook })
        {
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("warning [destructive-migration]", result.Output, StringComparison.Ordinal);
            Assert.Contains("It still needs the label migration:contract-phase and code owner review", result.Output, StringComparison.Ordinal);
            Assert.Contains("migration-contract-phase", result.Output, StringComparison.Ordinal);
        }

        Assert.Contains("records it in docs/adr/0099-drop-notes.md", adr.Output, StringComparison.Ordinal);
        Assert.Contains("records it in docs/runbooks/drop-notes.md", runbook.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_page_that_does_not_name_the_migration_or_is_not_an_adr_or_a_runbook_is_no_evidence()
    {
        const string Statement = "migrationBuilder.DropColumn(name: \"Notes\", schema: \"catalog\", table: \"Products\");";

        var unrelated = await RunAsync(Statement, ("docs/adr/0099-other.md", "An ADR about something else."));
        var elsewhere = await RunAsync(Statement, ("docs/reference/notes.md", "20261201120000_DropNotes"));

        Assert.Equal(1, unrelated.ExitCode);
        Assert.Equal(1, elsewhere.ExitCode);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_destructive_change_adds_the_migration_documents_the_reviews_and_the_flag_to_the_json_result()
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path).Add(MigrationPath, Migration("migrationBuilder.DropTable(name: \"Products\");"));

        var result = await CliRunner.RunAsync(repository, "blast-radius", "--path", MigrationPath, "--json");

        Assert.Equal(1, result.ExitCode);
        using var document = System.Text.Json.JsonDocument.Parse(result.Output);
        Assert.Contains("migration-destructive", document.RootElement.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));
        Assert.Contains("migration-contract-phase", document.RootElement.GetProperty("reviews").EnumerateArray().Select(review => review.GetString()));
        Assert.Contains("[destructive-migration]", result.Error, StringComparison.Ordinal);
    }

    // The migrations of this repository are the fixtures.
    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task The_two_migrations_of_the_repository_are_expand_steps_even_though_the_second_drops_and_adds_a_primary_key_and_alters_two_columns()
    {
        var first = await CliRunner.RunOnRealRepositoryAsync("blast-radius", "--path", $"{RealMigrations}20261102045650_InitialCreate.cs");
        var second = await CliRunner.RunOnRealRepositoryAsync("blast-radius", "--path", $"{RealMigrations}20261102054823_CaseSensitiveIdempotencyKeys.cs");

        Assert.Equal(0, first.ExitCode);
        Assert.Equal(0, second.ExitCode);
        Assert.DoesNotContain("migration-destructive", first.Output + second.Output, StringComparison.Ordinal);
        Assert.Contains("flags:   migration", second.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task The_real_second_migration_is_judged_on_what_it_does_so_a_shorter_key_or_a_dropped_column_would_fail()
    {
        var source = await File.ReadAllTextAsync(Path.Combine(RealRepository.Root, RealMigrations, "20261102054823_CaseSensitiveIdempotencyKeys.cs"), TestContext.Current.CancellationToken);
        var shorter = ReplaceFirst(source.ReplaceLineEndings("\n"), "                type: \"varchar(128)\",", "                type: \"varchar(64)\",");
        var dropped = ReplaceFirst(source.ReplaceLineEndings("\n"), "            migrationBuilder.AddPrimaryKey(", "            migrationBuilder.DropColumn(name: \"CallerId\", schema: \"catalog\", table: \"IdempotencyRecords\");\n            migrationBuilder.AddPrimaryKey(");

        foreach (var (changed, expected) in new[] { (shorter, "from varchar(128) to varchar(64)"), (dropped, "drops the column 'CallerId' of the table 'IdempotencyRecords'") })
        {
            using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path).Add($"{RealMigrations}20261102054823_CaseSensitiveIdempotencyKeys.cs", changed);

            var result = await CliRunner.RunAsync(repository, "blast-radius", "--path", $"{RealMigrations}20261102054823_CaseSensitiveIdempotencyKeys.cs");

            Assert.Equal(1, result.ExitCode);
            Assert.Contains(expected, result.Output, StringComparison.Ordinal);
        }
    }

    // The base of the change.
    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task Against_a_base_an_operation_that_the_migration_already_had_is_not_reported_again_and_a_new_one_is()
    {
        var before = Migration("migrationBuilder.DropColumn(name: \"Old\", schema: \"catalog\", table: \"Products\");");
        var after = Migration("migrationBuilder.DropColumn(name: \"Old\", schema: \"catalog\", table: \"Products\");\nmigrationBuilder.DropTable(name: \"Fresh\", schema: \"catalog\");");
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path);

        var result = await CliRunner.RunAsync(repository, GitChange.Of([MigrationPath], head: new() { [MigrationPath] = after }, before: new() { [MigrationPath] = before }), "blast-radius", "--base", "origin/phase/1-api-core", "--head", "HEADSHA");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("drops the table 'Fresh'", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("'Old'", result.Output, StringComparison.Ordinal);
        Assert.Contains("failed (1 errors", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_migration_that_the_change_adds_is_read_in_full_and_one_that_it_deletes_is_skipped()
    {
        const string Deleted = "src/Catalog.Infrastructure/Persistence/Migrations/20261101000000_Gone.cs";
        var added = Migration("migrationBuilder.DropTable(name: \"Products\", schema: \"catalog\");");
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path);

        var result = await CliRunner.RunAsync(repository, GitChange.Of([MigrationPath, Deleted], head: new() { [MigrationPath] = added, [Deleted] = null }, before: new() { [MigrationPath] = null, [Deleted] = added }), "blast-radius", "--base", "origin/phase/1-api-core", "--head", "HEADSHA");

        Assert.Equal(1, result.ExitCode);
        Assert.Contains($"{MigrationPath}:", result.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(Deleted + ":", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-DATA-008")]
    public async Task A_git_failure_while_reading_a_migration_is_a_tool_error_and_never_a_pass()
    {
        using var repository = new TestRepository().CopyFromRepository(BlastRadiusMap.Path);
        var git = new FakeProcessRunner()
            .On(request => request.Arguments[0] == "diff", $"{MigrationPath}\0")
            .On(request => request.Arguments[0] == "ls-tree", string.Empty, exitCode: 128, standardError: "fatal: not a tree object");

        var result = await CliRunner.RunAsync(repository, git, "blast-radius", "--base", "origin/phase/1-api-core", "--head", "HEADSHA");

        Assert.Equal(2, result.ExitCode);
        Assert.Contains("Git could not look up", result.Error, StringComparison.Ordinal);
    }

    private static string ReplaceFirst(string text, string find, string replace)
    {
        var index = text.IndexOf(find, StringComparison.Ordinal);
        Assert.True(index >= 0, $"The text does not contain '{find}'.");
        return string.Concat(text.AsSpan(0, index), replace, text.AsSpan(index + find.Length));
    }
}
