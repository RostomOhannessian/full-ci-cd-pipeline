using System.Text.Json;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;

namespace Catalog.Api.Tests.Support;

/// <summary>
/// The rules that a provisioned dashboard and a provisioned alert file must keep (REQ-OBS-002, REQ-CACHE-003, ADR-0044). Each method returns the problems that it found, so the real files must give none and a fixture that breaks
/// one rule must give exactly that one, which proves that the rule can fail. The rules do not run the queries: Grafana does, and <c>dev compose check</c> asks it whether each rule loaded and evaluates without an error.
/// </summary>
internal static class ProvisioningRules
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
    private static readonly Regex Uid = new("^[A-Za-z0-9_-]{1,40}$", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Duration = new(@"^\d+[smh]$", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Variable = new(@"\$\{?([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Placeholder = new(@"\bTODO\b|\bFIXME\b|\bTBD\b|CHANGE_?ME|REPLACE_?ME|YOUR_[A-Z_]+|\$\{[A-Za-z_]+\}|__inputs|<[A-Za-z][A-Za-z _-]*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Limit);

    private static readonly HashSet<string> DatasourceUids = new(StringComparer.Ordinal) { "prometheus", "loki", "tempo" };
    private static readonly HashSet<string> PanelTypes = new(StringComparer.Ordinal) { "stat", "timeseries", "logs", "table" };
    private static readonly HashSet<string> BuiltInVariables = new(StringComparer.Ordinal) { "__rate_interval", "__interval", "__range", "__from", "__to" };
    private static readonly HashSet<string> Severities = new(StringComparer.Ordinal) { "warning", "critical" };
    private static readonly HashSet<string> NoDataStates = new(StringComparer.Ordinal) { "OK", "NoData", "Alerting" };
    private static readonly HashSet<string> ErrorStates = new(StringComparer.Ordinal) { "Error", "Alerting", "OK" };

    private static readonly HashSet<string> KnownLabels = [.. MetricLabels.Allowed.Select(MetricLabels.Prometheus), .. MetricLabels.Added];

    /// <summary>Converts a YAML text to the equivalent JSON text, so one reader serves the dashboards and the alert files.</summary>
    /// <param name="yaml">The YAML text.</param>
    /// <returns>The JSON text, in which every scalar is a string.</returns>
    public static string YamlToJson(string yaml)
    {
        var graph = new DeserializerBuilder().Build().Deserialize(new StringReader(yaml));

        return new SerializerBuilder().JsonCompatible().Build().Serialize(graph ?? new object());
    }

    /// <summary>Finds the text that says that a file is not finished: a to-do, a template field, or an unresolved variable of an export.</summary>
    /// <param name="fileName">The name of the file, for the message.</param>
    /// <param name="text">The text of the file.</param>
    /// <returns>The problems.</returns>
    public static IReadOnlyList<string> Placeholders(string fileName, string text) => [.. Placeholder.Matches(text).Select(match => $"{fileName}: '{match.Value}' is a placeholder")];

    /// <summary>Checks a dashboard.</summary>
    /// <param name="fileName">The name of the file, which must be the uid and <c>.json</c>.</param>
    /// <param name="json">The text of the dashboard.</param>
    /// <param name="series">The names of the series that the code and the libraries export.</param>
    /// <returns>The problems, or none.</returns>
    public static IReadOnlyList<string> CheckDashboard(string fileName, string json, IReadOnlySet<string> series)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            return [$"{fileName}: is not valid JSON ({exception.Message})"];
        }

        using (document)
        {
            List<string> problems = [];
            var root = document.RootElement;
            var uid = Text(root, "uid");

            if (uid is null || !Uid.IsMatch(uid))
            {
                problems.Add($"{fileName}: the uid must be 1 to 40 letters, digits, hyphens, or underscores");
            }
            else if (Path.GetFileNameWithoutExtension(fileName) != uid)
            {
                problems.Add($"{fileName}: the file must be named after its uid '{uid}'");
            }

            if (string.IsNullOrWhiteSpace(Text(root, "title")))
            {
                problems.Add($"{fileName}: the title is empty");
            }

            if (!root.TryGetProperty("schemaVersion", out _))
            {
                problems.Add($"{fileName}: the schema version is missing");
            }

            if (!root.TryGetProperty("editable", out var editable) || editable.ValueKind != JsonValueKind.False)
            {
                problems.Add($"{fileName}: editable must be false, because a dashboard is changed in the file and not in the editor");
            }

            var variables = new HashSet<string>(StringComparer.Ordinal);

            if (root.TryGetProperty("templating", out var templating) && templating.TryGetProperty("list", out var list))
            {
                variables.UnionWith(list.EnumerateArray().Select(variable => Text(variable, "name")).OfType<string>());
            }

            if (!root.TryGetProperty("panels", out var panels) || panels.ValueKind != JsonValueKind.Array || panels.GetArrayLength() == 0)
            {
                problems.Add($"{fileName}: there is no panel");

                return problems;
            }

            CheckPanels(fileName, panels, variables, series, problems);

            return problems;
        }
    }

    /// <summary>Checks a file of alert rules.</summary>
    /// <param name="fileName">The name of the file, for the messages.</param>
    /// <param name="yaml">The text of the file.</param>
    /// <param name="series">The names of the series that the code and the libraries export.</param>
    /// <returns>The problems, or none.</returns>
    public static IReadOnlyList<string> CheckAlerts(string fileName, string yaml, IReadOnlySet<string> series)
    {
        JsonDocument document;

        try
        {
            document = JsonDocument.Parse(YamlToJson(yaml));
        }
        catch (Exception exception) when (exception is YamlDotNet.Core.YamlException or JsonException)
        {
            return [$"{fileName}: is not valid YAML ({exception.Message})"];
        }

        using (document)
        {
            List<string> problems = [];
            var root = document.RootElement;

            if (Text(root, "apiVersion") != "1")
            {
                problems.Add($"{fileName}: apiVersion must be 1");
            }

            if (!root.TryGetProperty("groups", out var groups) || groups.ValueKind != JsonValueKind.Array || groups.GetArrayLength() == 0)
            {
                problems.Add($"{fileName}: there is no group");

                return problems;
            }

            var groupNames = new HashSet<string>(StringComparer.Ordinal);
            var uids = new HashSet<string>(StringComparer.Ordinal);
            var titles = new HashSet<string>(StringComparer.Ordinal);

            foreach (var group in groups.EnumerateArray())
            {
                var name = Text(group, "name") ?? string.Empty;

                if (name.Length == 0 || !groupNames.Add(name))
                {
                    problems.Add($"{fileName}: a group needs a name that no other group has ('{name}')");
                }

                if (string.IsNullOrWhiteSpace(Text(group, "folder")))
                {
                    problems.Add($"{fileName}: the group '{name}' has no folder");
                }

                if (Text(group, "interval") is not { } interval || !Duration.IsMatch(interval) || SecondsOf(interval) < 10)
                {
                    problems.Add($"{fileName}: the interval of the group '{name}' must be a duration of at least 10 seconds");
                }

                if (!group.TryGetProperty("rules", out var rules) || rules.ValueKind != JsonValueKind.Array || rules.GetArrayLength() == 0)
                {
                    problems.Add($"{fileName}: the group '{name}' has no rule");

                    continue;
                }

                foreach (var rule in rules.EnumerateArray())
                {
                    CheckRule(fileName, rule, uids, titles, series, problems);
                }
            }

            return problems;
        }
    }

    /// <summary>Gets the expressions of every query of a file of alert rules.</summary>
    /// <param name="yaml">The text of the file.</param>
    /// <returns>The PromQL expressions.</returns>
    public static IReadOnlyList<string> AlertExpressions(string yaml)
    {
        using var document = JsonDocument.Parse(YamlToJson(yaml));

        return
        [
            .. document.RootElement.GetProperty("groups").EnumerateArray()
                .SelectMany(group => group.GetProperty("rules").EnumerateArray())
                .SelectMany(rule => rule.GetProperty("data").EnumerateArray())
                .Select(query => query.GetProperty("model"))
                .Select(model => Text(model, "expr"))
                .OfType<string>(),
        ];
    }

    private static void CheckPanels(string fileName, JsonElement panels, HashSet<string> variables, IReadOnlySet<string> series, List<string> problems)
    {
        var ids = new HashSet<int>();
        var boxes = new List<(string Title, int X, int Y, int W, int H)>();

        foreach (var panel in panels.EnumerateArray())
        {
            var title = Text(panel, "title") ?? string.Empty;
            var where = $"{fileName}, panel '{title}'";

            if (title.Length == 0)
            {
                problems.Add($"{fileName}: a panel has no title");
            }

            if (!panel.TryGetProperty("id", out var id) || !id.TryGetInt32(out var number) || !ids.Add(number))
            {
                problems.Add($"{where}: the id is missing or used twice");
            }

            if (Text(panel, "type") is not { } type || !PanelTypes.Contains(type))
            {
                problems.Add($"{where}: the type is not one of {string.Join(", ", PanelTypes)}");
            }

            if (panel.TryGetProperty("gridPos", out var grid) && Number(grid, "x") is { } x && Number(grid, "y") is { } y && Number(grid, "w") is { } w && Number(grid, "h") is { } h && x >= 0 && y >= 0 && w > 0 && h > 0 && x + w <= 24)
            {
                boxes.Add((title, x, y, w, h));
            }
            else
            {
                problems.Add($"{where}: the grid position must lie inside the 24 columns");
            }

            var datasource = panel.TryGetProperty("datasource", out var source) ? Text(source, "uid") : null;

            if (datasource is null || !DatasourceUids.Contains(datasource) || Text(source, "type") != datasource)
            {
                problems.Add($"{where}: the data source must be one of {string.Join(", ", DatasourceUids)} and its type must name it");
            }

            if (!panel.TryGetProperty("targets", out var targets) || targets.ValueKind != JsonValueKind.Array || targets.GetArrayLength() == 0)
            {
                problems.Add($"{where}: there is no query");

                continue;
            }

            foreach (var target in targets.EnumerateArray())
            {
                if (string.IsNullOrWhiteSpace(Text(target, "refId")))
                {
                    problems.Add($"{where}: a query has no refId");
                }

                var expression = Text(target, datasource == "tempo" ? "query" : "expr");

                if (string.IsNullOrWhiteSpace(expression))
                {
                    problems.Add($"{where}: a query is empty");

                    continue;
                }

                CheckVariables(where, expression, variables, problems);

                if (datasource == "prometheus")
                {
                    CheckExpression(where, expression, series, problems);

                    foreach (var label in PromQl.LegendLabels(Text(target, "legendFormat") ?? string.Empty).Where(label => !KnownLabels.Contains(label)))
                    {
                        problems.Add($"{where}: the legend names the label '{label}', which no series has");
                    }
                }
            }
        }

        for (var first = 0; first < boxes.Count; first++)
        {
            for (var second = first + 1; second < boxes.Count; second++)
            {
                var (aTitle, aX, aY, aW, aH) = boxes[first];
                var (bTitle, bX, bY, bW, bH) = boxes[second];

                if (aX < bX + bW && bX < aX + aW && aY < bY + bH && bY < aY + aH)
                {
                    problems.Add($"{fileName}: the panels '{aTitle}' and '{bTitle}' overlap");
                }
            }
        }
    }

    private static void CheckRule(string fileName, JsonElement rule, HashSet<string> uids, HashSet<string> titles, IReadOnlySet<string> series, List<string> problems)
    {
        var uid = Text(rule, "uid") ?? string.Empty;
        var where = $"{fileName}, rule '{uid}'";

        if (!Uid.IsMatch(uid) || !uids.Add(uid))
        {
            problems.Add($"{where}: the uid must be 1 to 40 letters, digits, hyphens, or underscores, and no other rule may use it");
        }

        if (string.IsNullOrWhiteSpace(Text(rule, "title")) || !titles.Add(Text(rule, "title")!))
        {
            problems.Add($"{where}: the title is empty or used twice");
        }

        if (Text(rule, "for") is not { } wait || !Duration.IsMatch(wait))
        {
            problems.Add($"{where}: 'for' must be a duration such as 0s or 2m");
        }

        if (Text(rule, "noDataState") is not { } noData || !NoDataStates.Contains(noData))
        {
            problems.Add($"{where}: noDataState must be OK, NoData, or Alerting");
        }

        if (Text(rule, "execErrState") is not { } failure || !ErrorStates.Contains(failure))
        {
            problems.Add($"{where}: execErrState must be Error, Alerting, or OK");
        }

        if (!rule.TryGetProperty("labels", out var labels) || Text(labels, "severity") is not { } severity || !Severities.Contains(severity))
        {
            problems.Add($"{where}: the label severity must be warning or critical");
        }

        if (!rule.TryGetProperty("annotations", out var annotations) || string.IsNullOrWhiteSpace(Text(annotations, "summary")) || string.IsNullOrWhiteSpace(Text(annotations, "description")))
        {
            problems.Add($"{where}: the annotations need a summary and a description");
        }

        if (!rule.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
        {
            problems.Add($"{where}: there is no query");

            return;
        }

        var refIds = data.EnumerateArray().Select(query => Text(query, "refId")).OfType<string>().ToHashSet(StringComparer.Ordinal);

        if (Text(rule, "condition") is not { } condition || !refIds.Contains(condition))
        {
            problems.Add($"{where}: the condition names a query that does not exist");
        }

        foreach (var query in data.EnumerateArray())
        {
            var source = Text(query, "datasourceUid");
            var model = query.TryGetProperty("model", out var found) ? found : default;

            if (source == "prometheus")
            {
                if (Text(model, "expr") is { } expression)
                {
                    CheckExpression(where, expression, series, problems);
                }
                else
                {
                    problems.Add($"{where}: a query of the data source prometheus has no expression");
                }
            }
            else if (source == "__expr__")
            {
                if (Text(model, "expression") is { } input && !refIds.Contains(input))
                {
                    problems.Add($"{where}: the expression '{Text(model, "refId")}' reads the query '{input}', which does not exist");
                }
            }
            else
            {
                problems.Add($"{where}: the data source '{source}' is not prometheus or __expr__");
            }
        }
    }

    private static void CheckExpression(string where, string expression, IReadOnlySet<string> series, List<string> problems)
    {
        foreach (var name in PromQl.SeriesNames(expression).Where(name => !series.Contains(name)))
        {
            problems.Add($"{where}: the series '{name}' is not exported by the code or by a library that the dashboards read");
        }

        foreach (var label in PromQl.LabelNames(expression).Where(label => !KnownLabels.Contains(label)))
        {
            problems.Add($"{where}: the label '{label}' is not a label of any series that the host exports");
        }
    }

    private static void CheckVariables(string where, string text, HashSet<string> variables, List<string> problems)
    {
        foreach (var name in Variable.Matches(text).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).Where(name => !variables.Contains(name) && !BuiltInVariables.Contains(name)))
        {
            problems.Add($"{where}: the variable '${name}' is not defined");
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null;

    private static int? Number(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;

    private static int SecondsOf(string duration) => int.Parse(duration[..^1], System.Globalization.CultureInfo.InvariantCulture) * (duration[^1] switch { 's' => 1, 'm' => 60, _ => 3600 });
}
