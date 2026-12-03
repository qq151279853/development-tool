namespace DevHub.Core.Git;

public static class GitRootLocator
{
    public static bool HasGitEntry(string directory)
    {
        var candidate = Path.Combine(directory, ".git");
        return Directory.Exists(candidate) || File.Exists(candidate);
    }

    public static string? Find(string startDirectory)
    {
        var current = startDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            if (HasGitEntry(current))
            {
                return current;
            }

            var parent = Path.GetDirectoryName(current);
            if (parent is null || string.Equals(parent, current, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            current = parent;
        }

        return null;
    }
}
