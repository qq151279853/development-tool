namespace DevHub.Core.Git;

public sealed record GitStatus
{
    public static readonly GitStatus Unavailable = new() { IsRepository = false };

    public bool IsRepository { get; init; } = true;

    public string? Branch { get; init; }

    public string? Upstream { get; init; }

    public string? HeadCommit { get; init; }

    public bool IsDetached { get; init; }

    public int Ahead { get; init; }

    public int Behind { get; init; }

    public int StagedCount { get; init; }

    public int UnstagedCount { get; init; }

    public int UntrackedCount { get; init; }

    public int ConflictedCount { get; init; }

    public IReadOnlyList<string> ConflictedFiles { get; init; } = [];

    public RepositoryOperation InProgress { get; init; } = RepositoryOperation.None;

    public bool IsDirty => StagedCount > 0 || UnstagedCount > 0 || UntrackedCount > 0 || ConflictedCount > 0;

    public bool HasTrackedChanges => StagedCount > 0 || UnstagedCount > 0 || ConflictedCount > 0;
}

public enum RepositoryOperation
{
    None = 0,
    Merge,
    Rebase,
    CherryPick,
    Revert,
    Bisect
}
