using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Claude;
using DevHub.Core.Git;
using DevHub.Core.Processes;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed partial class ProjectItemViewModel(
    AppServices services,
    IShell shell,
    ProjectRecord record) : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(IsFavorite))]
    private ProjectRecord _record = record;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BranchLabel))]
    [NotifyPropertyChangedFor(nameof(ChangeLabel))]
    [NotifyPropertyChangedFor(nameof(SyncLabel))]
    [NotifyPropertyChangedFor(nameof(HasGitStatus))]
    [NotifyPropertyChangedFor(nameof(OperationLabel))]
    private GitStatus? _gitStatus;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _busyText;

    [ObservableProperty]
    private GitBranch? _selectedBranch;

    [ObservableProperty]
    private GitBranch? _mergeSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewBranchError))]
    private string _newBranchName = string.Empty;

    [ObservableProperty]
    private bool _checkoutAfterCreate = true;

    [ObservableProperty]
    private bool _pushAfterCreate;

    [ObservableProperty]
    private bool _branchesLoaded;

    [ObservableProperty]
    private bool _isExpanded = true;

    public ObservableCollection<ProjectItemViewModel> Children { get; } = [];

    public ObservableCollection<GitBranch> Branches { get; } = [];

    public ObservableCollection<LaunchProfileRecord> Profiles { get; } = [];

    public ObservableCollection<ClaudeSessionItemViewModel> Sessions { get; } = [];

    private IReadOnlyList<EditorChoice>? _editorChoices;

    public string Title => Record.Title;

    public bool HasSessions => Sessions.Count > 0;

    public IReadOnlyList<EditorChoice> EditorChoices =>
        _editorChoices ??= services.Editors.Select(editor => new EditorChoice(editor, OpenWith)).ToList();

    public string OpenInEditorLabel => services.EditorFor(Record.Kind) is { } editor
        ? $"用 {editor.DisplayName} 打开"
        : "在编辑器打开";

    public bool HasEditors => EditorChoices.Count > 0;

    public void RefreshEditorPreferences()
    {
        _editorChoices = null;
        OnPropertyChanged(nameof(EditorChoices));
        OnPropertyChanged(nameof(OpenInEditorLabel));
        OnPropertyChanged(nameof(HasEditors));
    }

    public bool HasChildren => Children.Count > 0;

    public string ChildCountLabel => Children.Count > 0 ? $"{Children.Count} 个子项目" : string.Empty;

    public bool IsSolution => Record.Kind == ProjectKind.DotnetSolution;

    public void SetChildren(IEnumerable<ProjectItemViewModel> children)
    {
        Children.Clear();
        foreach (var child in children)
        {
            Children.Add(child);
        }

        OnPropertyChanged(nameof(HasChildren));
        OnPropertyChanged(nameof(ChildCountLabel));
    }

    public string Path => Record.Path;

    public string KindLabel => ProjectKindLabels.For(Record.Kind);

    public bool IsFavorite => Record.Favorite;

    public bool HasGitStatus => GitStatus is { IsRepository: true };

    public bool HasGitRoot => Record.GitRoot is { Length: > 0 };

    public string BranchLabel => GitStatus switch
    {
        null => "—",
        { IsDetached: true } => "游离 HEAD",
        { Branch: { Length: > 0 } branch } => branch,
        _ => "—"
    };

    public string ChangeLabel
    {
        get
        {
            if (GitStatus is not { IsRepository: true } status)
            {
                return string.Empty;
            }

            if (!status.IsDirty)
            {
                return "干净";
            }

            var parts = new List<string>();
            if (status.StagedCount > 0)
            {
                parts.Add($"已暂存 {status.StagedCount}");
            }

            if (status.UnstagedCount > 0)
            {
                parts.Add($"已修改 {status.UnstagedCount}");
            }

            if (status.UntrackedCount > 0)
            {
                parts.Add($"未跟踪 {status.UntrackedCount}");
            }

            if (status.ConflictedCount > 0)
            {
                parts.Add($"冲突 {status.ConflictedCount}");
            }

            return string.Join('，', parts);
        }
    }

    public string SyncLabel
    {
        get
        {
            if (GitStatus is not { IsRepository: true } status)
            {
                return string.Empty;
            }

            if (status.Ahead == 0 && status.Behind == 0)
            {
                return status.Upstream is { Length: > 0 } ? "已同步" : "无上游";
            }

            var parts = new List<string>();
            if (status.Ahead > 0)
            {
                parts.Add($"领先 {status.Ahead}");
            }

            if (status.Behind > 0)
            {
                parts.Add($"落后 {status.Behind}");
            }

            return string.Join('，', parts);
        }
    }

    public string OperationLabel => GitStatus?.InProgress switch
    {
        RepositoryOperation.Merge => "合并进行中",
        RepositoryOperation.Rebase => "变基进行中",
        RepositoryOperation.CherryPick => "拣选进行中",
        RepositoryOperation.Revert => "回退进行中",
        RepositoryOperation.Bisect => "二分查找中",
        _ => string.Empty
    };

    public string? NewBranchError =>
        NewBranchName.Length == 0 ? null : GitRefNameValidator.Validate(NewBranchName);

    public async Task RefreshStatusAsync(CancellationToken cancellationToken = default)
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot)
        {
            GitStatus = null;
            return;
        }

        GitStatus = await services.Git.GetStatusAsync(gitRoot, cancellationToken).ConfigureAwait(true);
    }

    public void LoadProfiles()
    {
        Profiles.Clear();
        var stored = services.Database.GetLaunchProfiles(Record.Id);
        if (stored.Count == 0)
        {
            foreach (var template in LaunchProfileTemplates.ForProject(ToDiscovered()))
            {
                Profiles.Add(new LaunchProfileRecord
                {
                    ProjectId = Record.Id,
                    Name = template.Name,
                    Command = template.Command,
                    Arguments = template.Arguments,
                    WorkingDirectory = template.WorkingDirectory
                });
            }

            return;
        }

        foreach (var profile in stored)
        {
            Profiles.Add(profile);
        }
    }

    public void LoadSessions(IReadOnlyList<ClaudeSessionItemViewModel> allSessions)
    {
        Sessions.Clear();
        foreach (var session in allSessions.Where(item =>
                     ClaudePaths.PathsEqual(item.Session.WorkingDirectory, Record.Path)))
        {
            Sessions.Add(session);
        }

        OnPropertyChanged(nameof(HasSessions));
    }

    [RelayCommand]
    private async Task LoadBranchesAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot)
        {
            return;
        }

        await RunAsync("读取分支…", async () =>
        {
            var branches = await services.Git.GetBranchesAsync(gitRoot).ConfigureAwait(true);
            Branches.Clear();
            foreach (var branch in branches.OrderByDescending(item => item.IsCurrent)
                         .ThenBy(item => item.IsRemote)
                         .ThenByDescending(item => item.LastCommitDate))
            {
                Branches.Add(branch);
            }

            SelectedBranch = Branches.FirstOrDefault(branch => branch.IsCurrent);
            BranchesLoaded = true;
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private void OpenInEditor() => OpenWith(services.EditorFor(Record.Kind));

    [RelayCommand]
    private void OpenWith(ExternalTool? editor)
    {
        if (editor is null)
        {
            shell.Notify("未检测到可用的编辑器，请在设置中指定。", isError: true);
            return;
        }

        var target = EditorTargetResolver.Resolve(editor, Record);
        Report(ExternalToolLauncher.OpenInEditor(editor, target));
        services.Database.TouchProject(Record.Id);
    }

    [RelayCommand]
    private void OpenInTerminal()
    {
        if (services.DefaultTerminal is not { } terminal)
        {
            shell.Notify("未检测到可用的终端。", isError: true);
            return;
        }

        Report(ExternalToolLauncher.OpenInTerminal(terminal, Record.Path));
        services.Database.TouchProject(Record.Id);
    }

    [RelayCommand]
    private void RevealInExplorer() => Report(ExternalToolLauncher.RevealInFileManager(Record.Path));

    [RelayCommand]
    private void ToggleFavorite()
    {
        services.Database.SetProjectFavorite(Record.Id, !Record.Favorite);
        Record = Record with { Favorite = !Record.Favorite };
    }

    [RelayCommand]
    private void OpenWithClaude() => StartClaude(ClaudeLaunchMode.New, null);

    public void StartClaude(ClaudeLaunchMode mode, string? sessionId)
    {
        if (services.DefaultTerminal is not { SupportsRunningCommand: true } terminal)
        {
            shell.Notify("未找到支持运行命令的终端（PowerShell、Windows Terminal 或 Git Bash）。", isError: true);
            return;
        }

        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = Record.Path,
            Mode = mode,
            SessionId = sessionId
        });

        Report(ExternalToolLauncher.RunInTerminal(terminal, Record.Path, services.Claude.Executable, arguments));
        services.Database.TouchProject(Record.Id);
    }

    [RelayCommand]
    private async Task FetchAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot)
        {
            return;
        }

        await RunAsync("获取远程…", async () =>
        {
            var result = await services.Git.FetchAsync(gitRoot).ConfigureAwait(true);
            ReportGit("获取", result);
            await RefreshStatusAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task PullAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot)
        {
            return;
        }

        await RefreshStatusAsync().ConfigureAwait(true);

        var stashFirst = false;
        if (GitStatus is { HasTrackedChanges: true })
        {
            var choice = await shell.AskAsync(
                "工作区有未提交的修改",
                $"{Title} 当前有未提交的修改，直接拉取可能失败。",
                "贮藏后拉取", "仍然拉取", "取消").ConfigureAwait(true);

            if (choice is 2 or < 0)
            {
                return;
            }

            stashFirst = choice == 0;
        }

        await RunAsync("拉取中…", async () =>
        {
            if (stashFirst)
            {
                var stash = await services.Git
                    .StashAsync(gitRoot, $"DevHub 自动贮藏 {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}")
                    .ConfigureAwait(true);
                if (!stash.Succeeded)
                {
                    ReportGit("贮藏", stash);
                    return;
                }
            }

            var result = await services.Git.PullAsync(gitRoot, services.PullStrategy).ConfigureAwait(true);
            ReportGit("拉取", result);
            await RefreshStatusAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task SwitchBranchAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot || SelectedBranch is not { } branch)
        {
            return;
        }

        if (branch.IsCurrent)
        {
            shell.Notify($"已经在分支 {branch.ShortName} 上。");
            return;
        }

        await RunAsync($"切换到 {branch.ShortName}…", async () =>
        {
            var result = await services.Git.SwitchBranchAsync(gitRoot, branch).ConfigureAwait(true);
            ReportGit("切换分支", result);
            await RefreshStatusAsync().ConfigureAwait(true);
            await LoadBranchesAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task CreateBranchAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot)
        {
            return;
        }

        if (NewBranchError is { } error)
        {
            shell.Notify(error, isError: true);
            return;
        }

        if (NewBranchName.Length == 0)
        {
            shell.Notify("请输入分支名。", isError: true);
            return;
        }

        var startPoint = SelectedBranch is { IsCurrent: false } start ? start.ShortName : null;

        await RunAsync($"创建分支 {NewBranchName}…", async () =>
        {
            var result = await services.Git.CreateBranchAsync(
                gitRoot, NewBranchName, startPoint, CheckoutAfterCreate, PushAfterCreate).ConfigureAwait(true);

            ReportGit("创建分支", result);
            if (result.Succeeded)
            {
                NewBranchName = string.Empty;
                await RefreshStatusAsync().ConfigureAwait(true);
                await LoadBranchesAsync().ConfigureAwait(true);
            }
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task MergeAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot || MergeSource is not { } source)
        {
            return;
        }

        var confirm = await shell.AskAsync(
            "确认合并",
            $"将 {source.ShortName} 合并到当前分支 {BranchLabel}？",
            "合并", "取消").ConfigureAwait(true);

        if (confirm != 0)
        {
            return;
        }

        await RunAsync($"合并 {source.ShortName}…", async () =>
        {
            var result = await services.Git.MergeAsync(gitRoot, source.ShortName).ConfigureAwait(true);
            await RefreshStatusAsync().ConfigureAwait(true);

            if (result.Outcome != GitOutcome.Conflict)
            {
                ReportGit("合并", result);
                return;
            }

            var files = result.ConflictedFiles.Count > 0
                ? string.Join('\n', result.ConflictedFiles.Take(20))
                : "（无法解析冲突文件列表，请在编辑器中查看）";

            var choice = await shell.AskAsync(
                "合并产生冲突",
                $"以下文件存在冲突：\n{files}",
                "在编辑器中打开", "中止合并", "稍后处理").ConfigureAwait(true);

            if (choice == 0)
            {
                OpenInEditor();
            }
            else if (choice == 1)
            {
                var abort = await services.Git.AbortMergeAsync(gitRoot).ConfigureAwait(true);
                ReportGit("中止合并", abort);
                await RefreshStatusAsync().ConfigureAwait(true);
            }
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task DeleteBranchAsync()
    {
        if (Record.GitRoot is not { Length: > 0 } gitRoot || SelectedBranch is not { } branch)
        {
            return;
        }

        if (branch.IsRemote)
        {
            shell.Notify("只支持删除本地分支。", isError: true);
            return;
        }

        if (branch.IsCurrent)
        {
            shell.Notify("不能删除当前所在的分支。", isError: true);
            return;
        }

        await RunAsync($"删除分支 {branch.ShortName}…", async () =>
        {
            var result = await services.Git.DeleteBranchAsync(gitRoot, branch.ShortName).ConfigureAwait(true);
            if (result.Succeeded)
            {
                ReportGit("删除分支", result);
                await LoadBranchesAsync().ConfigureAwait(true);
                return;
            }

            var choice = await shell.AskAsync(
                "分支尚未合并",
                $"{branch.ShortName} 还没有被完全合并，强制删除会丢失提交。",
                "强制删除", "取消").ConfigureAwait(true);

            if (choice != 0)
            {
                return;
            }

            var forced = await services.Git
                .DeleteBranchAsync(gitRoot, branch.ShortName, force: true).ConfigureAwait(true);
            ReportGit("强制删除分支", forced);
            await LoadBranchesAsync().ConfigureAwait(true);
        }).ConfigureAwait(true);
    }

    [RelayCommand]
    private void RunProfile(LaunchProfileRecord? profile)
    {
        if (profile is null)
        {
            return;
        }

        try
        {
            services.Supervisor.Start(new LaunchProfile
            {
                ProjectId = Record.Id,
                Name = profile.Name,
                Command = profile.Command,
                Arguments = profile.Arguments,
                WorkingDirectory = profile.WorkingDirectory ?? Record.Path,
                Environment = profile.Environment,
                CaptureHttp = profile.CaptureHttp,
                OpenUrl = profile.OpenUrl
            });

            shell.Notify($"已启动 {profile.Name}");
        }
        catch (Exception ex) when (ex is SystemException or IOException)
        {
            shell.Notify($"启动失败：{ex.Message}", isError: true);
        }
    }

    private async Task RunAsync(string busyText, Func<Task> action)
    {
        IsBusy = true;
        BusyText = busyText;
        try
        {
            await action().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or SystemException)
        {
            shell.Notify($"操作失败：{ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
            BusyText = null;
        }
    }

    private void Report(LaunchOutcome outcome) => shell.Notify(outcome.Message, !outcome.Success);

    private void ReportGit(string action, GitOperationResult result)
    {
        if (result.Succeeded)
        {
            shell.Notify($"{Title}：{action}成功。{Shorten(result.Message)}");
            return;
        }

        var prefix = result.Outcome switch
        {
            GitOutcome.AuthenticationRequired => "需要认证，请先在终端手动完成一次认证",
            GitOutcome.WorkingTreeDirty => "工作区有冲突的本地修改",
            GitOutcome.Conflict => "产生冲突",
            _ => "失败"
        };

        shell.Notify($"{Title}：{action}{prefix}。{Shorten(result.Message)}", isError: true);
    }

    private static string Shorten(string message)
    {
        var normalized = message.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= 200 ? normalized : normalized[..200] + "…";
    }

    private DiscoveredProject ToDiscovered() => new()
    {
        Path = Record.Path,
        Name = Record.Name,
        Kind = Record.Kind,
        MarkerFile = Record.MarkerFile,
        GitRoot = Record.GitRoot,
        ParentPath = Record.ParentPath
    };
}

public sealed class EditorChoice(ExternalTool editor, Action<ExternalTool?> open)
{
    public string DisplayName => editor.DisplayName;

    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open(editor));
}

public static class ProjectKindLabels
{
    public static string For(ProjectKind kind) => kind switch
    {
        ProjectKind.DotnetSolution => ".NET 解决方案",
        ProjectKind.DotnetProject => ".NET 项目",
        ProjectKind.Node => "Node",
        ProjectKind.Python => "Python",
        ProjectKind.Go => "Go",
        ProjectKind.Rust => "Rust",
        ProjectKind.Java => "Java",
        ProjectKind.GitRepository => "Git 仓库",
        _ => "未知"
    };
}
