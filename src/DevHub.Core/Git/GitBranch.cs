namespace DevHub.Core.Git;

public sealed record GitBranch
{
    public required string FullRef { get; init; }

    public required string ShortName { get; init; }

    public required bool IsRemote { get; init; }

    public string? Commit { get; init; }

    public DateTimeOffset? LastCommitDate { get; init; }

    public string? LastCommitAuthor { get; init; }

    public string? LastCommitSubject { get; init; }

    public string? Upstream { get; init; }

    public bool IsCurrent { get; init; }

    public string? RemoteName => IsRemote && ShortName.Contains('/')
        ? ShortName[..ShortName.IndexOf('/')]
        : null;

    public string LocalNameForRemote => IsRemote && ShortName.Contains('/')
        ? ShortName[(ShortName.IndexOf('/') + 1)..]
        : ShortName;
}
