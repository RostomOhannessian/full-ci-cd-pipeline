using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Governance.Auditor.Common;

namespace Governance.Auditor.Security;

/// <summary>
/// Reports a Compose file, a Kubernetes manifest, or a Terraform file that cannot be read, because every other container rule would
/// otherwise skip it without a word.
/// </summary>
internal sealed class ContainerParseRule : SyncSecurityRule
{
    public override string Id => "container-parse";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context) =>
    [
        .. context.ComposeFiles.Where(file => file.ParseError is not null).Select(file => Finding.Error(Id, file.ParseError!, file.Path)),
        .. context.Manifests.Where(file => file.ParseError is not null).Select(file => Finding.Error(Id, file.ParseError!, file.Path)),
        .. context.TerraformFiles.Where(file => file.ParseError is not null).Select(file => Finding.Error(Id, file.ParseError!, file.Path)),
    ];
}

/// <summary>
/// Every image that a Dockerfile, a Compose file, or a manifest runs is pinned by digest and never uses the <c>latest</c> tag (plan sections 8.13
/// and 9). A tag can be moved to different code, as the trivy-action incident showed, but a digest cannot. A stage that starts from an earlier
/// stage, and <c>scratch</c>, name no registry image, so they pass.
/// </summary>
internal sealed partial class ImagePinningRule : SyncSecurityRule
{
    [GeneratedRegex(@"\$\{(?<braced>[A-Za-z_][A-Za-z0-9_]*)(?::?-[^}]*)?\}|\$(?<plain>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VariablePattern();

    public override string Id => "image-pinning";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];

        foreach (var file in context.Dockerfiles)
        {
            HashSet<string> stages = new(StringComparer.OrdinalIgnoreCase) { "scratch" };

            foreach (var stage in file.Stages)
            {
                var image = VariablePattern().Replace(stage.Image, match => file.GlobalArguments.GetValueOrDefault(match.Groups["braced"].Success ? match.Groups["braced"].Value : match.Groups["plain"].Value) ?? match.Value);

                if (!stages.Contains(image) && ImageReference.Problem(image) is { } problem)
                {
                    findings.Add(Finding.Error(Id, $"The base image '{stage.Image}' {problem}. Pin it as image:tag@sha256:<digest>.", file.Path, stage.Line));
                }

                if (stage.Alias is not null)
                {
                    stages.Add(stage.Alias);
                }
            }
        }

        foreach (var file in context.ComposeFiles)
        {
            foreach (var (name, service) in file.Services)
            {
                if (Nodes.Text(service["image"]) is { } image && ImageReference.Problem(image) is { } problem)
                {
                    findings.Add(Finding.Error(Id, $"The image '{image}' of the service '{name}' {problem}. Pin it as image:tag@sha256:<digest>.", file.Path, file.ServiceLine(name)));
                }
            }
        }

        foreach (var file in context.Manifests)
        {
            foreach (var workload in file.Workloads)
            {
                foreach (var container in workload.Containers)
                {
                    if (Nodes.Text(container["image"]) is { } image && ImageReference.Problem(image) is { } problem)
                    {
                        findings.Add(Finding.Error(Id, $"The image '{image}' of the container '{Nodes.Text(container["name"])}' in {workload.Label} {problem}. Pin it as image:tag@sha256:<digest>.", file.Path));
                    }
                }
            }
        }

        return findings;
    }
}

/// <summary>
/// A container does not run as root (plan section 10.1 names the non-root image test, and the Pod Security <c>restricted</c> profile needs it). A Dockerfile
/// sets a non-root <c>USER</c> in its final stage, and a workload sets <c>runAsNonRoot: true</c>, so the user is never an accident of an image default.
/// </summary>
internal sealed class ContainerUserRule : SyncSecurityRule
{
    public override string Id => "container-user";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];

        foreach (var file in context.Dockerfiles.Where(file => file.Stages.Count > 0 && !context.Policy.Containers.AllowedRootUsers.Any(entry => string.Equals(entry.Path, file.Path, StringComparison.Ordinal))))
        {
            var final = file.Stages[^1];
            var user = UserOf(file.Stages, file.Stages.Count - 1);

            if (user is null)
            {
                findings.Add(Finding.Error(Id, $"The final stage of the image sets no USER, so the container runs as root. Add a non-root 'USER' instruction, or add an entry with a reason to {SecurityPolicy.Path}.", file.Path, final.Line));
            }
            else if (user is "root" or "0")
            {
                findings.Add(Finding.Error(Id, $"The final stage of the image runs as '{user}'. Set a non-root 'USER' instruction.", file.Path, final.Body.LastOrDefault(instruction => instruction.Keyword == "USER")?.Line ?? final.Line));
            }
        }

        foreach (var file in context.Manifests)
        {
            foreach (var workload in file.Workloads)
            {
                foreach (var container in workload.Containers)
                {
                    var runAsNonRoot = Nodes.At(container, "securityContext", "runAsNonRoot") ?? Nodes.At(workload.PodSpec, "securityContext", "runAsNonRoot");
                    var runAsUser = Nodes.Scalar(Nodes.At(container, "securityContext", "runAsUser") ?? Nodes.At(workload.PodSpec, "securityContext", "runAsUser"));
                    var where = $"The container '{Nodes.Text(container["name"])}' in {workload.Label}";

                    if (runAsUser == "0")
                    {
                        findings.Add(Finding.Error(Id, $"{where} runs as user 0. Set a user other than root.", file.Path));
                    }
                    else if (!Nodes.IsTrue(runAsNonRoot))
                    {
                        findings.Add(Finding.Error(Id, $"{where} does not set 'runAsNonRoot: true', so it may run as root. Set it in the container or in the pod 'securityContext'.", file.Path));
                    }
                }
            }
        }

        return findings;
    }

    /// <summary>The user of a stage: its last <c>USER</c>, or the user of the earlier stage that it starts from. Null means that nothing sets one, so the base image decides.</summary>
    private static string? UserOf(IReadOnlyList<DockerStage> stages, int index)
    {
        if (stages[index].Body.LastOrDefault(instruction => instruction.Keyword == "USER") is { } user)
        {
            return user.Arguments.Split(':')[0].Trim().ToLowerInvariant();
        }

        for (var earlier = index - 1; earlier >= 0; earlier--)
        {
            if (string.Equals(stages[earlier].Alias, stages[index].Image, StringComparison.OrdinalIgnoreCase))
            {
                return UserOf(stages, earlier);
            }
        }

        return null;
    }
}

/// <summary>A container does not get more of the host than it needs: no privileged mode and no host namespaces (plan section 9, least privilege at runtime).</summary>
internal sealed class ContainerPrivilegesRule : SyncSecurityRule
{
    private static readonly string[] ComposeHostNamespaces = ["network_mode", "pid", "ipc", "uts", "userns_mode"];

    private static readonly string[] PodHostNamespaces = ["hostNetwork", "hostPID", "hostIPC"];

    public override string Id => "container-privileges";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];

        foreach (var file in context.ComposeFiles)
        {
            foreach (var (name, service) in file.Services)
            {
                if (Nodes.IsTrue(service["privileged"]))
                {
                    findings.Add(Finding.Error(Id, $"The service '{name}' runs in privileged mode, which gives it nearly every capability of the host. Remove 'privileged: true'.", file.Path, file.ServiceLine(name)));
                }

                foreach (var key in ComposeHostNamespaces.Where(key => string.Equals(Nodes.Text(service[key]), "host", StringComparison.Ordinal)))
                {
                    findings.Add(Finding.Error(Id, $"The service '{name}' shares the namespace of the host through '{key}: host'. Remove it, so the container keeps its own.", file.Path, file.ServiceLine(name)));
                }
            }
        }

        foreach (var file in context.Manifests)
        {
            foreach (var workload in file.Workloads)
            {
                foreach (var key in PodHostNamespaces.Where(key => Nodes.IsTrue(workload.PodSpec[key])))
                {
                    findings.Add(Finding.Error(Id, $"{workload.Label} shares the namespace of the host through '{key}: true'. Remove it, so the pod keeps its own.", file.Path));
                }

                foreach (var container in workload.Containers.Where(container => Nodes.IsTrue(Nodes.At(container, "securityContext", "privileged"))))
                {
                    findings.Add(Finding.Error(Id, $"The container '{Nodes.Text(container["name"])}' in {workload.Label} runs in privileged mode. Remove 'privileged: true'.", file.Path));
                }
            }
        }

        return findings;
    }
}

/// <summary>
/// A container does not mount a path of the host or the Docker socket (plan section 9). A path inside the repository is not a host path, because Git
/// holds it, so a relative bind mount that stays inside the repository passes. The one reviewed exception is in the policy, with its reason (ADR-0034).
/// </summary>
internal sealed partial class HostMountsRule : SyncSecurityRule
{
    [GeneratedRegex(@"^[A-Za-z]:[\\/]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DrivePattern();

    public override string Id => "host-mounts";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];

        foreach (var file in context.ComposeFiles)
        {
            foreach (var (name, service) in file.Services)
            {
                foreach (var source in BindSources(service).Where(source => IsHostPath(file.Path, source)))
                {
                    var allowed = context.Policy.Containers.AllowedHostMounts.Any(entry =>
                        string.Equals(entry.Path, file.Path, StringComparison.Ordinal)
                        && string.Equals(entry.Service, name, StringComparison.Ordinal)
                        && string.Equals(entry.Source, source, StringComparison.Ordinal));

                    if (!allowed)
                    {
                        findings.Add(Finding.Error(Id, Message($"The service '{name}'", source), file.Path, file.ServiceLine(name)));
                    }
                }
            }
        }

        foreach (var file in context.Manifests)
        {
            foreach (var workload in file.Workloads)
            {
                foreach (var volume in (workload.PodSpec["volumes"] as JsonArray ?? []).OfType<JsonObject>().Where(volume => volume["hostPath"] is JsonObject))
                {
                    var path = Nodes.Text(Nodes.At(volume, "hostPath", "path")) ?? "(no path)";
                    findings.Add(Finding.Error(Id, Message($"{workload.Label} (volume '{Nodes.Text(volume["name"])}')", path), file.Path));
                }
            }
        }

        return findings;
    }

    private static string Message(string who, string source) =>
        source.Contains("docker.sock", StringComparison.Ordinal)
            ? $"{who} mounts the Docker socket '{source}', which gives it control of the Docker daemon of the host. Remove the mount, or add an entry with a reason to {SecurityPolicy.Path}."
            : $"{who} mounts the host path '{source}'. A host path gives the container access to the machine that runs it. Use a named volume or a path inside the repository, or add an entry with a reason to {SecurityPolicy.Path}.";

    /// <summary>The source of every bind mount of a service, in the short form (<c>source:target:mode</c>) and in the long form.</summary>
    private static IEnumerable<string> BindSources(JsonObject service)
    {
        foreach (var volume in service["volumes"] as JsonArray ?? [])
        {
            string? source = null;

            if (Nodes.Text(volume) is { } text)
            {
                source = ShortSource(text);
            }
            else if (volume is JsonObject entry && Nodes.Text(entry["type"]) is null or "bind")
            {
                source = Nodes.Text(entry["source"]);
            }

            if (source is not null && IsPath(source))
            {
                yield return source;
            }
        }
    }

    private static string? ShortSource(string text)
    {
        var start = DrivePattern().IsMatch(text) ? 2 : 0;
        var colon = text.IndexOf(':', start);
        return colon < 0 ? null : text[..colon];
    }

    /// <summary>A source that names a path. A name such as <c>sqlserver-data</c> is a named volume, which Docker manages.</summary>
    private static bool IsPath(string source) =>
        source.Length > 0 && (source.Contains('/', StringComparison.Ordinal) || source.Contains('\\', StringComparison.Ordinal) || source[0] is '.' or '~' or '$');

    /// <summary>True for a path that leaves the repository: an absolute path, a home path, a variable (which cannot be checked), or a relative path that climbs above the root.</summary>
    private static bool IsHostPath(string composePath, string source)
    {
        if (source[0] is '/' or '~' or '$' or '\\' || DrivePattern().IsMatch(source))
        {
            return true;
        }

        var directory = composePath.Split('/').SkipLast(1).ToList();
        var depth = directory.Count;

        foreach (var segment in source.Replace('\\', '/').Split('/'))
        {
            if (segment == "..")
            {
                depth--;
            }
            else if (segment is not "." and not "")
            {
                depth++;
            }

            if (depth < 0)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// No file holds a secret as plain text: not an <c>ENV</c> or <c>ARG</c> of a Dockerfile, not an environment value of a Compose service or a
/// container, not a Kubernetes Secret, and not a Terraform default or attribute (plan sections 8.8 and 9). A reference to a variable, a
/// file, or a secret store is not a literal, and a finding never shows the value.
/// </summary>
internal sealed class PlaintextSecretRule : SyncSecurityRule
{
    public override string Id => "plaintext-secret";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        var names = new SecretNames(context.Policy.Containers);
        List<Finding> findings = [];

        foreach (var file in context.Dockerfiles)
        {
            foreach (var instruction in file.Instructions.Where(instruction => instruction.Keyword is "ENV" or "ARG"))
            {
                foreach (var (name, _) in DockerfileFile.Assignments(instruction).Where(pair => names.IsSecretName(pair.Name) && SecretNames.IsLiteral(pair.Value)))
                {
                    findings.Add(Finding.Error(Id, $"The {instruction.Keyword} '{name}' holds a secret as plain text, which stays in the image history. Pass it at run time from a secret store.", file.Path, instruction.Line));
                }
            }
        }

        foreach (var file in context.ComposeFiles)
        {
            foreach (var (service, definition) in file.Services)
            {
                var assignments = Assignments(definition["environment"]).Concat(Assignments(Nodes.At(definition, "build", "args")));

                foreach (var (name, _) in assignments.Where(pair => names.IsSecretName(pair.Name) && SecretNames.IsLiteral(pair.Value)))
                {
                    findings.Add(Finding.Error(Id, $"The service '{service}' sets '{name}' to a secret as plain text. Read it from the environment of the host, as '${{{name}}}', or from a file.", file.Path, file.ServiceLine(service)));
                }
            }
        }

        foreach (var file in context.Manifests)
        {
            foreach (var secret in file.Resources.Where(resource => Nodes.Text(resource["kind"]) == "Secret"))
            {
                findings.Add(Finding.Error(Id, $"The Secret '{Nodes.Text(Nodes.At(secret, "metadata", "name")) ?? "(unnamed)"}' is a static Kubernetes Secret in Git. Credentials come from the secret broker, never from a manifest (plan section 8.8).", file.Path));
            }

            foreach (var workload in file.Workloads)
            {
                foreach (var container in workload.Containers)
                {
                    var literals = (container["env"] as JsonArray ?? []).OfType<JsonObject>()
                        .Where(entry => Nodes.Text(entry["name"]) is { } name && names.IsSecretName(name) && SecretNames.IsLiteral(Nodes.Text(entry["value"])));

                    foreach (var entry in literals)
                    {
                        findings.Add(Finding.Error(Id, $"The container '{Nodes.Text(container["name"])}' in {workload.Label} sets '{Nodes.Text(entry["name"])}' to a secret as plain text. Read it from a Secret that the secret broker delivers.", file.Path));
                    }
                }
            }
        }

        foreach (var file in context.TerraformFiles)
        {
            foreach (var variable in file.AllBlocks.Where(block => block.Type == "variable" && block.Labels.Count == 1 && names.IsSecretName(block.Labels[0])))
            {
                if (variable.Attribute("sensitive")?.Value != "true")
                {
                    findings.Add(Finding.Error(Id, $"The variable '{variable.Labels[0]}' holds a secret but is not marked 'sensitive = true', so plans and logs would show it.", file.Path, variable.Line));
                }

                if (variable.Attribute("default") is { Literal: { } literal } fallback && SecretNames.IsLiteral(literal))
                {
                    findings.Add(Finding.Error(Id, $"The variable '{variable.Labels[0]}' has a literal default, which is a secret in Git. Remove the default and pass the value at run time.", file.Path, fallback.Line));
                }
            }

            var attributes = file.Attributes.Concat(file.AllBlocks.Where(block => block.Type != "variable").SelectMany(block => block.Attributes));

            foreach (var attribute in attributes.Where(attribute => names.IsSecretName(attribute.Name) && SecretNames.IsLiteral(attribute.Literal)))
            {
                findings.Add(Finding.Error(Id, $"The attribute '{attribute.Name}' holds a secret as plain text. Use a variable that is marked sensitive, or read it from the secret broker.", file.Path, attribute.Line));
            }
        }

        return findings;
    }

    /// <summary>The names and values of an <c>environment</c> or <c>args</c> entry, in its map form and in its list form.</summary>
    private static IEnumerable<(string Name, string? Value)> Assignments(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject map:
                foreach (var (name, value) in map)
                {
                    yield return (name, Nodes.Scalar(value));
                }

                break;
            case JsonArray list:
                foreach (var entry in list.Select(Nodes.Text).OfType<string>())
                {
                    var equals = entry.IndexOf('=', StringComparison.Ordinal);
                    yield return equals < 0 ? (entry, null) : (entry[..equals], entry[(equals + 1)..]);
                }

                break;
        }
    }
}

/// <summary>
/// A workload that Argo CD deploys keeps to the Pod Security <c>restricted</c> profile and sets what it needs and may use (plan sections 8.12 and 9, and
/// the manifest rules of the repository): requests and limits for CPU and memory, no privilege escalation, no capabilities, and the default seccomp
/// profile. The settings are explicit, so a default of an image or a cluster never decides them.
/// </summary>
internal sealed class ManifestHardeningRule : SyncSecurityRule
{
    private static readonly string[] Sections = ["requests", "limits"];

    private static readonly string[] Resources = ["cpu", "memory"];

    public override string Id => "manifest-hardening";

    protected override IReadOnlyList<Finding> Evaluate(SecurityContext context)
    {
        List<Finding> findings = [];

        foreach (var file in context.Manifests)
        {
            foreach (var workload in file.Workloads)
            {
                foreach (var container in workload.Containers)
                {
                    var where = $"The container '{Nodes.Text(container["name"])}' in {workload.Label}";

                    foreach (var section in Sections)
                    {
                        var missing = Resources.Where(resource => Nodes.At(container, "resources", section, resource) is null).ToList();

                        if (missing.Count > 0)
                        {
                            findings.Add(Finding.Error(Id, $"{where} sets no resource {section} for {string.Join(" and ", missing)}. Set requests and limits, so the scheduler and the quota can plan.", file.Path));
                        }
                    }

                    if (!Nodes.IsFalse(Nodes.At(container, "securityContext", "allowPrivilegeEscalation")))
                    {
                        findings.Add(Finding.Error(Id, $"{where} does not set 'allowPrivilegeEscalation: false'.", file.Path));
                    }

                    var dropped = Nodes.At(container, "securityContext", "capabilities", "drop") as JsonArray ?? [];

                    if (!dropped.Select(Nodes.Text).Any(capability => string.Equals(capability, "ALL", StringComparison.OrdinalIgnoreCase)))
                    {
                        findings.Add(Finding.Error(Id, $"{where} does not drop every capability. Set 'capabilities: {{ drop: [ALL] }}', and add back only what it needs.", file.Path));
                    }

                    var seccomp = Nodes.Text(Nodes.At(container, "securityContext", "seccompProfile", "type") ?? Nodes.At(workload.PodSpec, "securityContext", "seccompProfile", "type"));

                    if (seccomp is not ("RuntimeDefault" or "Localhost"))
                    {
                        findings.Add(Finding.Error(Id, $"{where} does not set a seccomp profile. Set 'seccompProfile: {{ type: RuntimeDefault }}' in the container or in the pod 'securityContext'.", file.Path));
                    }
                }
            }
        }

        return findings;
    }
}
