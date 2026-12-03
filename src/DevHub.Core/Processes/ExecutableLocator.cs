namespace DevHub.Core.Processes;

public static class ExecutableLocator
{
    public static string? FindOnPath(string fileName)
    {
        var extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT").Split(';',
                StringSplitOptions.RemoveEmptyEntries)
            : [string.Empty];

        var searchPaths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        foreach (var directory in searchPaths)
        {
            string candidate;
            try
            {
                candidate = Path.Combine(directory.Trim('"'), fileName);
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (Path.HasExtension(fileName) && File.Exists(candidate))
            {
                return candidate;
            }

            foreach (var extension in extensions)
            {
                var withExtension = candidate + extension;
                if (File.Exists(withExtension))
                {
                    return withExtension;
                }
            }
        }

        return null;
    }

    public static string? FirstExisting(params string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static string Expand(params string[] segments)
    {
        var expanded = segments.Select(Environment.ExpandEnvironmentVariables).ToArray();
        return Path.Combine(expanded);
    }
}
