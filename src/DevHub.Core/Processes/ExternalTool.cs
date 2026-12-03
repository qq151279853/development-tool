namespace DevHub.Core.Processes;

public enum ExternalToolKind
{
    Editor = 0,
    Terminal,
    FileManager
}

public sealed record ExternalTool
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public required string Executable { get; init; }

    public required ExternalToolKind Kind { get; init; }

    public IReadOnlyList<string> OpenDirectoryArguments { get; init; } = [];

    public bool SupportsRunningCommand { get; init; }

    public ShellFlavor Shell { get; init; } = ShellFlavor.None;

    public bool IsAutoDetected { get; init; }
}

public enum ShellFlavor
{
    None = 0,
    PowerShell,
    Cmd,
    Bash,
    WindowsTerminal
}
