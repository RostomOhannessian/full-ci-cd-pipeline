using System.Text;
using System.Text.RegularExpressions;

namespace Governance.Auditor.BlastRadius;

/// <summary>
/// Hides what must not be read as code: the content of comments, strings, and characters is replaced, and everything else keeps its place, so an index
/// into the result is an index into the source. A scanner can then count brackets and find calls without being fooled by text that only looks like code.
/// </summary>
internal static class CSharpMask
{
    private const char Filler = '\u0001';

    public static string Of(string source)
    {
        var masked = new StringBuilder(source);
        var index = 0;

        while (index < source.Length)
        {
            var current = source[index];
            var next = index + 1 < source.Length ? source[index + 1] : '\0';

            if (current == '/' && next == '/')
            {
                var lineEnd = source.IndexOf('\n', index);
                index = Blank(masked, source, index, lineEnd < 0 ? source.Length : lineEnd);
            }
            else if (current == '/' && next == '*')
            {
                var end = source.IndexOf("*/", index + 2, StringComparison.Ordinal);
                index = Blank(masked, source, index, end < 0 ? source.Length : end + 2, ' ');
            }
            else if (current == '"')
            {
                index = SkipString(masked, source, index);
            }
            else if (current == '\'')
            {
                index = SkipCharacter(masked, source, index);
            }
            else
            {
                index++;
            }
        }

        return masked.ToString();
    }

    private static int Blank(StringBuilder masked, string source, int start, int end, char filler = ' ')
    {
        for (var position = start; position < end; position++)
        {
            if (source[position] != '\n')
            {
                masked[position] = filler;
            }
        }

        return end;
    }

    private static int SkipString(StringBuilder masked, string source, int start)
    {
        var quotes = 1;

        while (start + quotes < source.Length && source[start + quotes] == '"')
        {
            quotes++;
        }

        // Three quotes or more open a raw string, which a run of the same number of quotes closes.
        if (quotes >= 3)
        {
            var closing = source.IndexOf(new string('"', quotes), start + quotes, StringComparison.Ordinal);
            var end = closing < 0 ? source.Length : closing + quotes;
            Blank(masked, source, start + quotes, closing < 0 ? source.Length : closing, Filler);
            return end;
        }

        // Two quotes in a row are an empty string.
        if (quotes == 2)
        {
            return start + 2;
        }

        var verbatim = (start >= 1 && source[start - 1] == '@') || (start >= 2 && source[start - 1] == '$' && source[start - 2] == '@');
        var index = start + 1;

        while (index < source.Length)
        {
            if (verbatim && source[index] == '"' && index + 1 < source.Length && source[index + 1] == '"')
            {
                masked[index] = Filler;
                masked[index + 1] = Filler;
                index += 2;
            }
            else if (!verbatim && source[index] == '\\')
            {
                masked[index] = Filler;

                if (index + 1 < source.Length && source[index + 1] != '\n')
                {
                    masked[index + 1] = Filler;
                }

                index += 2;
            }
            else if (source[index] == '"')
            {
                return index + 1;
            }
            else
            {
                if (source[index] != '\n')
                {
                    masked[index] = Filler;
                }

                index++;
            }
        }

        return index;
    }

    private static int SkipCharacter(StringBuilder masked, string source, int start)
    {
        var index = start + 1;

        while (index < source.Length && index - start <= 12 && source[index] != '\'' && source[index] != '\n')
        {
            masked[index] = Filler;
            index += source[index] == '\\' ? 2 : 1;
        }

        return Math.Min(index + 1, source.Length);
    }
}

/// <summary>One argument of a call. A named argument, which is how EF Core writes every call it generates, has a name.</summary>
internal sealed record CallArgument(string? Name, string Text);

/// <summary>A call of a method of the migration builder: the operation, its type argument, its arguments in order, and the line.</summary>
internal sealed partial record MigrationCall(string Operation, string? TypeArgument, IReadOnlyList<CallArgument> Arguments, int Line)
{
    [GeneratedRegex("""^@?\$?@?"(?<text>(?:[^"\\]|\\.|"")*)"$""", RegexOptions.CultureInvariant | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StringLiteralPattern();

    public bool Has(string name) => Arguments.Any(argument => argument.Name == name);

    /// <summary>The text of an argument, by name or else by its position among the arguments.</summary>
    public string? Text(string name, int position = -1) =>
        Arguments.FirstOrDefault(argument => argument.Name == name)?.Text
        ?? (position >= 0 && position < Arguments.Count && Arguments[position].Name is null ? Arguments[position].Text : null);

    /// <summary>The content of an argument that is a plain string literal, or null when it is anything else.</summary>
    public string? Literal(string name, int position = -1) =>
        Text(name, position) is { } text && StringLiteralPattern().Match(text) is { Success: true } match ? match.Groups["text"].Value : null;

    public bool? Flag(string name) => Text(name) switch { "true" => true, "false" => false, _ => null };

    public int? Number(string name) => int.TryParse(Text(name), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>The CLR type of an <c>oldClrType: typeof(X)</c> argument.</summary>
    public string? ClrType(string name) => Text(name) is { } text && text.StartsWith("typeof(", StringComparison.Ordinal) && text.EndsWith(')') ? text[7..^1].Trim() : null;
}

internal static partial class MigrationReader
{
    [GeneratedRegex(@"\bvoid\s+Up\s*\(\s*MigrationBuilder\s+(?<builder>[A-Za-z_]\w*)\s*\)\s*\{", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UpMethodPattern();

    /// <summary>The calls that the <c>Up</c> method of a migration makes on its builder, or null when the file has no such method.</summary>
    public static IReadOnlyList<MigrationCall>? UpCalls(string source)
    {
        var masked = CSharpMask.Of(source);

        if (UpMethodPattern().Match(masked) is not { Success: true } method)
        {
            return null;
        }

        var bodyStart = method.Index + method.Length;
        var bodyEnd = Closing(masked, bodyStart - 1, '{', '}');
        var calls = new Regex($@"\b{Regex.Escape(method.Groups["builder"].Value)}\s*\.\s*(?<op>[A-Za-z_]\w*)\s*(?:<(?<type>[^<>()]*)>)?\s*\(", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        List<MigrationCall> found = [];

        foreach (Match match in calls.Matches(masked, bodyStart))
        {
            if (match.Index >= bodyEnd)
            {
                break;
            }

            var open = match.Index + match.Length - 1;
            var close = Closing(masked, open, '(', ')');
            var line = 1 + source.AsSpan(0, match.Index).Count('\n');
            found.Add(new MigrationCall(match.Groups["op"].Value, match.Groups["type"].Success ? match.Groups["type"].Value.Trim() : null, Arguments(source, masked, open + 1, close), line));
        }

        return found;
    }

    /// <summary>The index of the bracket that closes the one at <paramref name="open"/>, or the end of the text when it is never closed.</summary>
    private static int Closing(string masked, int open, char opening, char closing)
    {
        var depth = 0;

        for (var index = open; index < masked.Length; index++)
        {
            depth += masked[index] == opening ? 1 : masked[index] == closing ? -1 : 0;

            if (depth == 0)
            {
                return index;
            }
        }

        return masked.Length;
    }

    private static List<CallArgument> Arguments(string source, string masked, int start, int end)
    {
        List<CallArgument> arguments = [];
        var depth = 0;
        var from = start;

        for (var index = start; index <= end && index <= masked.Length; index++)
        {
            var atEnd = index == end;
            depth += !atEnd && masked[index] is '(' or '[' or '{' ? 1 : !atEnd && masked[index] is ')' or ']' or '}' ? -1 : 0;

            if (atEnd || (masked[index] == ',' && depth == 0))
            {
                var text = source[from..Math.Min(index, source.Length)].Trim();

                if (text.Length > 0)
                {
                    var named = NamedPattern().Match(text);
                    arguments.Add(named.Success ? new CallArgument(named.Groups["name"].Value, named.Groups["value"].Value.Trim()) : new CallArgument(null, text));
                }

                from = index + 1;
            }
        }

        return arguments;
    }

    [GeneratedRegex(@"^(?<name>[A-Za-z_]\w*)\s*:(?!:)\s*(?<value>.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NamedPattern();
}

/// <summary>Decides whether a change of a column type keeps every value that the old type could hold.</summary>
internal static partial class SqlTypes
{
    private static readonly string[] Integers = ["tinyint", "smallint", "int", "bigint"];

    [GeneratedRegex(@"^(?<name>[a-z][a-z0-9_ ]*?)\s*(?:\((?<arguments>[^)]*)\))?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TypePattern();

    /// <summary>True when every value of the old type fits the new one, which is the only change that the previous release survives.</summary>
    public static bool Widens(string oldType, string newType)
    {
        if (Parse(oldType) is not { } old || Parse(newType) is not { } current)
        {
            return false;
        }

        if (old.Name == current.Name && old.Arguments.SequenceEqual(current.Arguments))
        {
            return true;
        }

        var (oldFirst, oldSecond) = (Argument(old, 0), Argument(old, 1));
        var (first, second) = (Argument(current, 0), Argument(current, 1));

        return (old.Name, current.Name) switch
        {
            _ when Array.IndexOf(Integers, old.Name) >= 0 && Array.IndexOf(Integers, current.Name) >= 0 => Array.IndexOf(Integers, current.Name) >= Array.IndexOf(Integers, old.Name),
            ("varchar" or "char" or "nvarchar" or "nchar", _) when SameFamily(old.Name, current.Name) => first >= oldFirst,
            ("decimal" or "numeric", "decimal" or "numeric") => first - second >= oldFirst - oldSecond && second >= oldSecond,
            ("real", "float") => true,
            ("float", "float") => first >= oldFirst,
            ("date" or "smalldatetime" or "datetime", "datetime2") => true,
            ("date" or "smalldatetime", "datetime") => true,
            _ => false,
        };
    }

    /// <summary>True when the CLR type maps to a SQL type that the new CLR type's SQL type widens, for the few types that a migration changes.</summary>
    public static bool ClrWidens(string oldType, string newType) =>
        ClrToSql(oldType) is { } old && ClrToSql(newType) is { } current && Widens(old, current);

    private static string? ClrToSql(string clrType) => clrType.Replace("System.", string.Empty, StringComparison.Ordinal).TrimEnd('?') switch
    {
        "byte" => "tinyint",
        "short" => "smallint",
        "int" => "int",
        "long" => "bigint",
        "float" => "real",
        "double" => "float",
        _ => null,
    };

    private static bool SameFamily(string oldName, string newName) =>
        oldName == newName || (oldName, newName) is ("varchar", "nvarchar") or ("char", "nchar") or ("char", "varchar") or ("nchar", "nvarchar");

    private static int Argument((string Name, int[] Arguments) type, int position) => position < type.Arguments.Length ? type.Arguments[position] : position == 0 ? 1 : 0;

    private static (string Name, int[] Arguments)? Parse(string type)
    {
        if (TypePattern().Match(type.Trim().ToLowerInvariant()) is not { Success: true } match)
        {
            return null;
        }

        var arguments = match.Groups["arguments"].Success
            ? match.Groups["arguments"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : [];
        var numbers = arguments.Select(argument => argument == "max" ? int.MaxValue : int.TryParse(argument, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : -1).ToArray();

        return numbers.Contains(-1) ? null : (match.Groups["name"].Value.Trim(), numbers);
    }
}
