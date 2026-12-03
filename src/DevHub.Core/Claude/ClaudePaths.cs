namespace DevHub.Core.Claude;

public static class ClaudePaths
{
    public static string HomeDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");

    public static string ProjectsDirectory => Path.Combine(HomeDirectory, "projects");

    public static string HistoryFile => Path.Combine(HomeDirectory, "history.jsonl");

    public static string GlobalCommandsDirectory => Path.Combine(HomeDirectory, "commands");

    public static string GlobalAgentsDirectory => Path.Combine(HomeDirectory, "agents");

    public static string GlobalSkillsDirectory => Path.Combine(HomeDirectory, "skills");

    public static string GlobalMemoryFile => Path.Combine(HomeDirectory, "CLAUDE.md");

    public static string GlobalSettingsFile => Path.Combine(HomeDirectory, "settings.json");

    public static string ProjectClaudeDirectory(string projectPath) => Path.Combine(projectPath, ".claude");

    public static string ProjectCommandsDirectory(string projectPath) =>
        Path.Combine(projectPath, ".claude", "commands");

    public static string ProjectAgentsDirectory(string projectPath) =>
        Path.Combine(projectPath, ".claude", "agents");

    public static string ProjectSkillsDirectory(string projectPath) =>
        Path.Combine(projectPath, ".claude", "skills");

    public static string ProjectMemoryFile(string projectPath) => Path.Combine(projectPath, "CLAUDE.md");

    public static string ProjectSettingsFile(string projectPath) =>
        Path.Combine(projectPath, ".claude", "settings.json");

    public static string ProjectLocalSettingsFile(string projectPath) =>
        Path.Combine(projectPath, ".claude", "settings.local.json");

    public static string EncodeProjectPath(string projectPath)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(projectPath);
        return string.Create(trimmed.Length, trimmed, static (span, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var character = source[i];
                span[i] = character is ':' or '\\' or '/' or '.' or '_' ? '-' : character;
            }
        });
    }

    public static bool PathsEqual(string? left, string? right)
    {
        if (left is null || right is null)
        {
            return false;
        }

        return string.Equals(
            Path.TrimEndingDirectorySeparator(left.Replace('/', '\\')),
            Path.TrimEndingDirectorySeparator(right.Replace('/', '\\')),
            StringComparison.OrdinalIgnoreCase);
    }
}
