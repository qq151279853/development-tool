namespace DevHub.Core.Claude;

public sealed record ClaudeSessionInfo
{
    public required string SessionId { get; init; }

    public required string FilePath { get; init; }

    public string? WorkingDirectory { get; init; }

    public string? FirstPrompt { get; init; }

    public string? LastPrompt { get; init; }

    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? LastActivityAt { get; init; }

    public int MessageCount { get; init; }

    public int UserMessageCount { get; init; }

    public string? GitBranch { get; init; }

    public string? ClaudeVersion { get; init; }

    public long FileSizeBytes { get; init; }

    public DateTimeOffset FileWriteTimeUtc { get; init; }

    public bool ParseFailed { get; init; }

    public string SearchText { get; init; } = string.Empty;

    public string DisplayTitle =>
        FirstPrompt is { Length: > 0 } prompt ? prompt : SessionId;
}

public sealed record ClaudeMessage
{
    public required string Role { get; init; }

    public required string Text { get; init; }

    public DateTimeOffset? Timestamp { get; init; }

    public bool IsSidechain { get; init; }

    public bool IsMeta { get; init; }

    public IReadOnlyList<string> ToolUses { get; init; } = [];

    public bool HasThinking { get; init; }
}
