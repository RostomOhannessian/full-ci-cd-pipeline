using Governance.Auditor.Common;
using Governance.Auditor.Security;
using Governance.Auditor.Tests.Support;
using Xunit;
using static Governance.Auditor.Tests.Support.ContainerSamples;

namespace Governance.Auditor.Tests;

public sealed class ContainerRuleTests
{
    private static readonly string[] AllRules =
    [
        "container-parse", "image-pinning", "container-user", "container-privileges", "host-mounts", "plaintext-secret", "manifest-hardening", "terraform-pinning",
    ];

    private static readonly (string Path, string Content)[] CleanFiles =
    [
        (DockerfilePath, Dockerfile), (ComposePath, Compose), (ManifestPath, Manifest), (TerraformPath, Terraform), (LockPath, "# the provider lock file"),
    ];

    private static Task<IReadOnlyList<Finding>> RunAsync(string rule, string path, string content) => ContainerSamples.RunAsync(rule, (path, content));

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task Conforming_container_manifest_and_terraform_files_pass_every_rule()
    {
        foreach (var rule in AllRules)
        {
            Assert.Empty(await ContainerSamples.RunAsync(rule, CleanFiles));
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_repository_without_any_of_these_files_passes_every_rule()
    {
        foreach (var rule in AllRules)
        {
            Assert.Empty(await ContainerSamples.RunAsync(rule));
        }
    }

    // Parsing.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData(ComposePath, "services:\n  db: [unclosed")]
    [InlineData(ManifestPath, "kind: Deployment\n  bad: indentation: here")]
    [InlineData(TerraformPath, "terraform {\n  required_version = \"~> 1.14\"\n")]
    public async Task A_file_that_cannot_be_read_is_reported_and_not_skipped(string path, string content)
    {
        var findings = await RunAsync("container-parse", path, content);

        var finding = Assert.Single(findings);
        Assert.Equal(path, finding.Path);
        Assert.Equal(Severity.Error, finding.Severity);
    }

    // Image pinning.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("mcr.microsoft.com/dotnet/sdk:10.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "mcr.microsoft.com/dotnet/sdk:10.0 AS build", "is not pinned by digest")]
    [InlineData("mcr.microsoft.com/dotnet/sdk:10.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "mcr.microsoft.com/dotnet/sdk AS build", "is not pinned by digest")]
    [InlineData("mcr.microsoft.com/dotnet/sdk:10.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "mcr.microsoft.com/dotnet/sdk:latest AS build", "uses the tag 'latest'")]
    [InlineData("mcr.microsoft.com/dotnet/sdk:10.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "mcr.microsoft.com/dotnet/sdk:latest@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "uses the tag 'latest'")]
    [InlineData("mcr.microsoft.com/dotnet/sdk:10.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS build", "mcr.microsoft.com/dotnet/sdk:10.0@sha256:abc AS build", "is not pinned by digest")]
    public async Task A_dockerfile_base_image_without_a_digest_or_with_the_latest_tag_is_rejected(string find, string replace, string expected)
    {
        var findings = await RunAsync("image-pinning", DockerfilePath, Mutate(Dockerfile, find, replace));

        var finding = Assert.Single(findings);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Equal(2, finding.Line);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_dockerfile_stage_may_start_from_an_earlier_stage_or_from_scratch_but_not_from_an_unknown_variable()
    {
        var chained = Mutate(Dockerfile, "COPY --from=build /app /app", "FROM build AS test\nFROM scratch AS empty\nFROM ${RUNTIME}\nCOPY --from=build /app /app");
        var unknown = Mutate(Dockerfile, "FROM ${RUNTIME}", "FROM ${ELSEWHERE}");

        var chainedFindings = await RunAsync("image-pinning", DockerfilePath, chained);
        var unknownFindings = await RunAsync("image-pinning", DockerfilePath, unknown);

        Assert.Empty(chainedFindings);
        Assert.Contains("is a variable, so its digest cannot be checked", Assert.Single(unknownFindings).Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_build_argument_with_an_unpinned_default_is_rejected_where_the_stage_uses_it()
    {
        var findings = await RunAsync("image-pinning", DockerfilePath, Mutate(Dockerfile, $"ARG RUNTIME=mcr.microsoft.com/dotnet/aspnet:10.0{Digest}", "ARG RUNTIME=mcr.microsoft.com/dotnet/aspnet:10.0"));

        var finding = Assert.Single(findings);
        Assert.Contains("'${RUNTIME}'", finding.Message, StringComparison.Ordinal);
        Assert.Contains("is not pinned by digest", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("example/db:1.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "example/db:1.0", "is not pinned by digest")]
    [InlineData("example/db:1.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "example/db:latest", "uses the tag 'latest'")]
    public async Task A_compose_service_image_without_a_digest_or_with_the_latest_tag_is_rejected_with_the_line_of_the_service(string find, string replace, string expected)
    {
        var findings = await RunAsync("image-pinning", ComposePath, Mutate(Compose, find, replace));

        var finding = Assert.Single(findings);
        Assert.Contains("of the service 'db'", finding.Message, StringComparison.Ordinal);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Equal(3, finding.Line);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_manifest_container_and_init_container_image_without_a_digest_is_rejected()
    {
        var manifest = Mutate(Manifest, $"ghcr.io/example/catalog-api{Digest}", "ghcr.io/example/catalog-api:1.0")
            .Replace("      containers:", "      initContainers:\n        - name: wait\n          image: busybox\n      containers:", StringComparison.Ordinal);

        var findings = await RunAsync("image-pinning", ManifestPath, manifest);

        Assert.Equal(2, findings.Count);
        Assert.Contains(findings, finding => finding.Message.Contains("container 'api' in Deployment 'catalog-api'", StringComparison.Ordinal));
        Assert.Contains(findings, finding => finding.Message.Contains("container 'wait'", StringComparison.Ordinal));
    }

    // The user.
    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    public async Task A_dockerfile_whose_final_stage_sets_no_user_runs_as_root_and_is_rejected()
    {
        var findings = await RunAsync("container-user", DockerfilePath, Mutate(Dockerfile, "USER app\n", string.Empty));

        var finding = Assert.Single(findings);
        Assert.Contains("sets no USER", finding.Message, StringComparison.Ordinal);
        Assert.Equal(7, finding.Line);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("USER root")]
    [InlineData("USER 0")]
    [InlineData("USER 0:0")]
    [InlineData("USER ROOT:root")]
    public async Task A_dockerfile_that_ends_as_root_is_rejected_at_the_user_line(string user)
    {
        var findings = await RunAsync("container-user", DockerfilePath, Mutate(Dockerfile, "USER app", user));

        var finding = Assert.Single(findings);
        Assert.Contains("runs as", finding.Message, StringComparison.Ordinal);
        Assert.Equal(11, finding.Line);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("USER 10001")]
    [InlineData("USER app:app")]
    [InlineData("USER $APP_UID")]
    public async Task A_dockerfile_with_a_non_root_user_or_a_user_variable_passes(string user)
    {
        Assert.Empty(await RunAsync("container-user", DockerfilePath, Mutate(Dockerfile, "USER app", user)));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_final_stage_inherits_the_user_of_the_stage_it_starts_from_and_a_later_root_overrides_it()
    {
        var inherited = Text("""
            FROM base@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS runtime
            USER app
            FROM runtime AS final
            COPY . .
            """);
        var overridden = inherited.Replace("COPY . .", "USER root", StringComparison.Ordinal);

        Assert.Empty(await RunAsync("container-user", DockerfilePath, inherited));
        Assert.Contains("runs as 'root'", Assert.Single(await RunAsync("container-user", DockerfilePath, overridden)).Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task The_exception_of_the_policy_covers_the_dockerfile_it_names_and_no_other()
    {
        var rootless = Mutate(Dockerfile, "USER app\n", string.Empty);

        var named = await ContainerSamples.RunWithPolicyAsync("container-user", "path: .devcontainer/Dockerfile", $"path: {DockerfilePath}", (DockerfilePath, rootless));
        var other = await ContainerSamples.RunAsync("container-user", (DockerfilePath, rootless));

        Assert.Empty(named);
        Assert.Single(other);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("        runAsNonRoot: true\n", "", "does not set 'runAsNonRoot: true'")]
    [InlineData("runAsNonRoot: true", "runAsNonRoot: false", "does not set 'runAsNonRoot: true'")]
    [InlineData("runAsNonRoot: true", "runAsNonRoot: true\n        runAsUser: 0", "runs as user 0")]
    public async Task A_workload_that_may_run_as_root_is_rejected(string find, string replace, string expected)
    {
        var findings = await RunAsync("container-user", ManifestPath, Mutate(Manifest, find, replace));

        var finding = Assert.Single(findings);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Contains("container 'api' in Deployment 'catalog-api'", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_container_may_set_run_as_non_root_instead_of_the_pod()
    {
        var manifest = Mutate(Manifest, "      securityContext:\n        runAsNonRoot: true\n        seccompProfile:", "      securityContext:\n        seccompProfile:")
            .Replace("            allowPrivilegeEscalation: false", "            runAsNonRoot: true\n            allowPrivilegeEscalation: false", StringComparison.Ordinal);

        Assert.Empty(await RunAsync("container-user", ManifestPath, manifest));
    }

    // Privileges.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("    security_opt:", "    privileged: true\n    security_opt:", "privileged mode")]
    [InlineData("    security_opt:", "    network_mode: host\n    security_opt:", "'network_mode: host'")]
    [InlineData("    security_opt:", "    pid: host\n    security_opt:", "'pid: host'")]
    [InlineData("    security_opt:", "    ipc: host\n    security_opt:", "'ipc: host'")]
    public async Task A_compose_service_in_privileged_mode_or_in_a_host_namespace_is_rejected(string find, string replace, string expected)
    {
        var findings = await RunAsync("container-privileges", ComposePath, Mutate(Compose, find, replace));

        var finding = Assert.Single(findings);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Equal(3, finding.Line);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("      containers:", "      hostNetwork: true\n      containers:", "'hostNetwork: true'")]
    [InlineData("      containers:", "      hostPID: true\n      containers:", "'hostPID: true'")]
    [InlineData("            allowPrivilegeEscalation: false", "            privileged: true\n            allowPrivilegeEscalation: false", "privileged mode")]
    public async Task A_workload_in_privileged_mode_or_in_a_host_namespace_is_rejected(string find, string replace, string expected)
    {
        var findings = await RunAsync("container-privileges", ManifestPath, Mutate(Manifest, find, replace));

        Assert.Contains(expected, Assert.Single(findings).Message, StringComparison.Ordinal);
    }

    // Host mounts.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("- /var/run/docker.sock:/var/run/docker.sock", "mounts the Docker socket '/var/run/docker.sock'")]
    [InlineData("- /etc:/host-etc:ro", "mounts the host path '/etc'")]
    [InlineData("- ~/data:/data", "mounts the host path '~/data'")]
    [InlineData("- ${HOME}/data:/data", "mounts the host path '${HOME}/data'")]
    [InlineData("- C:\\data:/data", "mounts the host path 'C:\\data'")]
    [InlineData("- ../../outside:/data", "mounts the host path '../../outside'")]
    [InlineData("- type: bind\n        source: /srv\n        target: /data", "mounts the host path '/srv'")]
    public async Task A_compose_bind_mount_of_a_host_path_or_the_docker_socket_is_rejected(string mount, string expected)
    {
        var findings = await RunAsync("host-mounts", ComposePath, Mutate(Compose, "- db-data:/var/lib/db", mount));

        var finding = Assert.Single(findings);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Equal(3, finding.Line);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("- db-data:/var/lib/db")]
    [InlineData("- ./config:/config")]
    [InlineData("- ..:/repo:ro")]
    [InlineData("- ../data:/data")]
    [InlineData("- type: volume\n        source: db-data\n        target: /data")]
    [InlineData("- /var/lib/anonymous")]
    public async Task A_named_volume_an_anonymous_volume_and_a_path_inside_the_repository_pass(string mount)
    {
        var compose = Mutate(Compose, "- db-data:/var/lib/db", mount);

        Assert.Empty(await RunAsync("host-mounts", "tools/lint/compose.yaml", compose));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_path_that_climbs_above_the_root_of_the_repository_is_a_host_path()
    {
        var compose = Mutate(Compose, "- db-data:/var/lib/db", "- ../../../elsewhere:/data");

        Assert.Single(await RunAsync("host-mounts", "tools/lint/compose.yaml", compose));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_host_mount_exception_names_one_file_one_service_and_one_source()
    {
        const string socket = "- /var/run/docker.sock:/var/run/docker.sock";
        var compose = Mutate(Compose, "- db-data:/var/lib/db", socket);
        var exception = "path: tools/lint/compose.yaml\n      service: linux-tests\n      source: /var/run/docker.sock";

        var exact = await ContainerSamples.RunWithPolicyAsync("host-mounts", exception, $"path: {ComposePath}\n      service: db\n      source: /var/run/docker.sock", (ComposePath, compose));
        var otherService = await ContainerSamples.RunWithPolicyAsync("host-mounts", exception, $"path: {ComposePath}\n      service: web\n      source: /var/run/docker.sock", (ComposePath, compose));
        var otherSource = await ContainerSamples.RunWithPolicyAsync("host-mounts", exception, $"path: {ComposePath}\n      service: db\n      source: /var/run/other.sock", (ComposePath, compose));
        var otherFile = await ContainerSamples.RunAsync("host-mounts", (ComposePath, compose));

        Assert.Empty(exact);
        Assert.Single(otherService);
        Assert.Single(otherSource);
        Assert.Single(otherFile);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    public async Task A_manifest_host_path_volume_is_rejected()
    {
        var manifest = Mutate(Manifest, "      containers:", "      volumes:\n        - name: socket\n          hostPath:\n            path: /var/run/docker.sock\n      containers:");

        var finding = Assert.Single(await RunAsync("host-mounts", ManifestPath, manifest));

        Assert.Contains("(volume 'socket') mounts the Docker socket", finding.Message, StringComparison.Ordinal);
    }

    // Plaintext secrets.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-001")]
    [InlineData("ENV DB_PASSWORD=hunter2", "The ENV 'DB_PASSWORD'")]
    [InlineData("ENV API_KEY \"example-key\"", "The ENV 'API_KEY'")]
    [InlineData("ARG REGISTRY_TOKEN=example-token", "The ARG 'REGISTRY_TOKEN'")]
    [InlineData("ENV OK=1 CLIENT_SECRET='example'", "The ENV 'CLIENT_SECRET'")]
    public async Task A_dockerfile_env_or_arg_that_holds_a_secret_as_plain_text_is_rejected_without_showing_it(string instruction, string expected)
    {
        var findings = await RunAsync("plaintext-secret", DockerfilePath, Mutate(Dockerfile, "COPY --from=build /app /app", $"{instruction}\nCOPY --from=build /app /app"));

        var finding = Assert.Single(findings);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
        Assert.Equal(10, finding.Line);
        Assert.DoesNotContain("hunter2", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("example-key", finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("ARG REGISTRY_TOKEN")]
    [InlineData("ARG REGISTRY_TOKEN=${TOKEN_FROM_CI}")]
    [InlineData("ENV TOKEN_FILE=/run/secrets/token")]
    [InlineData("ENV TOKEN_LIFETIME=300")]
    [InlineData("ENV TOKEN_ENDPOINT=https://login.example.com/token")]
    [InlineData("ENV PASSWORD_REQUIRED=true")]
    public async Task A_secret_name_with_no_literal_value_passes(string instruction)
    {
        Assert.Empty(await RunAsync("plaintext-secret", DockerfilePath, Mutate(Dockerfile, "COPY --from=build /app /app", $"{instruction}\nCOPY --from=build /app /app")));
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-001")]
    [InlineData("DB_PASSWORD: ${DB_PASSWORD:?Run bootstrap}", "DB_PASSWORD: hunter2")]
    [InlineData("DB_PASSWORD: ${DB_PASSWORD:?Run bootstrap}", "DB_PASSWORD: \"hunter2\"")]
    [InlineData("    environment:\n      DB_PASSWORD: ${DB_PASSWORD:?Run bootstrap}", "    environment:\n      - DB_PASSWORD=hunter2")]
    public async Task A_compose_environment_value_that_is_a_secret_as_plain_text_is_rejected_in_both_forms(string find, string replace)
    {
        var compose = Mutate(Compose, find, replace);
        compose = compose.Contains("- DB_PASSWORD=", StringComparison.Ordinal) ? compose.Replace("      DB_PASSWORD_FILE: /run/secrets/db\n      ACCEPT_EULA: \"Y\"\n", string.Empty, StringComparison.Ordinal) : compose;

        var findings = await RunAsync("plaintext-secret", ComposePath, compose);

        var finding = Assert.Single(findings);
        Assert.Contains("sets 'DB_PASSWORD' to a secret as plain text", finding.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", finding.Message, StringComparison.Ordinal);
        Assert.Equal(3, finding.Line);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_compose_build_argument_that_is_a_secret_as_plain_text_is_rejected()
    {
        var compose = Mutate(Compose, "    volumes:\n      - db-data", "    build:\n      context: .\n      args:\n        NPM_TOKEN: example-token\n    volumes:\n      - db-data");

        var finding = Assert.Single(await RunAsync("plaintext-secret", ComposePath, compose));

        Assert.Contains("'NPM_TOKEN'", finding.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-001")]
    public async Task A_static_kubernetes_secret_and_a_literal_secret_in_a_container_environment_are_rejected()
    {
        var secret = Text("""
            apiVersion: v1
            kind: Secret
            metadata:
              name: catalog-db
            stringData:
              password: example
            """);
        var literal = Mutate(Manifest, "            - name: DB_PASSWORD\n              valueFrom:\n                secretKeyRef:\n                  name: catalog-db\n                  key: password", "            - name: DB_PASSWORD\n              value: example");

        var secrets = await RunAsync("plaintext-secret", "k8s/apps/catalog/base/secret.yaml", secret);
        var literals = await RunAsync("plaintext-secret", ManifestPath, literal);

        Assert.Contains("static Kubernetes Secret in Git", Assert.Single(secrets).Message, StringComparison.Ordinal);
        Assert.Contains("sets 'DB_PASSWORD' to a secret as plain text", Assert.Single(literals).Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-001")]
    public async Task A_terraform_secret_variable_needs_the_sensitive_flag_and_no_literal_default_and_a_literal_attribute_is_rejected()
    {
        var notSensitive = Mutate(Terraform, "  sensitive = true\n", string.Empty);
        var withDefault = Mutate(Terraform, "  sensitive = true\n", "  sensitive = true\n  default   = \"example\"\n");
        var attribute = Mutate(Terraform, "module \"local\" {", "locals {\n  api_token = \"example-token\"\n}\n\nmodule \"local\" {");
        var variables = "admin_password = \"example\"\n";

        var notSensitiveFindings = await ContainerSamples.RunAsync("plaintext-secret", (TerraformPath, notSensitive));
        var withDefaultFindings = await ContainerSamples.RunAsync("plaintext-secret", (TerraformPath, withDefault));
        var attributeFindings = await ContainerSamples.RunAsync("plaintext-secret", (TerraformPath, attribute));
        var variableFileFindings = await ContainerSamples.RunAsync("plaintext-secret", (StackDirectory + "/dev.tfvars", variables));

        Assert.Contains("not marked 'sensitive = true'", Assert.Single(notSensitiveFindings).Message, StringComparison.Ordinal);
        Assert.Contains("has a literal default", Assert.Single(withDefaultFindings).Message, StringComparison.Ordinal);
        Assert.Contains("The attribute 'api_token'", Assert.Single(attributeFindings).Message, StringComparison.Ordinal);
        Assert.Contains("The attribute 'admin_password'", Assert.Single(variableFileFindings).Message, StringComparison.Ordinal);
    }

    // Hardening.
    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [Trait("Requirement", "REQ-SEC-007")]
    [InlineData("          resources:\n            requests: { cpu: 100m, memory: 128Mi }\n            limits: { cpu: 500m, memory: 256Mi }\n", "", "sets no resource requests for cpu and memory", 2)]
    [InlineData("limits: { cpu: 500m, memory: 256Mi }", "limits: { cpu: 500m }", "sets no resource limits for memory", 1)]
    [InlineData("requests: { cpu: 100m, memory: 128Mi }", "requests: { memory: 128Mi }", "sets no resource requests for cpu", 1)]
    [InlineData("            allowPrivilegeEscalation: false\n", "", "does not set 'allowPrivilegeEscalation: false'", 1)]
    [InlineData("            allowPrivilegeEscalation: false", "            allowPrivilegeEscalation: true", "does not set 'allowPrivilegeEscalation: false'", 1)]
    [InlineData("drop: [ALL]", "drop: [NET_RAW]", "does not drop every capability", 1)]
    [InlineData("        seccompProfile:\n          type: RuntimeDefault\n", "", "does not set a seccomp profile", 1)]
    [InlineData("type: RuntimeDefault", "type: Unconfined", "does not set a seccomp profile", 1)]
    public async Task A_workload_that_leaves_out_a_hardening_setting_is_rejected(string find, string replace, string expected, int count)
    {
        var findings = await RunAsync("manifest-hardening", ManifestPath, Mutate(Manifest, find, replace));

        Assert.Equal(count, findings.Count);
        Assert.Contains(findings, finding => finding.Message.Contains(expected, StringComparison.Ordinal));
        Assert.All(findings, finding => Assert.Contains("container 'api' in Deployment 'catalog-api'", finding.Message, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task Every_workload_kind_is_checked_and_a_resource_that_is_no_workload_is_not()
    {
        var bare = Text("""
            apiVersion: batch/v1
            kind: CronJob
            metadata:
              name: nightly
            spec:
              jobTemplate:
                spec:
                  template:
                    spec:
                      containers:
                        - name: job
                          image: example/job:1.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef
            ---
            apiVersion: v1
            kind: Service
            metadata:
              name: catalog
            spec:
              ports:
                - port: 80
            """);

        var findings = await RunAsync("manifest-hardening", ManifestPath, bare);

        Assert.All(findings, finding => Assert.Contains("CronJob 'nightly'", finding.Message, StringComparison.Ordinal));
        Assert.Equal(5, findings.Count);
    }

    // Terraform.
    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_stack_needs_a_required_version_and_a_committed_lock_file()
    {
        var withoutVersion = Mutate(Terraform, "  required_version = \"~> 1.14\"\n", string.Empty);

        var noVersion = await ContainerSamples.RunAsync("terraform-pinning", (TerraformPath, withoutVersion), (LockPath, "# lock"));
        var noLock = await ContainerSamples.RunAsync("terraform-pinning", (TerraformPath, Terraform));
        var module = await ContainerSamples.RunAsync("terraform-pinning", ("infra/terraform/modules/network/main.tf", withoutVersion));

        Assert.Contains("sets no 'required_version'", Assert.Single(noVersion).Message, StringComparison.Ordinal);
        Assert.Contains("no committed '.terraform.lock.hcl'", Assert.Single(noLock).Message, StringComparison.Ordinal);
        Assert.Empty(module);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("      version = \"~> 3.0\"\n", "", "has no version constraint")]
    [InlineData("version = \"~> 3.0\"", "version = \">= 3.0\"", "has the open constraint '>= 3.0'")]
    [InlineData("version = \"~> 3.0\"", "version = \">= 3.0, < 4.0\"", null)]
    [InlineData("version = \"~> 3.0\"", "version = \"3.0.1\"", null)]
    [InlineData("kubernetes = {\n      source  = \"hashicorp/kubernetes\"\n      version = \"~> 3.0\"\n    }", "kubernetes = \">= 3.0\"", "has the open constraint")]
    [InlineData("kubernetes = {\n      source  = \"hashicorp/kubernetes\"\n      version = \"~> 3.0\"\n    }", "kubernetes = \"~> 3.0\"", null)]
    public async Task A_provider_needs_a_version_constraint_with_an_upper_bound(string find, string replace, string? expected)
    {
        var findings = await ContainerSamples.RunAsync("terraform-pinning", (TerraformPath, Mutate(Terraform, find, replace)), (LockPath, "# lock"));

        if (expected is null)
        {
            Assert.Empty(findings);
            return;
        }

        var finding = Assert.Single(findings);
        Assert.Contains("The provider 'kubernetes'", finding.Message, StringComparison.Ordinal);
        Assert.Contains(expected, finding.Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Requirement", "REQ-CI-002")]
    [InlineData("  version = \"~> 6.0\"\n", "", "has no version constraint")]
    [InlineData("version = \"~> 6.0\"", "version = \">= 6.0\"", "has the open constraint")]
    [InlineData("?ref=v1.2.3", "", "from Git without a commit or a version tag")]
    [InlineData("?ref=v1.2.3", "?ref=main", "from Git without a commit or a version tag")]
    [InlineData("?ref=v1.2.3", "?ref=0123456789abcdef0123456789abcdef01234567", null)]
    [InlineData("?ref=v1.2.3", "?ref=1.4.0", null)]
    public async Task A_module_from_a_registry_or_from_git_needs_a_pinned_version_and_a_module_in_the_repository_needs_none(string find, string replace, string? expected)
    {
        var findings = await ContainerSamples.RunAsync("terraform-pinning", (TerraformPath, Mutate(Terraform, find, replace)), (LockPath, "# lock"));

        if (expected is null)
        {
            Assert.Empty(findings);
            return;
        }

        Assert.Contains(expected, Assert.Single(findings).Message, StringComparison.Ordinal);
    }

    // The policy.
    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_policy_exception_without_a_reason_or_a_pattern_that_is_not_valid_is_refused()
    {
        using var noReason = RepositoryOf();
        noReason.Add(SecuritySamples.PolicyPath, Mutate(noReason.Read(SecuritySamples.PolicyPath), "      reason: The Dev Container is a developer tool", "      reason: ' '\n      #"));
        using var badName = RepositoryOf();
        badName.Add(SecuritySamples.PolicyPath, Mutate(badName.Read(SecuritySamples.PolicyPath), "secret-names: ['password'", "secret-names: ['(unclosed', 'password'"));

        var reason = await Assert.ThrowsAsync<GovernanceException>(() => SecuritySamples.RunAsync(noReason, "image-pinning"));
        var name = await Assert.ThrowsAsync<GovernanceException>(() => SecuritySamples.RunAsync(badName, "image-pinning"));

        Assert.Contains("every exception in 'containers' needs a reason", reason.Message, StringComparison.Ordinal);
        Assert.Contains("secret name '(unclosed'", name.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task A_policy_without_the_containers_section_is_refused_so_no_rule_can_pass_by_reading_nothing()
    {
        using var repository = RepositoryOf();
        var policy = repository.Read(SecuritySamples.PolicyPath);
        repository.Add(SecuritySamples.PolicyPath, policy[..policy.IndexOf("containers:", StringComparison.Ordinal)]);

        var exception = await Assert.ThrowsAsync<GovernanceException>(() => SecuritySamples.RunAsync(repository, "image-pinning"));

        Assert.Contains("does not have the expected shape", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task Every_new_rule_is_registered_once_under_its_own_name()
    {
        var ids = SecurityAuditor.AllRules.Select(rule => rule.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(AllRules, rule => Assert.Contains(rule, ids));

        var unknown = await Assert.ThrowsAsync<GovernanceException>(() => ContainerSamples.RunAsync("image-pinnng"));
        Assert.Contains("Unknown rule 'image-pinnng'", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "REQ-CI-002")]
    public async Task This_repository_passes_every_container_rule_and_only_the_two_reasoned_exceptions_of_the_policy_let_it_pass()
    {
        var arguments = AllRules.SelectMany(rule => new[] { "--rule", rule }).Prepend("security").ToArray();

        var result = await CliRunner.RunOnRealRepositoryAsync(arguments);

        Assert.True(result.ExitCode == 0, result.Output + result.Error);
        Assert.DoesNotContain("warning [", result.Output, StringComparison.Ordinal);

        using var repository = new TestRepository()
            .CopyFromRepository(SecuritySamples.PolicyPath)
            .CopyFromRepository("compose.yaml")
            .CopyFromRepository("tools/lint/compose.yaml")
            .CopyFromRepository(".devcontainer/Dockerfile");
        var policy = repository.Read(SecuritySamples.PolicyPath);
        repository.Add(SecuritySamples.PolicyPath, policy[..policy.IndexOf("  allowed-root-users:", StringComparison.Ordinal)] + "  allowed-root-users: []\n  allowed-host-mounts: []\n");

        var rootUser = Assert.Single(await SecuritySamples.RunAsync(repository, "container-user"));
        var hostMount = Assert.Single(await SecuritySamples.RunAsync(repository, "host-mounts"));
        var others = await Task.WhenAll(AllRules.Except(["container-user", "host-mounts"]).Select(rule => SecuritySamples.RunAsync(repository, rule)));

        Assert.Equal(".devcontainer/Dockerfile", rootUser.Path);
        Assert.Equal("tools/lint/compose.yaml", hostMount.Path);
        Assert.Contains("service 'linux-tests'", hostMount.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Docker socket", hostMount.Message, StringComparison.Ordinal);
        Assert.All(others, Assert.Empty);
    }
}
