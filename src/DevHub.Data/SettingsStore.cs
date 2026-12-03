using System.Text.Json;

namespace DevHub.Data;

public sealed class SettingsStore(string? settingsFilePath = null)
{
    private readonly string _path = settingsFilePath ?? AppPaths.SettingsFile;
    private readonly Lock _gate = new();

    public string FilePath => _path;

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                return new AppSettings();
            }

            try
            {
                using var stream = File.OpenRead(_path);
                return JsonSerializer.Deserialize(stream, AppSettingsJsonContext.Default.AppSettings)
                       ?? new AppSettings();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return new AppSettings();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, settings, AppSettingsJsonContext.Default.AppSettings);
            }

            File.Move(temporary, _path, overwrite: true);
        }
    }
}
