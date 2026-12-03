using System.Text.Json.Serialization;

namespace DevHub.Data;

public enum AppTheme
{
    System = 0,
    Light,
    Dark
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;

    public AppTheme Theme { get; set; } = AppTheme.System;

    public string Language { get; set; } = "zh-CN";

    public string? DefaultEditorId { get; set; }

    public string? DefaultTerminalId { get; set; }

    public Dictionary<string, string> EditorByProjectKind { get; set; } = [];

    public string PullStrategy { get; set; } = "Default";

    public int BatchPullConcurrency { get; set; } = 4;

    public bool ScanOnStartup { get; set; } = true;

    public bool MinimizeToTray { get; set; }

    public string GitExecutable { get; set; } = "git";

    public string ClaudeExecutable { get; set; } = "claude";

    public WindowLayout Window { get; set; } = new();
}

public sealed class WindowLayout
{
    public double Width { get; set; } = 1280;

    public double Height { get; set; } = 820;

    public double? Left { get; set; }

    public double? Top { get; set; }

    public bool Maximized { get; set; }

    public double SidebarWidth { get; set; } = 240;
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class AppSettingsJsonContext : JsonSerializerContext;
