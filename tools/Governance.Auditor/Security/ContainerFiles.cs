using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Governance.Auditor.Common;
using Governance.Auditor.Documents;

namespace Governance.Auditor.Security;

/// <summary>One instruction of a Dockerfile, with its continuation lines joined. The keyword is upper case.</summary>
internal sealed record DockerInstruction(int Line, string Keyword, string Arguments);

/// <summary>One build stage: the line of its <c>FROM</c>, the image it starts from, its name, and the instructions up to the next stage.</summary>
internal sealed record DockerStage(int Line, string Image, string? Alias, IReadOnlyList<DockerInstruction> Body);

/// <summary>A Dockerfile, read line by line, because the rules need the instructions and their order and nothing a parser would add.</summary>
internal sealed partial class DockerfileFile
{
    [GeneratedRegex("""(?<name>[A-Za-z_][A-Za-z0-9_]*)=(?<value>"(?:[^"\\]|\\.)*"|'[^']*'|\S*)""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AssignmentPattern();

    private DockerfileFile(string path, IReadOnlyList<DockerInstruction> instructions)
    {
        Path = path;
        Instructions = instructions;

        List<DockerStage> stages = [];
        Dictionary<string, string> arguments = new(StringComparer.Ordinal);
        var stageIndexes = instructions.Select((instruction, index) => (instruction, index)).Where(entry => entry.instruction.Keyword == "FROM").Select(entry => entry.index).ToList();

        foreach (var instruction in instructions.Take(stageIndexes.Count > 0 ? stageIndexes[0] : instructions.Count).Where(instruction => instruction.Keyword == "ARG"))
        {
            foreach (var (name, value) in Assignments(instruction))
            {
                if (value is not null)
                {
                    arguments[name] = value;
                }
            }
        }

        for (var position = 0; position < stageIndexes.Count; position++)
        {
            var from = instructions[stageIndexes[position]];
            var end = position + 1 < stageIndexes.Count ? stageIndexes[position + 1] : instructions.Count;
            var tokens = from.Arguments.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Where(token => !token.StartsWith("--", StringComparison.Ordinal)).ToList();

            if (tokens.Count == 0)
            {
                continue;
            }

            var alias = tokens.Count >= 3 && string.Equals(tokens[1], "AS", StringComparison.OrdinalIgnoreCase) ? tokens[2] : null;
            stages.Add(new DockerStage(from.Line, tokens[0], alias, [.. instructions.Skip(stageIndexes[position] + 1).Take(end - stageIndexes[position] - 1)]));
        }

        Stages = stages;
        GlobalArguments = arguments;
    }

    public string Path { get; }

    public IReadOnlyList<DockerInstruction> Instructions { get; }

    public IReadOnlyList<DockerStage> Stages { get; }

    /// <summary>The default values of the <c>ARG</c> instructions before the first <c>FROM</c>, which a <c>FROM</c> line may use.</summary>
    public IReadOnlyDictionary<string, string> GlobalArguments { get; }

    public static DockerfileFile Parse(string path, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        List<DockerInstruction> instructions = [];

        for (var index = 0; index < lines.Length; index++)
        {
            var current = lines[index].Trim();

            if (current.Length == 0 || current[0] == '#')
            {
                continue;
            }

            var startLine = index + 1;
            var joined = new StringBuilder();

            while (current.EndsWith('\\') && index + 1 < lines.Length)
            {
                joined.Append(current, 0, current.Length - 1).Append(' ');
                index++;
                current = lines[index].Trim();

                // A comment line inside a continuation does not end it.
                while (current.StartsWith('#') && index + 1 < lines.Length)
                {
                    index++;
                    current = lines[index].Trim();
                }
            }

            joined.Append(current.EndsWith('\\') ? current[..^1] : current);
            var parts = joined.ToString().Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            instructions.Add(new DockerInstruction(startLine, parts[0].ToUpperInvariant(), parts.Length > 1 ? parts[1] : string.Empty));
        }

        return new DockerfileFile(path, instructions);
    }

    public static IReadOnlyList<DockerfileFile> LoadAll(RepositoryFiles files, ContainerPolicy policy) =>
        [.. files.ListFiles().Where(path => Glob.IsMatchAny(policy.Dockerfiles, path)).Select(path => Parse(path, files.ReadAllText(path)))];

    /// <summary>The names and values that an <c>ENV</c> or <c>ARG</c> instruction sets. An <c>ARG</c> without a default has a null value.</summary>
    public static IReadOnlyList<(string Name, string? Value)> Assignments(DockerInstruction instruction)
    {
        var arguments = instruction.Arguments;
        var matches = AssignmentPattern().Matches(arguments);

        if (matches.Count > 0)
        {
            return [.. matches.Select(match => (match.Groups["name"].Value, (string?)Unquote(match.Groups["value"].Value)))];
        }

        var parts = arguments.Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length == 0
            ? []
            : instruction.Keyword == "ENV" && parts.Length == 2
                ? [(parts[0], Unquote(parts[1]))]
                : [(parts[0], null)];
    }

    private static string Unquote(string value) =>
        value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')) ? value[1..^1] : value;
}

/// <summary>A Docker Compose file, as text for line numbers and as a tree for structure. A file that is not valid YAML is reported by the <c>container-parse</c> rule.</summary>
internal sealed class ComposeFile
{
    private ComposeFile(string path, string text, JsonObject? root, string? parseError)
    {
        Path = path;
        Lines = text.ReplaceLineEndings("\n").Split('\n');
        Root = root;
        ParseError = parseError;
    }

    public string Path { get; }

    public IReadOnlyList<string> Lines { get; }

    public JsonObject? Root { get; }

    public string? ParseError { get; }

    public IEnumerable<(string Name, JsonObject Service)> Services =>
        Root?["services"] is JsonObject services
            ? services.Where(pair => pair.Value is JsonObject).Select(pair => (pair.Key, (JsonObject)pair.Value!))
            : [];

    public static ComposeFile Load(string path, string text)
    {
        try
        {
            // Compose files use anchors and merge keys to share a service definition, so aliases are allowed here, within the size limit of the reader.
            return new ComposeFile(path, text, YamlDocument.Parse(text, path, allowAliases: true) as JsonObject, null);
        }
        catch (GovernanceException exception)
        {
            return new ComposeFile(path, text, null, exception.Message);
        }
    }

    public static IReadOnlyList<ComposeFile> LoadAll(RepositoryFiles files, ContainerPolicy policy) =>
        [.. files.ListFiles().Where(path => Glob.IsMatchAny(policy.ComposeFiles, path)).Select(path => Load(path, files.ReadAllText(path)))];

    /// <summary>The one-based line where a service is declared, or null when it cannot be found.</summary>
    public int? ServiceLine(string service)
    {
        var inServices = false;
        var pattern = new Regex($@"^\s+{Regex.Escape(service)}:\s*(?:&\S+\s*)?(?:#.*)?$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        for (var index = 0; index < Lines.Count; index++)
        {
            if (Lines[index].StartsWith("services:", StringComparison.Ordinal))
            {
                inServices = true;
            }
            else if (inServices && pattern.IsMatch(Lines[index]))
            {
                return index + 1;
            }
        }

        return null;
    }
}

/// <summary>A workload of a Kubernetes manifest: its kind and name, its pod specification, and the containers that run in it.</summary>
internal sealed record Workload(string Kind, string Name, JsonObject PodSpec)
{
    private static readonly string[] ContainerLists = ["containers", "initContainers", "ephemeralContainers"];

    public string Label => $"{Kind} '{Name}'";

    public IEnumerable<JsonObject> Containers =>
        ContainerLists.SelectMany(list => (PodSpec[list] as JsonArray ?? []).OfType<JsonObject>());
}

/// <summary>A Kubernetes manifest file: every resource that its documents hold. A file that is not valid YAML is reported by the <c>container-parse</c> rule.</summary>
internal sealed class ManifestFile
{
    private ManifestFile(string path, IReadOnlyList<JsonObject> resources, string? parseError)
    {
        Path = path;
        Resources = resources;
        ParseError = parseError;
    }

    public string Path { get; }

    public IReadOnlyList<JsonObject> Resources { get; }

    public string? ParseError { get; }

    public IEnumerable<Workload> Workloads => Resources.Select(WorkloadOf).OfType<Workload>();

    public static ManifestFile Load(string path, string text)
    {
        try
        {
            return new ManifestFile(path, [.. YamlDocument.ParseAll(text, path).OfType<JsonObject>().Where(resource => Nodes.Text(resource["kind"]) is not null)], null);
        }
        catch (GovernanceException exception)
        {
            return new ManifestFile(path, [], exception.Message);
        }
    }

    public static IReadOnlyList<ManifestFile> LoadAll(RepositoryFiles files, ContainerPolicy policy) =>
        [.. files.ListFiles().Where(path => Glob.IsMatchAny(policy.Manifests, path)).Select(path => Load(path, files.ReadAllText(path)))];

    private static Workload? WorkloadOf(JsonObject resource)
    {
        var kind = Nodes.Text(resource["kind"]);

        var podSpec = kind switch
        {
            "Pod" => Nodes.At(resource, "spec"),
            "CronJob" => Nodes.At(resource, "spec", "jobTemplate", "spec", "template", "spec"),
            "Deployment" or "StatefulSet" or "DaemonSet" or "ReplicaSet" or "ReplicationController" or "Job" or "Rollout" => Nodes.At(resource, "spec", "template", "spec"),
            _ => null,
        };

        return podSpec is JsonObject spec ? new Workload(kind!, Nodes.Text(Nodes.At(resource, "metadata", "name")) ?? "(unnamed)", spec) : null;
    }
}

/// <summary>Small readers for the JSON trees that YAML files become, so a rule reads a field without a chain of null checks.</summary>
internal static class Nodes
{
    public static JsonNode? At(JsonNode? node, params string[] path)
    {
        foreach (var key in path)
        {
            node = (node as JsonObject)?[key];
        }

        return node;
    }

    public static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static bool IsTrue(JsonNode? node) => node is JsonValue value && (value.TryGetValue<bool>(out var flag) ? flag : string.Equals(Text(node), "true", StringComparison.OrdinalIgnoreCase));

    public static bool IsFalse(JsonNode? node) => node is JsonValue value && (value.TryGetValue<bool>(out var flag) ? !flag : string.Equals(Text(node), "false", StringComparison.OrdinalIgnoreCase));

    /// <summary>A scalar as text, whatever its YAML type, so <c>user: 0</c> and <c>user: "0"</c> read the same.</summary>
    public static string? Scalar(JsonNode? node) => node is JsonValue ? node.ToString() : null;
}

/// <summary>The rules for an image reference: pinned by digest, and never the <c>latest</c> tag.</summary>
internal static partial class ImageReference
{
    [GeneratedRegex(@"@sha256:[0-9a-f]{64}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DigestPattern();

    /// <summary>What is wrong with the reference, or null when it is pinned by digest and does not use the latest tag.</summary>
    public static string? Problem(string reference)
    {
        var pinned = DigestPattern().IsMatch(reference);
        var withoutDigest = pinned ? reference[..reference.LastIndexOf('@')] : reference;
        var name = withoutDigest[(withoutDigest.LastIndexOf('/') + 1)..];
        var colon = name.IndexOf(':', StringComparison.Ordinal);

        if (colon >= 0 && string.Equals(name[(colon + 1)..], "latest", StringComparison.Ordinal))
        {
            return "uses the tag 'latest', which names different code over time";
        }

        if (pinned)
        {
            return null;
        }

        return reference.Contains('$', StringComparison.Ordinal)
            ? "is a variable, so its digest cannot be checked"
            : "is not pinned by digest, so a moved tag would change what runs";
    }
}

/// <summary>Decides whether a name holds a secret and whether a value is a literal. A reference to a variable, a file, or a secret store is never a literal.</summary>
internal sealed partial class SecretNames
{
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*://[^@/\s]*(?:/\S*)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UrlPattern();

    private static readonly string[] FlagValues = ["true", "false", "yes", "no", "on", "off", "y", "n"];

    private readonly IReadOnlyList<Regex> _patterns;

    public SecretNames(ContainerPolicy policy)
    {
        _patterns = [.. policy.SecretNames.Select(pattern => new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))];
    }

    /// <summary>True when the name holds a secret. A name that ends in <c>_FILE</c> holds the path of one, so it is not a secret.</summary>
    public bool IsSecretName(string name) =>
        !name.EndsWith("_FILE", StringComparison.OrdinalIgnoreCase) && _patterns.Any(pattern => pattern.IsMatch(name));

    /// <summary>True when the value is text that someone typed in: not empty, not a reference, not a flag, not a number, and not a URL without credentials.</summary>
    public static bool IsLiteral(string? value)
    {
        var text = value?.Trim();

        return !string.IsNullOrEmpty(text)
            && !text.Contains('$', StringComparison.Ordinal)
            && !(text.StartsWith('<') && text.EndsWith('>'))
            && !FlagValues.Contains(text, StringComparer.OrdinalIgnoreCase)
            && !text.All(char.IsAsciiDigit)
            && !UrlPattern().IsMatch(text);
    }
}
