namespace DevHub.Core.Processes;

public sealed record LaunchProfile
{
    public long Id { get; init; }

    public long ProjectId { get; init; }

    public required string Name { get; init; }

    public required string Command { get; init; }

    public IReadOnlyList<string> Arguments { get; init; } = [];

    public string? WorkingDirectory { get; init; }

    public IReadOnlyDictionary<string, string> Environment { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public bool CaptureHttp { get; init; }

    public string? OpenUrl { get; init; }
}
