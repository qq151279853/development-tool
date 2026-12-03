namespace DevHub.Data;

public static class AppPaths
{
    public const string ApplicationName = "DevHub";

    public const string DataDirectoryVariable = "DEVHUB_DATA_DIR";

    public static string DataDirectory
    {
        get
        {
            var overridden = Environment.GetEnvironmentVariable(DataDirectoryVariable);
            if (!string.IsNullOrWhiteSpace(overridden))
            {
                return overridden;
            }

            var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(root, ApplicationName);
        }
    }

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string DatabaseFile => Path.Combine(DataDirectory, "data.db");

    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    public static string EnsureDataDirectory()
    {
        var directory = DataDirectory;
        Directory.CreateDirectory(directory);
        return directory;
    }
}
