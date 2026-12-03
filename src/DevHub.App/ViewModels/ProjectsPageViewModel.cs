using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed partial class ProjectsPageViewModel(AppServices services, IShell shell) : ViewModelBase
{
    private readonly List<ProjectItemViewModel> _all = [];
    private CancellationTokenSource? _scanCancellation;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _kindFilter = AllKinds;

    [ObservableProperty]
    private bool _favoritesOnly;

    [ObservableProperty]
    private ProjectItemViewModel? _selectedProject;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _scanStatus = string.Empty;

    [ObservableProperty]
    private bool _isBatchRunning;

    public const string AllKinds = "全部类型";

    public ObservableCollection<ProjectItemViewModel> Projects { get; } = [];

    public ObservableCollection<string> KindFilters { get; } = [AllKinds];

    public string Title => "项目";

    public void LoadFromDatabase()
    {
        _all.Clear();
        foreach (var record in services.Database.GetProjects())
        {
            _all.Add(new ProjectItemViewModel(services, shell, record));
        }

        RebuildKindFilters();
        ApplyFilter();
    }

    public async Task RefreshVisibleStatusesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var project in Projects.ToList())
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            await project.RefreshStatusAsync(cancellationToken).ConfigureAwait(true);
        }
    }

    public void AttachSessions(IReadOnlyList<ClaudeSessionItemViewModel> sessions)
    {
        foreach (var project in _all)
        {
            project.LoadSessions(sessions);
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnKindFilterChanged(string value) => ApplyFilter();

    partial void OnFavoritesOnlyChanged(bool value) => ApplyFilter();

    partial void OnSelectedProjectChanged(ProjectItemViewModel? value)
    {
        if (value is null)
        {
            return;
        }

        value.LoadProfiles();
        _ = value.RefreshStatusAsync();
        if (!value.BranchesLoaded && value.LoadBranchesCommand.CanExecute(null))
        {
            value.LoadBranchesCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task ScanAsync()
    {
        var workspaces = services.Database.GetWorkspaces();
        if (workspaces.Count == 0)
        {
            shell.Notify("还没有添加工作区，请在设置中添加一个根目录。", isError: true);
            return;
        }

        await _scanCancellation.CancelAndDisposeAsync().ConfigureAwait(true);
        _scanCancellation = new CancellationTokenSource();
        var token = _scanCancellation.Token;

        IsScanning = true;
        ScanStatus = "正在扫描…";

        try
        {
            foreach (var workspace in workspaces)
            {
                var options = new ScanOptions { MaxDepth = workspace.MaxDepth };
                foreach (var exclusion in workspace.Exclusions)
                {
                    options.ExcludedDirectoryNames.Add(exclusion);
                }

                var progress = new Progress<ScanProgress>(value =>
                    ScanStatus = $"已遍历 {value.DirectoriesVisited} 个目录，发现 {value.ProjectsFound} 个项目");

                var discovered = await services.Scanner
                    .ScanAsync([workspace.RootPath], options, progress, token)
                    .ConfigureAwait(true);

                services.Database.SyncProjects(workspace.Id, discovered);
                services.Database.MarkWorkspaceScanned(workspace.Id, DateTimeOffset.Now);
            }

            LoadFromDatabase();
            ScanStatus = $"扫描完成，共 {_all.Count} 个项目";
            shell.Notify(ScanStatus);
        }
        catch (OperationCanceledException)
        {
            ScanStatus = "扫描已取消";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ScanStatus = $"扫描失败：{ex.Message}";
            shell.Notify(ScanStatus, isError: true);
        }
        finally
        {
            IsScanning = false;
        }
    }

    [RelayCommand]
    private void CancelScan() => _scanCancellation?.Cancel();

    [RelayCommand]
    private async Task PullSelectedAsync()
    {
        var targets = Projects
            .Where(project => project.IsSelected && project.Record.GitRoot is { Length: > 0 })
            .ToList();

        if (targets.Count == 0)
        {
            shell.Notify("请先勾选要拉取的项目。", isError: true);
            return;
        }

        var confirm = await shell.AskAsync(
            "批量拉取",
            $"将对 {targets.Count} 个仓库执行 git pull。",
            "开始", "取消").ConfigureAwait(true);

        if (confirm != 0)
        {
            return;
        }

        IsBatchRunning = true;
        var succeeded = 0;
        var failed = new List<string>();

        try
        {
            var roots = targets.Select(project => project.Record.GitRoot!).Distinct().ToList();
            var progress = new Progress<(string Repository, Core.Git.GitOperationResult Result)>(report =>
            {
                if (report.Result.Succeeded)
                {
                    succeeded++;
                }
                else
                {
                    failed.Add(Path.GetFileName(Path.TrimEndingDirectorySeparator(report.Repository)));
                }

                ScanStatus = $"已完成 {succeeded + failed.Count}/{roots.Count}";
            });

            await services.Git
                .PullManyAsync(roots, services.PullStrategy, services.Settings.BatchPullConcurrency, progress)
                .ConfigureAwait(true);

            foreach (var project in targets)
            {
                await project.RefreshStatusAsync().ConfigureAwait(true);
            }

            ScanStatus = failed.Count == 0
                ? $"{succeeded} 个仓库拉取成功"
                : $"{succeeded} 个成功，{failed.Count} 个失败：{string.Join('、', failed.Take(5))}";
            shell.Notify(ScanStatus, failed.Count > 0);
        }
        finally
        {
            IsBatchRunning = false;
        }
    }

    [RelayCommand]
    private void SelectAll()
    {
        var target = Projects.Any(project => !project.IsSelected);
        foreach (var project in Projects)
        {
            project.IsSelected = target;
        }
    }

    private void RebuildKindFilters()
    {
        var kinds = _all.Select(project => project.KindLabel).Distinct().OrderBy(label => label).ToList();
        KindFilters.Clear();
        KindFilters.Add(AllKinds);
        foreach (var kind in kinds)
        {
            KindFilters.Add(kind);
        }

        if (!KindFilters.Contains(KindFilter))
        {
            KindFilter = AllKinds;
        }
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var previous = SelectedProject;

        var filtered = _all.Where(project =>
        {
            if (FavoritesOnly && !project.IsFavorite)
            {
                return false;
            }

            if (KindFilter != AllKinds && project.KindLabel != KindFilter)
            {
                return false;
            }

            if (query.Length == 0)
            {
                return true;
            }

            return project.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   project.Path.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   project.Record.Tags.Any(tag => tag.Contains(query, StringComparison.OrdinalIgnoreCase));
        });

        Projects.Clear();
        foreach (var project in filtered)
        {
            Projects.Add(project);
        }

        SelectedProject = previous is not null && Projects.Contains(previous)
            ? previous
            : Projects.FirstOrDefault();
    }
}

internal static class CancellationExtensions
{
    public static async Task CancelAndDisposeAsync(this CancellationTokenSource? source)
    {
        if (source is null)
        {
            return;
        }

        await source.CancelAsync().ConfigureAwait(true);
        source.Dispose();
    }
}
