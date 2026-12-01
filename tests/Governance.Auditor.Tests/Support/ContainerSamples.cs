using Governance.Auditor.Common;

namespace Governance.Auditor.Tests.Support;

/// <summary>
/// Conforming files for the container, manifest, and Terraform rules, and the helpers that run a rule over a few files. Each violating test changes one thing
/// in a conforming file, so a failure points at one cause. The text is built here, and not read from a file that matches the globs of the policy, so
/// the rules never read it as a file of this repository.
/// </summary>
internal static class ContainerSamples
{
    public const string Digest = "@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public const string DockerfilePath = "Dockerfile";

    public const string ComposePath = "compose.yaml";

    public const string ManifestPath = "k8s/apps/catalog/base/deployment.yaml";

    public const string StackDirectory = "infra/terraform/stacks/kind";

    public const string TerraformPath = StackDirectory + "/main.tf";

    public const string LockPath = StackDirectory + "/.terraform.lock.hcl";

    /// <summary>A multi-stage Dockerfile that every container rule accepts: pinned stages, a build argument with a pinned default, and a non-root user.</summary>
    public static readonly string Dockerfile = Text($$"""
        ARG RUNTIME=mcr.microsoft.com/dotnet/aspnet:10.0{{Digest}}
        FROM mcr.microsoft.com/dotnet/sdk:10.0{{Digest}} AS build
        WORKDIR /src
        COPY . .
        RUN dotnet publish -o /app

        FROM ${RUNTIME}
        ENV DOTNET_NOLOGO=1 \
            ASPNETCORE_URLS=http://+:8080
        COPY --from=build /app /app
        USER app
        ENTRYPOINT ["dotnet", "/app/Api.dll"]
        """);

    /// <summary>A Compose file that every container rule accepts: a pinned image, a reference for the secret, a named volume, and a mount of a file inside the repository.</summary>
    public static readonly string Compose = Text($$"""
        name: sample
        services:
          db:
            image: example/db:1.0{{Digest}}
            environment:
              DB_PASSWORD: ${DB_PASSWORD:?Run bootstrap}
              DB_PASSWORD_FILE: /run/secrets/db
              ACCEPT_EULA: "Y"
            volumes:
              - db-data:/var/lib/db
              - ./config/db.conf:/etc/db.conf:ro
            security_opt:
              - no-new-privileges:true
        volumes:
          db-data:
        """);

    /// <summary>A Deployment that every manifest rule accepts, in the Pod Security restricted profile.</summary>
    public static readonly string Manifest = Text($$"""
        apiVersion: apps/v1
        kind: Deployment
        metadata:
          name: catalog-api
        spec:
          template:
            spec:
              securityContext:
                runAsNonRoot: true
                seccompProfile:
                  type: RuntimeDefault
              containers:
                - name: api
                  image: ghcr.io/example/catalog-api{{Digest}}
                  env:
                    - name: DB_PASSWORD
                      valueFrom:
                        secretKeyRef:
                          name: catalog-db
                          key: password
                  resources:
                    requests: { cpu: 100m, memory: 128Mi }
                    limits: { cpu: 500m, memory: 256Mi }
                  securityContext:
                    allowPrivilegeEscalation: false
                    capabilities:
                      drop: [ALL]
        """);

    /// <summary>A Terraform stack that every Terraform rule accepts, with its lock file at <see cref="LockPath"/>.</summary>
    public static readonly string Terraform = Text("""
        terraform {
          required_version = "~> 1.14"

          required_providers {
            kubernetes = {
              source  = "hashicorp/kubernetes"
              version = "~> 3.0"
            }
          }
        }

        variable "admin_password" {
          type      = string
          sensitive = true
        }

        module "registry" {
          source  = "example/network/aws"
          version = "~> 6.0"
        }

        module "pinned_git" {
          source = "git::https://example.com/org/modules.git//network?ref=v1.2.3"
        }

        module "local" {
          source = "../../modules/local"
        }
        """);

    /// <summary>Normalizes line endings, because a source file may have CRLF on Windows and every test must see the same lines.</summary>
    public static string Text(string text) => text.ReplaceLineEndings("\n");

    /// <summary>Replaces text and fails when the text is not there, so a typo cannot make a test vacuous.</summary>
    public static string Mutate(string text, string find, string replace)
    {
        if (!text.Contains(find, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The sample does not contain '{find}'.");
        }

        return text.Replace(find, replace, StringComparison.Ordinal);
    }

    /// <summary>Runs one rule over a repository that holds the real policy and the given files.</summary>
    public static async Task<IReadOnlyList<Finding>> RunAsync(string rule, params (string Path, string Content)[] files)
    {
        using var repository = RepositoryOf(files);
        return await SecuritySamples.RunAsync(repository, rule);
    }

    public static TestRepository RepositoryOf(params (string Path, string Content)[] files)
    {
        var repository = SecuritySamples.RepositoryWithPolicy();

        foreach (var (path, content) in files)
        {
            repository.Add(path, content);
        }

        return repository;
    }

    /// <summary>The same repository with its policy changed by one replacement, which fails when the text is not in the policy.</summary>
    public static async Task<IReadOnlyList<Finding>> RunWithPolicyAsync(string rule, string find, string replace, params (string Path, string Content)[] files)
    {
        using var repository = RepositoryOf(files);
        repository.Add(SecuritySamples.PolicyPath, Mutate(repository.Read(SecuritySamples.PolicyPath), find, replace));
        return await SecuritySamples.RunAsync(repository, rule);
    }
}
