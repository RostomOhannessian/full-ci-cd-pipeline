using Governance.Auditor.Common;

namespace Governance.Auditor.BlastRadius;

/// <summary>
/// Reads the files of a change at the two ends of it, for the rules that judge what a change does and not only where it is. A file that is
/// not there, because the change adds it or deletes it, gives null. Everything else that goes wrong is an error of the tool, so a rule never
/// passes because Git could not answer.
/// </summary>
internal abstract class ChangeContent
{
    /// <summary>True when the change has a base, so a rule can compare the two ends of a file.</summary>
    public abstract bool HasBase { get; }

    /// <summary>The file at the end of the change, or null when it does not exist there.</summary>
    public abstract Task<string?> ReadHeadAsync(string path, CancellationToken cancellationToken);

    /// <summary>The file where the change branched off, or null when it did not exist then, or when the change has no base.</summary>
    public abstract Task<string?> ReadBaseAsync(string path, CancellationToken cancellationToken);

    /// <summary>The working tree, for a list of paths and for <c>--all-files</c>, where there is no base to compare with.</summary>
    public static ChangeContent FromWorkingTree(RepositoryFiles files) => new WorkingTreeContent(files);

    /// <summary>The commits of a range, read through Git with a plain argument list.</summary>
    public static ChangeContent FromGit(IProcessRunner processes, string root, string baseReference, string head) => new GitContent(processes, root, baseReference, head);

    private sealed class WorkingTreeContent(RepositoryFiles files) : ChangeContent
    {
        public override bool HasBase => false;

        public override Task<string?> ReadHeadAsync(string path, CancellationToken cancellationToken) =>
            Task.FromResult(files.FileExists(path) ? files.ReadAllText(path) : null);

        public override Task<string?> ReadBaseAsync(string path, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class GitContent(IProcessRunner processes, string root, string baseReference, string head) : ChangeContent
    {
        private string? _mergeBase;

        public override bool HasBase => true;

        public override Task<string?> ReadHeadAsync(string path, CancellationToken cancellationToken) => ReadAsync(head, path, cancellationToken);

        public override async Task<string?> ReadBaseAsync(string path, CancellationToken cancellationToken)
        {
            _mergeBase ??= await MergeBaseAsync(cancellationToken);
            return await ReadAsync(_mergeBase, path, cancellationToken);
        }

        /// <summary>The commit where the change branched off, which is what a three-dot diff compares with.</summary>
        private async Task<string> MergeBaseAsync(CancellationToken cancellationToken)
        {
            var result = await processes.RunAsync(new ProcessRequest("git", ["merge-base", baseReference, head], root), cancellationToken);

            return result.Succeeded && result.StandardOutput.Trim() is { Length: > 0 } commit
                ? commit
                : throw new GovernanceException($"Git could not find where {head} branched off {baseReference}. Fetch the full history first. {result.StandardError.Trim()}");
        }

        private async Task<string?> ReadAsync(string revision, string path, CancellationToken cancellationToken)
        {
            // ls-tree answers with an empty list for a path that is not in the commit and fails only for a real problem, so a missing file is never mistaken for an error.
            var listing = await processes.RunAsync(new ProcessRequest("git", ["ls-tree", "--name-only", "-z", revision, "--", path], root), cancellationToken);

            if (!listing.Succeeded)
            {
                throw new GovernanceException($"Git could not look up '{path}' in {revision}. {listing.StandardError.Trim()}");
            }

            if (listing.StandardOutput.Length == 0)
            {
                return null;
            }

            var content = await processes.RunAsync(new ProcessRequest("git", ["show", $"{revision}:{path}"], root), cancellationToken);

            return content.Succeeded
                ? content.StandardOutput
                : throw new GovernanceException($"Git could not read '{path}' in {revision}. {content.StandardError.Trim()}");
        }
    }
}
