using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Processes;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed class EditorOption(string label, ExternalTool? tool)
{
    public string Label => label;

    public ExternalTool? Tool => tool;
}

public sealed partial class EditorAssignment : ViewModelBase
{
    public EditorAssignment(ProjectKind kind, IReadOnlyList<EditorOption> options, EditorOption selected)
    {
        Kind = kind;
        Options = options;
        _selected = selected;
    }

    [ObservableProperty]
    private EditorOption _selected;

    public ProjectKind Kind { get; }

    public string KindLabel => ProjectKindLabels.For(Kind);

    public IReadOnlyList<EditorOption> Options { get; }
}

public sealed partial class SettingsPageViewModel(
    AppServices services,
    IShell shell,
    Func<string, Task<string?>> folderPicker) : ViewModelBase
{
    [ObservableProperty]
    private WorkspaceRecord? _selectedWorkspace;

    [ObservableProperty]
    private int _newWorkspaceDepth = 4;

    [ObservableProperty]
    private string _exclusionsText = string.Join('\n', ScanOptions.DefaultExclusions);

    [ObservableProperty]
    private AppTheme _theme = AppTheme.System;

    [ObservableProperty]
    private ExternalTool? _defaultEditor;

    [ObservableProperty]
    private ExternalTool? _defaultTerminal;

    [ObservableProperty]
    private string _pullStrategy = "Default";

    [ObservableProperty]
    private int _batchPullConcurrency = 4;

    [ObservableProperty]
    private bool _scanOnStartup = true;

    [ObservableProperty]
    private string _gitExecutable = "git";

    [ObservableProperty]
    private string _claudeExecutable = "claude";

    [ObservableProperty]
    private string _statusText = string.Empty;

    public ObservableCollection<WorkspaceRecord> Workspaces { get; } = [];

    public ObservableCollection<EditorAssignment> EditorAssignments { get; } = [];

    public static IReadOnlyList<ProjectKind> AssignableKinds { get; } =
    [
        ProjectKind.DotnetSolution,
        ProjectKind.DotnetProject,
        ProjectKind.Node,
        ProjectKind.Python,
        ProjectKind.Go,
        ProjectKind.Rust,
        ProjectKind.Java,
        ProjectKind.GitRepository
    ];

    public IReadOnlyList<ExternalTool> Editors { get; } = services.Editors.ToList();

    public IReadOnlyList<ExternalTool> Terminals { get; } = services.Terminals.ToList();

    public IReadOnlyList<string> PullStrategies { get; } = ["Default", "Merge", "Rebase", "FastForwardOnly"];

    public IReadOnlyList<AppTheme> Themes { get; } = [AppTheme.System, AppTheme.Light, AppTheme.Dark];

    public string SettingsFilePath => services.SettingsStore.FilePath;

    public string DatabasePath => AppPaths.DatabaseFile;

    public string ToolVersions =>
        $"git：{services.GitVersion ?? "未检测到"}    claude：{services.ClaudeVersion ?? "未检测到"}";

    public event EventHandler? WorkspacesChanged;

    public event EventHandler? ThemeChanged;

    public event EventHandler? EditorPreferencesChanged;

    public void Load()
    {
        var settings = services.Settings;
        Theme = settings.Theme;
        DefaultEditor = Editors.FirstOrDefault(tool => tool.Id == settings.DefaultEditorId) ?? Editors.FirstOrDefault();
        DefaultTerminal = Terminals.FirstOrDefault(tool => tool.Id == settings.DefaultTerminalId)
                          ?? Terminals.FirstOrDefault();
        PullStrategy = settings.PullStrategy;
        BatchPullConcurrency = settings.BatchPullConcurrency;
        ScanOnStartup = settings.ScanOnStartup;
        GitExecutable = settings.GitExecutable;
        ClaudeExecutable = settings.ClaudeExecutable;
        ReloadEditorAssignments();
        ReloadWorkspaces();
    }

    public void ReloadEditorAssignments()
    {
        EditorAssignments.Clear();
        foreach (var kind in AssignableKinds)
        {
            var automatic = new EditorOption(BuildAutomaticLabel(kind), null);
            var options = new List<EditorOption> { automatic };
            options.AddRange(Editors.Select(editor => new EditorOption(editor.DisplayName, editor)));

            var selected = services.Settings.EditorByProjectKind.TryGetValue(kind.ToString(), out var id)
                ? options.FirstOrDefault(option => option.Tool?.Id == id) ?? automatic
                : automatic;

            EditorAssignments.Add(new EditorAssignment(kind, options, selected));
        }
    }

    private string BuildAutomaticLabel(ProjectKind kind)
    {
        foreach (var candidateId in AppServices.PreferredEditorIds(kind))
        {
            if (Editors.FirstOrDefault(editor => editor.Id == candidateId) is { } preferred)
            {
                return $"自动（{preferred.DisplayName}）";
            }
        }

        return "自动（未检测到编辑器）";
    }

    public void RefreshToolVersions() => OnPropertyChanged(nameof(ToolVersions));

    public void ReloadWorkspaces()
    {
        Workspaces.Clear();
        foreach (var workspace in services.Database.GetWorkspaces())
        {
            Workspaces.Add(workspace);
        }

        SelectedWorkspace ??= Workspaces.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AddWorkspaceAsync()
    {
        var folder = await folderPicker("选择要扫描的根目录").ConfigureAwait(true);
        if (folder is not { Length: > 0 })
        {
            return;
        }

        var exclusions = ExclusionsText
            .Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        services.Database.AddWorkspace(folder, NewWorkspaceDepth, exclusions);
        ReloadWorkspaces();
        StatusText = $"已添加工作区 {folder}";
        WorkspacesChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task RemoveWorkspaceAsync()
    {
        if (SelectedWorkspace is not { } workspace)
        {
            return;
        }

        var choice = await shell.AskAsync(
            "移除工作区",
            $"移除 {workspace.RootPath}？该目录下的项目会从列表中消失，磁盘文件不受影响。",
            "移除", "取消").ConfigureAwait(true);

        if (choice != 0)
        {
            return;
        }

        services.Database.RemoveWorkspace(workspace.Id);
        SelectedWorkspace = null;
        ReloadWorkspaces();
        StatusText = "已移除工作区";
        WorkspacesChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Save()
    {
        var settings = services.Settings;
        var themeChanged = settings.Theme != Theme;

        settings.Theme = Theme;
        settings.DefaultEditorId = DefaultEditor?.Id;

        settings.EditorByProjectKind.Clear();
        foreach (var assignment in EditorAssignments.Where(item => item.Selected.Tool is not null))
        {
            settings.EditorByProjectKind[assignment.Kind.ToString()] = assignment.Selected.Tool!.Id;
        }

        settings.DefaultTerminalId = DefaultTerminal?.Id;
        settings.PullStrategy = PullStrategy;
        settings.BatchPullConcurrency = Math.Clamp(BatchPullConcurrency, 1, 16);
        settings.ScanOnStartup = ScanOnStartup;
        settings.GitExecutable = string.IsNullOrWhiteSpace(GitExecutable) ? "git" : GitExecutable.Trim();
        settings.ClaudeExecutable = string.IsNullOrWhiteSpace(ClaudeExecutable) ? "claude" : ClaudeExecutable.Trim();

        services.SaveSettings();
        EditorPreferencesChanged?.Invoke(this, EventArgs.Empty);
        StatusText = "设置已保存";
        shell.Notify("设置已保存。部分设置（git / claude 可执行文件）将在重启后生效。");

        if (themeChanged)
        {
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void OpenDataDirectory() => ExternalToolLauncher.RevealInFileManager(AppPaths.DataDirectory);
}
