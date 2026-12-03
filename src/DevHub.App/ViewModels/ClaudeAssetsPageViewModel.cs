using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.Core.Claude;

namespace DevHub.App.ViewModels;

public sealed partial class ClaudeAssetFile(string name, string path, string scope, string category) : ViewModelBase
{
    public string Name => name;

    public string Path => path;

    public string Scope => scope;

    public string Category => category;

    public string Label => $"{name}（{scope}）";
}

public sealed partial class ClaudeAssetsPageViewModel(IShell shell) : ViewModelBase
{
    [ObservableProperty]
    private string? _projectPath;

    [ObservableProperty]
    private ClaudeAssetFile? _selectedFile;

    [ObservableProperty]
    private string _editorContent = string.Empty;

    [ObservableProperty]
    private bool _isDirty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _newCommandName = string.Empty;

    [ObservableProperty]
    private bool _newCommandIsGlobal;

    public ObservableCollection<ClaudeAssetFile> Files { get; } = [];

    public void Reload()
    {
        var previous = SelectedFile?.Path;
        Files.Clear();

        AddIfExists(ClaudePaths.GlobalMemoryFile, "全局", "CLAUDE.md");
        AddDirectory(ClaudePaths.GlobalCommandsDirectory, "全局", "命令", "*.md");
        AddDirectory(ClaudePaths.GlobalAgentsDirectory, "全局", "子代理", "*.md");
        AddIfExists(ClaudePaths.GlobalSettingsFile, "全局", "设置");

        if (ProjectPath is { Length: > 0 } project && Directory.Exists(project))
        {
            AddIfExists(ClaudePaths.ProjectMemoryFile(project), "项目", "CLAUDE.md");
            AddDirectory(ClaudePaths.ProjectCommandsDirectory(project), "项目", "命令", "*.md");
            AddDirectory(ClaudePaths.ProjectAgentsDirectory(project), "项目", "子代理", "*.md");
            AddIfExists(ClaudePaths.ProjectSettingsFile(project), "项目", "设置");
            AddIfExists(ClaudePaths.ProjectLocalSettingsFile(project), "项目", "本地设置");
        }

        SelectedFile = Files.FirstOrDefault(file => file.Path == previous) ?? Files.FirstOrDefault();
        StatusText = $"共 {Files.Count} 个文件";
    }

    partial void OnProjectPathChanged(string? value) => Reload();

    partial void OnSelectedFileChanged(ClaudeAssetFile? value)
    {
        if (value is null)
        {
            EditorContent = string.Empty;
            IsDirty = false;
            return;
        }

        try
        {
            EditorContent = File.ReadAllText(value.Path);
            IsDirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            EditorContent = string.Empty;
            StatusText = $"读取失败：{ex.Message}";
        }
    }

    partial void OnEditorContentChanged(string value) => IsDirty = SelectedFile is not null;

    [RelayCommand]
    private void Save()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        if (file.Category is "设置" or "本地设置" && !IsValidJson(EditorContent))
        {
            shell.Notify("JSON 格式不合法，未保存。", isError: true);
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
            File.WriteAllText(file.Path, EditorContent);
            IsDirty = false;
            shell.Notify($"已保存 {file.Name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shell.Notify($"保存失败：{ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void CreateCommand()
    {
        var name = NewCommandName.Trim();
        if (name.Length == 0)
        {
            shell.Notify("请输入命令名。", isError: true);
            return;
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            shell.Notify("命令名包含非法字符。", isError: true);
            return;
        }

        if (!name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            name += ".md";
        }

        var directory = NewCommandIsGlobal || ProjectPath is not { Length: > 0 }
            ? ClaudePaths.GlobalCommandsDirectory
            : ClaudePaths.ProjectCommandsDirectory(ProjectPath);

        var target = Path.Combine(directory, name);
        if (File.Exists(target))
        {
            shell.Notify("同名命令已存在。", isError: true);
            return;
        }

        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(target, $"""
                ---
                description: {Path.GetFileNameWithoutExtension(name)}
                ---

                在这里写下命令要执行的指令。使用 $ARGUMENTS 接收参数。
                """);

            NewCommandName = string.Empty;
            Reload();
            SelectedFile = Files.FirstOrDefault(file => file.Path == target);
            shell.Notify($"已创建 {name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shell.Notify($"创建失败：{ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedFile is not { } file)
        {
            return;
        }

        if (file.Category is "CLAUDE.md" or "设置" or "本地设置")
        {
            shell.Notify("只允许在这里删除命令或子代理文件。", isError: true);
            return;
        }

        var choice = await shell.AskAsync("确认删除", $"删除 {file.Path}？", "删除", "取消").ConfigureAwait(true);
        if (choice != 0)
        {
            return;
        }

        try
        {
            File.Delete(file.Path);
            Reload();
            shell.Notify($"已删除 {file.Name}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shell.Notify($"删除失败：{ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void CreateProjectMemory()
    {
        if (ProjectPath is not { Length: > 0 } project)
        {
            shell.Notify("请先在项目页选中一个项目。", isError: true);
            return;
        }

        var target = ClaudePaths.ProjectMemoryFile(project);
        if (File.Exists(target))
        {
            SelectedFile = Files.FirstOrDefault(file => file.Path == target);
            return;
        }

        try
        {
            File.WriteAllText(target, $"""
                # {Path.GetFileName(Path.TrimEndingDirectorySeparator(project))}

                ## 项目约定

                - 在这里记录构建、测试、代码风格等约定。
                """);

            Reload();
            SelectedFile = Files.FirstOrDefault(file => file.Path == target);
            shell.Notify("已创建项目 CLAUDE.md");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shell.Notify($"创建失败：{ex.Message}", isError: true);
        }
    }

    private void AddIfExists(string path, string scope, string category)
    {
        if (File.Exists(path))
        {
            Files.Add(new ClaudeAssetFile(Path.GetFileName(path), path, scope, category));
        }
    }

    private void AddDirectory(string directory, string scope, string category, string pattern)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, pattern).OrderBy(path => path))
        {
            Files.Add(new ClaudeAssetFile(Path.GetFileName(file), file, scope, category));
        }
    }

    private static bool IsValidJson(string content)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(content);
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
