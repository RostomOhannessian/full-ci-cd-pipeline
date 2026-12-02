using System.Text.Json.Nodes;
using Governance.Auditor.Security;

namespace Governance.Auditor.BlastRadius;

/// <summary>
/// A cautious comparison of two versions of an OpenAPI document that finds the changes which can break a caller who built against the old one: a path, an operation,
/// a successful response, a request body type, a property, or a schema that was removed, a type or format that changed, an enum value that was removed, a new required
/// property, and a new required parameter or request body. It does not know whether a schema is used in a request or in a response, so it may report a change
/// that is safe. It is an early warning for a reviewer. oasdiff in the conformance job, and from WP4.1 against the last release, is the authority.
/// </summary>
internal static class OpenApiChanges
{
    private static readonly string[] Methods = ["get", "put", "post", "delete", "options", "head", "patch", "trace"];

    public static IReadOnlyList<string> Breaking(JsonObject oldDocument, JsonObject newDocument)
    {
        List<string> found = [];

        foreach (var section in new[] { "paths", "components" })
        {
            Walk(oldDocument[section], newDocument[section], [section], newDocument, found);
        }

        return found;
    }

    private static void Walk(JsonNode? before, JsonNode? after, List<string> path, JsonObject newDocument, List<string> found)
    {
        if (before is JsonObject oldObject && after is JsonObject newObject)
        {
            WalkObject(oldObject, newObject, path, newDocument, found);
        }
        else if (before is JsonArray oldArray && after is JsonArray newArray)
        {
            WalkArray(oldArray, newArray, path, newDocument, found);
        }
        else if (before is JsonValue && after is JsonValue && path[^1] is "type" or "format" && before.ToJsonString() != after.ToJsonString())
        {
            found.Add($"{Describe(path)} changed from {before.ToJsonString()} to {after.ToJsonString()}");
        }
    }

    private static void WalkObject(JsonObject before, JsonObject after, List<string> path, JsonObject newDocument, List<string> found)
    {
        var becameRequired = !Required(before) && Required(after);

        if (becameRequired && ((path.Count >= 3 && path[0] == "paths" && path[^1] == "requestBody") || (path.Count == 3 && path[0] == "components" && path[1] == "parameters")))
        {
            found.Add($"{Describe(path)} became required");
        }

        foreach (var (key, value) in before)
        {
            // An example and an extension hold text for a reader, and a change to them cannot break a caller.
            if (key is "example" or "examples" || key.StartsWith("x-", StringComparison.Ordinal))
            {
                continue;
            }

            List<string> child = [.. path, key];

            if (after[key] is not { } replacement)
            {
                if (RemovalKind(child) is { } kind)
                {
                    found.Add($"the {kind} {Describe(child)} was removed");
                }

                continue;
            }

            // A reference that now names another component, or a node that changed shape, is not compared. oasdiff resolves references.
            Walk(value, replacement, child, newDocument, found);
        }
    }

    private static void WalkArray(JsonArray before, JsonArray after, List<string> path, JsonObject newDocument, List<string> found)
    {
        switch (path[^1])
        {
            case "enum":
                found.AddRange(Texts(before).Except(Texts(after), StringComparer.Ordinal).Select(value => $"{Describe(path)} lost the value {value}"));
                break;
            case "required":
                found.AddRange(Texts(after).Except(Texts(before), StringComparer.Ordinal).Select(value => $"{Describe(path)} gained the required property {value}"));
                break;
            case "parameters":
                WalkParameters(before, after, path, newDocument, found);
                break;
        }
    }

    private static IEnumerable<string> Texts(JsonArray array) => array.Select(value => value?.ToJsonString()).OfType<string>();

    private static void WalkParameters(JsonArray before, JsonArray after, List<string> path, JsonObject newDocument, List<string> found)
    {
        Dictionary<string, JsonObject> old = new(StringComparer.Ordinal);

        foreach (var previousParameter in before.OfType<JsonObject>())
        {
            old.TryAdd(Key(previousParameter), previousParameter);
        }

        foreach (var parameter in after.OfType<JsonObject>())
        {
            var key = Key(parameter);

            // A parameter that is a reference to a component is judged where the component is compared, so only an inline one is compared here.
            if (old.TryGetValue(key, out var previous))
            {
                if (!Required(previous) && Required(parameter))
                {
                    found.Add($"the parameter {key} of {Describe(path[..^1])} became required");
                }
            }
            else if (Required(Resolve(newDocument, parameter)))
            {
                found.Add($"{Describe(path[..^1])} gained the required parameter {key}");
            }
        }
    }

    /// <summary>The identity of a parameter: its reference, or its name and where it goes.</summary>
    private static string Key(JsonObject parameter) =>
        Nodes.Text(parameter["$ref"]) is { } reference ? $"'{reference}'" : $"'{Nodes.Text(parameter["name"])}' in {Nodes.Text(parameter["in"])}";

    private static bool Required(JsonObject node) => Nodes.IsTrue(node["required"]);

    /// <summary>Follows a local reference, so a parameter that is a reference to a component is judged by the component.</summary>
    private static JsonObject Resolve(JsonObject document, JsonObject node)
    {
        if (Nodes.Text(node["$ref"]) is not { } reference || !reference.StartsWith("#/", StringComparison.Ordinal))
        {
            return node;
        }

        JsonNode? current = document;

        foreach (var segment in reference[2..].Split('/').Select(part => part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal)))
        {
            current = (current as JsonObject)?[segment];
        }

        return current as JsonObject ?? node;
    }

    /// <summary>What kind of thing a removed key is, when its removal can break a caller, and null for text such as a description.</summary>
    private static string? RemovalKind(List<string> path) => path switch
    {
        ["paths", _] => "path",
        ["paths", _, var method] when Methods.Contains(method) => "operation",
        ["paths", _, _, "responses", var status] when status.StartsWith('2') => "successful response",
        [.., "requestBody", "content", _] => "request body type",
        ["components", "schemas", _] => "schema",
        [.., "properties", _] => "property",
        _ => null,
    };

    private static string Describe(List<string> path) => string.Join(" > ", path);
}
