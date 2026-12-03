using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed partial class MainWindowViewModel : ViewModelBase, IShell
{
    private const int ClaudePageIndex = 2;

    private readonly AppServices _services;
    private readonly DispatcherTimer _notificationTimer;

    public MainWindowViewModel(AppServices services, Func<string, Task<string?>> folderPicker)
    {
        _services = services;

        Projects = new ProjectsPageViewModel(services, this);
        Running = new RunningPageViewModel(services, this);
        Claude = new ClaudePageViewModel(services, this);
        Assets = new ClaudeAssetsPageViewModel(this);
        Log = new LogPageViewModel(services);
        Settings = new SettingsPageViewModel(services, this, folderPicker);

        Settings.WorkspacesChanged += (_, _) => _ = Projects.ScanCommand.ExecuteAsync(null);
        Settings.ThemeChanged += (_, _) => ThemeChanged?.Invoke(this, EventArgs.Empty);
        Settings.EditorPreferencesChanged += (_, _) => Projects.RefreshEditorPreferences();

        Projects.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ProjectsPageViewModel.SelectedProject))
            {
                Assets.ProjectPath = Projects.SelectedProject?.Path;
            }
        };

        _notificationTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _notificationTimer.Tick += (_, _) =>
        {
            _notificationTimer.Stop();
            NotificationText = null;
        };
    }

    public ProjectsPageViewModel Projects { get; }

    public RunningPageViewModel Running { get; }

    public ClaudePageViewModel Claude { get; }

    public ClaudeAssetsPageViewModel Assets { get; }

    public LogPageViewModel Log { get; }

    public SettingsPageViewModel Settings { get; }

    [ObservableProperty]
    private int _selectedPageIndex;

    partial void OnSelectedPageIndexChanged(int value) => Claude.IsActive = value == ClaudePageIndex;

    [ObservableProperty]
    private string? _notificationText;

    [ObservableProperty]
    private bool _notificationIsError;

    [ObservableProperty]
    private DialogRequest? _activeDialog;

    [ObservableProperty]
    private string _statusText = "正在初始化…";

    public AppTheme CurrentTheme => _services.Settings.Theme;

    public event EventHandler? ThemeChanged;

    public async Task InitializeAsync()
    {
        Settings.Load();
        Projects.LoadFromDatabase();

        await _services.DetectToolVersionsAsync().ConfigureAwait(true);
        Settings.RefreshToolVersions();
        StatusText = BuildStatus();

        if (_services.Database.GetWorkspaces().Count == 0)
        {
            StatusText = "还没有工作区，请到设置页添加一个根目录。";
            SelectedPageIndex = 5;
            return;
        }

        if (_services.Settings.ScanOnStartup)
        {
            await Projects.ScanCommand.ExecuteAsync(null).ConfigureAwait(true);
        }

        await Claude.LoadAsync().ConfigureAwait(true);
        Projects.AttachSessions(Claude.AllSessions);
        Assets.ProjectPath = Projects.SelectedProject?.Path;
        await Projects.RefreshVisibleStatusesAsync().ConfigureAwait(true);
        StatusText = BuildStatus();
    }

    public void Notify(string message, bool isError = false)
    {
        NotificationText = message;
        NotificationIsError = isError;
        _notificationTimer.Stop();
        _notificationTimer.Start();
    }

    public Task<int> AskAsync(string title, string message, params string[] options)
    {
        var request = CreateDialog(title, message, options);
        ActiveDialog = request;
        return request.Completion.Task;
    }

    [RelayCommand]
    private void DismissNotification()
    {
        _notificationTimer.Stop();
        NotificationText = null;
    }

    private DialogRequest CreateDialog(string title, string message, IReadOnlyList<string> options)
    {
        DialogRequest? request = null;
        var dialogOptions = new List<DialogOption>();

        for (var index = 0; index < options.Count; index++)
        {
            var captured = index;
            dialogOptions.Add(new DialogOption(options[index], index == 0, () =>
            {
                ActiveDialog = null;
                request?.Completion.TrySetResult(captured);
            }));
        }

        request = new DialogRequest { Title = title, Message = message, Options = dialogOptions };
        return request;
    }

    private string BuildStatus()
    {
        var git = _services.GitVersion ?? "git 未检测到";
        var claude = _services.ClaudeVersion ?? "claude 未检测到";
        return $"{git}　|　{claude}　|　{Projects.Projects.Count} 个项目　|　{Claude.AllSessions.Count} 个会话";
    }
}
