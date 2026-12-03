namespace DevHub.Core.Processes;

public sealed record ProcessExecutionRecord
{
    public required DateTimeOffset StartedAt { get; init; }

    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    public required TimeSpan Duration { get; init; }

    public required int ExitCode { get; init; }

    public required string StandardOutput { get; init; }

    public required string StandardError { get; init; }

    public bool TimedOut { get; init; }

    public bool Succeeded => ExitCode == 0 && !TimedOut;

    public string CommandLine => $"{FileName} {string.Join(' ', Arguments)}";
}
