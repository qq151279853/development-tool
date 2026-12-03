namespace DevHub.Data;

public static class AppPaths
{
    public const string ApplicationName = "DevHub";

    public static string DataDirectory
    {
        get
        {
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
