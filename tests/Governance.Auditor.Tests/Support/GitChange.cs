namespace Governance.Auditor.Tests.Support;

/// <summary>
/// A Git that answers like a repository for one change: the list of changed paths, the commit where the change branched off, and the files at both ends. A file
/// that maps to null is not in that commit, which is how Git answers for a file that the change adds or deletes.
/// </summary>
internal static class GitChange
{
    public const string Head = "HEADSHA";

    public const string MergeBase = "MERGEBASESHA";

    public static FakeProcessRunner Of(IReadOnlyList<string> changed, Dictionary<string, string?> head, Dictionary<string, string?> before)
    {
        var git = new FakeProcessRunner()
            .On(request => request.Arguments[0] == "diff", string.Concat(changed.Select(path => path + "\0")))
            .On(request => request.Arguments[0] == "merge-base", MergeBase + "\n");

        Serve(git, Head, head);
        Serve(git, MergeBase, before);
        return git;
    }

    private static void Serve(FakeProcessRunner git, string revision, Dictionary<string, string?> files)
    {
        foreach (var (path, text) in files)
        {
            git.On(request => request.Arguments[0] == "ls-tree" && request.Arguments[3] == revision && request.Arguments[5] == path, text is null ? string.Empty : path + "\0");

            if (text is not null)
            {
                git.On(request => request.Arguments[0] == "show" && request.Arguments[1] == $"{revision}:{path}", text);
            }
        }
    }
}
