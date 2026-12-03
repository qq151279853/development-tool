namespace DevHub.Core.Projects;

public sealed class ScanOptions
{
    public static readonly IReadOnlyList<string> DefaultExclusions =
    [
        "node_modules", "bin", "obj", ".git", ".vs", ".idea", ".vscode",
        "dist", "build", "target", "packages", "__pycache__", ".venv",
        "venv", ".next", ".nuxt", "vendor", "TestResults", "artifacts"
    ];

    public int MaxDepth { get; set; } = 4;

    public HashSet<string> ExcludedDirectoryNames { get; } =
        new(DefaultExclusions, StringComparer.OrdinalIgnoreCase);

    public bool SkipHiddenDirectories { get; set; } = true;

    public bool FollowReparsePoints { get; set; }

    public static ScanOptions Default => new();
}
