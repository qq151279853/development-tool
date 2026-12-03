using DevHub.Core.Projects;

namespace DevHub.Data;

public sealed record WorkspaceRecord
{
    public long Id { get; init; }

    public required string RootPath { get; init; }

    public int MaxDepth { get; init; } = 4;

    public IReadOnlyList<string> Exclusions { get; init; } = [];

    public DateTimeOffset? LastScanAt { get; init; }
}

public sealed record ProjectRecord
{
    public long Id { get; init; }

    public long WorkspaceId { get; init; }

    public required string Path { get; init; }

    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public ProjectKind Kind { get; init; }

    public string? MarkerFile { get; init; }

    public string? GitRoot { get; init; }

    public string? ParentPath { get; init; }

    public bool Favorite { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public DateTimeOffset? LastOpenedAt { get; init; }

    public DateTimeOffset? RemovedAt { get; init; }

    public string Title => DisplayName is { Length: > 0 } display ? display : Name;
}

public sealed record LaunchProfileRecord
{
    public long Id { get; init; }

    public long ProjectId { get; init; }

    public required string Name { get; init; }

    public required string Command { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    public bool CaptureHttp { get; init; }

    public string? OpenUrl { get; init; }
}

public sealed record ClaudeSessionMetaRecord
{
    public required string SessionId { get; init; }

    public string? Title { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];

    public bool Pinned { get; init; }

    public bool Archived { get; init; }

    public string? Note { get; init; }

    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.Now;
}
