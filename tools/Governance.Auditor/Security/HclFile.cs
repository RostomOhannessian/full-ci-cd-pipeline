using System.Text;
using Governance.Auditor.Common;

namespace Governance.Auditor.Security;

/// <summary>One <c>name = value</c> line of a Terraform file. The value is the text of the expression, with comments removed.</summary>
internal sealed record HclAttribute(string Name, string Value, int Line)
{
    /// <summary>The text of a plain quoted string, or null when the value is anything else, such as a reference or a string with an interpolation.</summary>
    public string? Literal =>
        Value.Length >= 2 && Value[0] == '"' && Value[^1] == '"' && !Value.Contains("${", StringComparison.Ordinal) && !Value.Contains("%{", StringComparison.Ordinal)
            ? Value[1..^1]
            : null;
}

/// <summary>A block of a Terraform file, such as <c>module "name" { }</c>. A value that is an object, as in <c>required_providers</c>, is a block that has the name of the attribute.</summary>
internal sealed class HclBlock
{
    public HclBlock(string type, IReadOnlyList<string> labels, int line)
    {
        Type = type;
        Labels = labels;
        Line = line;
    }

    public string Type { get; }

    public IReadOnlyList<string> Labels { get; }

    public int Line { get; }

    public List<HclAttribute> Attributes { get; } = [];

    public List<HclBlock> Blocks { get; } = [];

    public HclAttribute? Attribute(string name) => Attributes.FirstOrDefault(attribute => string.Equals(attribute.Name, name, StringComparison.Ordinal));

    /// <summary>This block and every block inside it.</summary>
    public IEnumerable<HclBlock> Self => Blocks.SelectMany(block => block.Self).Prepend(this);
}

/// <summary>
/// A Terraform file, read by a small scanner that knows blocks, attributes, strings, heredocs, and comments. It is not a full HCL parser: it
/// finds the structure that the rules need, and it reports a file that it cannot read, so no rule skips a file silently.
/// </summary>
internal sealed class HclFile
{
    private HclFile(string path, IReadOnlyList<HclAttribute> attributes, IReadOnlyList<HclBlock> blocks, string? parseError)
    {
        Path = path;
        Attributes = attributes;
        Blocks = blocks;
        ParseError = parseError;
    }

    public string Path { get; }

    /// <summary>The attributes outside any block, which is all that a variable file holds.</summary>
    public IReadOnlyList<HclAttribute> Attributes { get; }

    public IReadOnlyList<HclBlock> Blocks { get; }

    public string? ParseError { get; }

    public IEnumerable<HclBlock> AllBlocks => Blocks.SelectMany(block => block.Self);

    public static HclFile Load(string path, string text)
    {
        try
        {
            var root = new HclBlock(string.Empty, [], 0);
            new Scanner(text.ReplaceLineEndings("\n"), path).ReadStatements(root, braced: false);
            return new HclFile(path, root.Attributes, root.Blocks, null);
        }
        catch (GovernanceException exception)
        {
            return new HclFile(path, [], [], exception.Message);
        }
    }

    public static IReadOnlyList<HclFile> LoadAll(RepositoryFiles files, ContainerPolicy policy) =>
        [.. files.ListFiles().Where(path => Glob.IsMatchAny(policy.Terraform, path)).Select(path => Load(path, files.ReadAllText(path)))];

    private sealed class Scanner(string text, string source, int depth = 0, int firstLine = 1)
    {
        /// <summary>How deep blocks, objects, and interpolations may nest. A file from a pull request must not be able to exhaust the stack of the auditor.</summary>
        private const int MaxDepth = 64;

        private readonly int[] _lineStarts = LineStarts(text);
        private int _position;
        private int _depth = depth;

        public void ReadStatements(HclBlock into, bool braced)
        {
            if (_depth > MaxDepth)
            {
                throw Error($"blocks or objects nest more than {MaxDepth} levels deep.");
            }

            while (true)
            {
                SkipBlankAndComments();

                if (_position >= text.Length)
                {
                    if (braced)
                    {
                        throw Error("a block is not closed.");
                    }

                    return;
                }

                if (text[_position] == '}')
                {
                    if (!braced)
                    {
                        throw Error("a closing brace has no block to close.");
                    }

                    _position++;
                    return;
                }

                var line = LineAt(_position);
                var name = ReadWord() ?? throw Error($"expected a name, and found '{text[_position]}'.");
                SkipSpaces();

                if (_position < text.Length && text[_position] == '=' && !(_position + 1 < text.Length && text[_position + 1] == '='))
                {
                    _position++;
                    ReadAttribute(into, name, line);
                    continue;
                }

                ReadBlock(into, name, line);
            }
        }

        private static int[] LineStarts(string content)
        {
            List<int> starts = [0];

            for (var index = 0; index < content.Length; index++)
            {
                if (content[index] == '\n')
                {
                    starts.Add(index + 1);
                }
            }

            return [.. starts];
        }

        private void ReadAttribute(HclBlock into, string name, int line)
        {
            var value = ReadExpression();
            into.Attributes.Add(new HclAttribute(name, value, line));

            if (!value.StartsWith('{') || !value.EndsWith('}'))
            {
                return;
            }

            // An object value is a block of its own, so required_providers gives each provider as a block.
            var child = new HclBlock(name, [], line);

            try
            {
                new Scanner(value[1..^1], source, _depth + 1, line).ReadStatements(child, braced: false);
                into.Blocks.Add(child);
            }
            catch (GovernanceException exception) when (!exception.Message.Contains("levels deep", StringComparison.Ordinal))
            {
                // An object value can be an expression, such as a for expression, that is not a list of attributes. Its structure is not needed, so it is not an error.
            }
        }

        private void ReadBlock(HclBlock into, string name, int line)
        {
            List<string> labels = [];

            while (true)
            {
                SkipSpaces();

                if (_position >= text.Length || text[_position] == '\n')
                {
                    throw Error($"the block '{name}' has no opening brace.", line);
                }

                if (text[_position] == '{')
                {
                    _position++;
                    break;
                }

                labels.Add(text[_position] == '"' ? ReadQuoted() : ReadWord() ?? throw Error($"unexpected '{text[_position]}' in the block '{name}'.", line));
            }

            var block = new HclBlock(name, labels, line);
            _depth++;
            ReadStatements(block, braced: true);
            _depth--;
            into.Blocks.Add(block);
        }

        private int LineAt(int position)
        {
            var index = Array.BinarySearch(_lineStarts, position);
            return firstLine + (index >= 0 ? index : ~index - 1);
        }

        private GovernanceException Error(string message, int? line = null) =>
            new($"{source}: invalid HCL at line {line ?? LineAt(Math.Min(_position, text.Length))}: {message}");

        private void SkipSpaces()
        {
            while (_position < text.Length && text[_position] is ' ' or '\t')
            {
                _position++;
            }
        }

        private void SkipBlankAndComments()
        {
            while (_position < text.Length)
            {
                var current = text[_position];

                if (char.IsWhiteSpace(current) || current == ',')
                {
                    _position++;
                }
                else if (!SkipComment())
                {
                    return;
                }
            }
        }

        /// <summary>Skips a comment that starts at the position, and says whether there was one.</summary>
        private bool SkipComment()
        {
            if (text[_position] == '#' || (text[_position] == '/' && _position + 1 < text.Length && text[_position + 1] == '/'))
            {
                while (_position < text.Length && text[_position] != '\n')
                {
                    _position++;
                }

                return true;
            }

            if (text[_position] == '/' && _position + 1 < text.Length && text[_position + 1] == '*')
            {
                var end = text.IndexOf("*/", _position + 2, StringComparison.Ordinal);
                _position = end < 0 ? throw Error("a comment is not closed.") : end + 2;
                return true;
            }

            return false;
        }

        private string? ReadWord()
        {
            var start = _position;

            while (_position < text.Length && (char.IsAsciiLetterOrDigit(text[_position]) || text[_position] is '_' or '-' or '.'))
            {
                _position++;
            }

            return _position > start ? text[start.._position] : null;
        }

        private string ReadQuoted()
        {
            var end = EndOfString(_position, 0);
            var quoted = text[(_position + 1)..(end - 1)];
            _position = end;
            return quoted;
        }

        /// <summary>The position after the string that starts at <paramref name="start"/>. An interpolation may hold strings of its own, up to the nesting limit.</summary>
        private int EndOfString(int start, int level)
        {
            if (level > MaxDepth)
            {
                throw Error($"strings nest more than {MaxDepth} levels deep.", LineAt(start));
            }

            var index = start + 1;
            var braces = 0;

            while (index < text.Length)
            {
                var current = text[index];

                if (braces == 0 && current == '\\')
                {
                    index += 2;
                }
                else if (braces == 0 && current == '"')
                {
                    return index + 1;
                }
                else if (current is '$' or '%' && index + 1 < text.Length && text[index + 1] == '{')
                {
                    braces++;
                    index += 2;
                }
                else if (braces > 0 && current == '"')
                {
                    index = EndOfString(index, level + 1);
                }
                else if (braces > 0 && current == '{')
                {
                    braces++;
                    index++;
                }
                else if (braces > 0 && current == '}')
                {
                    braces--;
                    index++;
                }
                else
                {
                    index++;
                }
            }

            throw Error("a string is not closed.", LineAt(start));
        }

        /// <summary>Reads the expression after an equals sign: to the end of the line or to a comma, or past the brackets that stay open, with comments removed.</summary>
        private string ReadExpression()
        {
            var value = new StringBuilder();
            var brackets = 0;

            while (_position < text.Length)
            {
                var current = text[_position];

                if ((current == '\n' || current == ',') && brackets == 0)
                {
                    break;
                }

                if (current == '"')
                {
                    var end = EndOfString(_position, 0);
                    value.Append(text, _position, end - _position);
                    _position = end;
                }
                else if (current == '<' && string.CompareOrdinal(text, _position, "<<", 0, 2) == 0 && HeredocMarker() is { } marker)
                {
                    var closing = HeredocEnd(marker);
                    value.Append(text, _position, closing - _position);
                    _position = closing;
                }
                else if (SkipComment())
                {
                    continue;
                }
                else
                {
                    brackets += current is '{' or '[' or '(' ? 1 : current is '}' or ']' or ')' ? -1 : 0;
                    value.Append(current);
                    _position++;
                }
            }

            return value.ToString().Trim();
        }

        private string? HeredocMarker()
        {
            var index = _position + 2;

            if (index < text.Length && text[index] == '-')
            {
                index++;
            }

            var start = index;

            while (index < text.Length && (char.IsAsciiLetterOrDigit(text[index]) || text[index] == '_'))
            {
                index++;
            }

            return index > start ? text[start..index] : null;
        }

        private int HeredocEnd(string marker)
        {
            var lineStart = text.IndexOf('\n', _position);

            while (lineStart >= 0 && lineStart + 1 <= text.Length)
            {
                var next = text.IndexOf('\n', lineStart + 1);
                var content = text[(lineStart + 1)..(next < 0 ? text.Length : next)].Trim();

                if (content == marker)
                {
                    return next < 0 ? text.Length : next;
                }

                lineStart = next;
            }

            throw Error($"the heredoc '{marker}' is not closed.");
        }
    }
}
