using System.Text.RegularExpressions;

namespace Catalog.Api.Tests.Support;

/// <summary>
/// Reads the series and the labels that a PromQL expression names, which is all that the provisioning tests need from it (ADR-0044). It is not a parser of the language: it removes what is not a series name (strings, label
/// matchers, groupings, ranges, offsets, functions, and operators) and reads what is left. Grafana evaluates the expressions for real, and <c>dev compose check</c> asks it whether each rule evaluates without an error, so a
/// syntax error is found there, and the test finds the typo in a name that the language accepts.
/// </summary>
internal static class PromQl
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
    private static readonly Regex Strings = new("\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Grouping = new(@"\b(?:by|without)\s*\(([^)]*)\)", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Selector = new(@"\{([^}]*)\}", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Matcher = new(@"([A-Za-z_][A-Za-z0-9_]*)\s*(?:=~|!~|!=|=)", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Range = new(@"\[[^\]]*\]", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Offset = new(@"\boffset\s+\d+[smhdwy]", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Identifier = new(@"(?<![A-Za-z0-9_:])[A-Za-z_:][A-Za-z0-9_:]*(?![A-Za-z0-9_:])(?!\s*\()", RegexOptions.CultureInvariant, Limit);
    private static readonly Regex Legend = new(@"\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}", RegexOptions.CultureInvariant, Limit);

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "by", "without", "on", "ignoring", "group_left", "group_right", "bool", "or", "and", "unless", "offset", "inf", "nan",
    };

    /// <summary>Gets the names of the series that an expression reads.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The names, once each, in the order of their first use.</returns>
    public static IReadOnlyList<string> SeriesNames(string expression)
    {
        var text = Strings.Replace(expression, "\"\"");
        text = Grouping.Replace(text, " ");
        text = Selector.Replace(text, " ");
        text = Range.Replace(text, " ");
        text = Offset.Replace(text, " ");

        return [.. Identifier.Matches(text).Select(match => match.Value).Where(name => !Keywords.Contains(name)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Gets the names of the labels that an expression groups by or filters on.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The names, once each.</returns>
    public static IReadOnlyList<string> LabelNames(string expression)
    {
        var text = Strings.Replace(expression, "\"\"");
        var labels = new List<string>();

        foreach (Match grouping in Grouping.Matches(text))
        {
            labels.AddRange(grouping.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        foreach (Match selector in Selector.Matches(text))
        {
            labels.AddRange(Matcher.Matches(selector.Groups[1].Value).Select(match => match.Groups[1].Value));
        }

        return [.. labels.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Gets the names of the labels that a legend names in double braces.</summary>
    /// <param name="legend">The legend format of a panel.</param>
    /// <returns>The names, once each.</returns>
    public static IReadOnlyList<string> LegendLabels(string legend) => [.. Legend.Matches(legend).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal)];
}
