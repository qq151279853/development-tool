using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Git;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed record WorkspaceOption(long Id, string Label)
{
    public bool IsAll => Id == 0;

    public override string ToString() => Label;
}

public sealed partial class ProjectsPageViewModel(AppServices services, IShell shell) : ViewModelBase
{
    public const string AllKinds = "全部类型";

    private static readonly WorkspaceOption AllWorkspaces = new(0, "全部工作区");

    private readonly List<ProjectItemViewModel> _all = [];

    private CancellationTokenSource? _scanCancellation;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _kindFilter = AllKinds;

    [ObservableProperty]
    private WorkspaceOption _selectedWorkspace = AllWorkspaces;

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

    public ObservableCollection<ProjectItemViewModel> Projects { get; } = [];

    public ObservableCollection<string> KindFilters { get; } = [AllKinds];

    public ObservableCollection<WorkspaceOption> WorkspaceFilters { get; } = [AllWorkspaces];

    public string ScanButtonLabel =>
        SelectedWorkspace.IsAll ? "扫描全部工作区" : $"扫描 {ShortLabel(SelectedWorkspace.Label)}";

    public void LoadFromDatabase()
    {
        _all.Clear();
        foreach (var record in services.Database.GetProjects())
        {
            _all.Add(new ProjectItemViewModel(services, shell, record));
        }

        RebuildWorkspaceFilters();
        RebuildKindFilters();
        ApplyFilter();
    }

    public async Task RefreshVisibleStatusesAsync(CancellationToken cancellationToken = default)
    {
        var visible = EnumerateVisible().ToList();
        var byRepository = visible
            .Where(project => project.Record.GitRoot is { Length: > 0 })
            .GroupBy(project => project.Record.GitRoot!, StringComparer.OrdinalIgnoreCase);

        foreach (var group in byRepository)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            GitStatus status;
            try
            {
                status = await services.Git.GetStatusAsync(group.Key, cancellationToken).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            foreach (var project in group)
            {
                project.GitStatus = status;
            }
        }
    }

    public void RefreshEditorPreferences()
    {
        foreach (var project in _all)
        {
            project.RefreshEditorPreferences();
        }
    }

    public void AttachSessions(IReadOnlyList<ClaudeSessionItemViewModel> sessions)
    {
        foreach (var project in _all)
        {
            project.LoadSessions(sessions);
        }
    }

    public IEnumerable<ProjectItemViewModel> EnumerateVisible()
    {
        foreach (var root in Projects)
        {
            foreach (var project in Flatten(root))
            {
                yield return project;
            }
        }
    }

    private static IEnumerable<ProjectItemViewModel> Flatten(ProjectItemViewModel project)
    {
        yield return project;
        foreach (var child in project.Children)
        {
            foreach (var descendant in Flatten(child))
            {
                yield return descendant;
            }
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnKindFilterChanged(string value) => ApplyFilter();

    partial void OnFavoritesOnlyChanged(bool value) => ApplyFilter();

    partial void OnSelectedWorkspaceChanged(WorkspaceOption value)
    {
        OnPropertyChanged(nameof(ScanButtonLabel));
        ApplyFilter();
    }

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

        if (!SelectedWorkspace.IsAll)
        {
            workspaces = workspaces.Where(workspace => workspace.Id == SelectedWorkspace.Id).ToList();
            if (workspaces.Count == 0)
            {
                SelectedWorkspace = AllWorkspaces;
                return;
            }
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

                var label = ShortLabel(workspace.RootPath);
                var progress = new Progress<ScanProgress>(value =>
                    ScanStatus = $"{label}：已遍历 {value.DirectoriesVisited} 个目录，发现 {value.ProjectsFound} 个项目");

                var discovered = await services.Scanner
                    .ScanAsync([workspace.RootPath], options, progress, token)
                    .ConfigureAwait(true);

                services.Database.SyncProjects(workspace.Id, discovered);
                services.Database.MarkWorkspaceScanned(workspace.Id, DateTimeOffset.Now);
            }

            LoadFromDatabase();
            ScanStatus = $"扫描完成，共 {Projects.Count} 个顶层条目 / {_all.Count} 个项目";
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
        var targets = EnumerateVisible()
            .Where(project => project.IsSelected && project.Record.GitRoot is { Length: > 0 })
            .ToList();

        if (targets.Count == 0)
        {
            shell.Notify("请先勾选要拉取的项目。", isError: true);
            return;
        }

        var roots = targets
            .Select(project => project.Record.GitRoot!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var confirm = await shell.AskAsync(
            "批量拉取",
            roots.Count == targets.Count
                ? $"将对 {roots.Count} 个仓库执行 git pull。"
                : $"勾选了 {targets.Count} 个项目，去重后对 {roots.Count} 个仓库执行 git pull。",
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
            var progress = new Progress<(string Repository, GitOperationResult Result)>(report =>
            {
                if (report.Result.Succeeded)
                {
                    succeeded++;
                }
                else
                {
                    failed.Add(ShortLabel(report.Repository));
                }

                ScanStatus = $"已完成 {succeeded + failed.Count}/{roots.Count}";
            });

            await services.Git
                .PullManyAsync(roots, services.PullStrategy, services.Settings.BatchPullConcurrency, progress)
                .ConfigureAwait(true);

            await RefreshVisibleStatusesAsync().ConfigureAwait(true);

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
        var visible = EnumerateVisible().ToList();
        var target = visible.Any(project => !project.IsSelected);
        foreach (var project in visible)
        {
            project.IsSelected = target;
        }
    }

    [RelayCommand]
    private void ExpandAll() => SetExpansion(true);

    [RelayCommand]
    private void CollapseAll() => SetExpansion(false);

    private void SetExpansion(bool expanded)
    {
        foreach (var project in EnumerateVisible())
        {
            project.IsExpanded = expanded;
        }
    }

    private void RebuildWorkspaceFilters()
    {
        var previous = SelectedWorkspace.Id;
        WorkspaceFilters.Clear();
        WorkspaceFilters.Add(AllWorkspaces);

        foreach (var workspace in services.Database.GetWorkspaces())
        {
            WorkspaceFilters.Add(new WorkspaceOption(workspace.Id, workspace.RootPath));
        }

        SelectedWorkspace = WorkspaceFilters.FirstOrDefault(option => option.Id == previous) ?? AllWorkspaces;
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

        var inScope = _all.Where(InWorkspace).ToList();
        var byPath = inScope.ToDictionary(
            project => project.Record.Path,
            project => project,
            StringComparer.OrdinalIgnoreCase);

        var childrenByParent = inScope
            .Where(project => HasVisibleParent(project, byPath))
            .GroupBy(project => project.Record.ParentPath!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.OrdinalIgnoreCase);

        var matched = inScope.Where(project => Matches(project, query)).ToHashSet();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Projects.Clear();

        foreach (var root in inScope)
        {
            if (HasVisibleParent(root, byPath))
            {
                continue;
            }

            if (Include(root, ancestorMatched: false))
            {
                Projects.Add(root);
            }
        }

        SelectedProject = previous is not null && EnumerateVisible().Contains(previous)
            ? previous
            : Projects.FirstOrDefault();

        bool Include(ProjectItemViewModel project, bool ancestorMatched)
        {
            if (!visited.Add(project.Record.Path))
            {
                return false;
            }

            var effective = ancestorMatched || matched.Contains(project);
            var included = new List<ProjectItemViewModel>();

            foreach (var child in childrenByParent.GetValueOrDefault(project.Record.Path) ?? [])
            {
                if (Include(child, effective))
                {
                    included.Add(child);
                }
            }

            project.SetChildren(included);
            return effective || included.Count > 0;
        }
    }

    private static bool HasVisibleParent(
        ProjectItemViewModel project,
        Dictionary<string, ProjectItemViewModel> byPath) =>
        project.Record.ParentPath is { Length: > 0 } parent && byPath.ContainsKey(parent);

    private bool InWorkspace(ProjectItemViewModel project) =>
        SelectedWorkspace.IsAll || project.Record.WorkspaceId == SelectedWorkspace.Id;

    private bool Matches(ProjectItemViewModel project, string query)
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
    }

    private static string ShortLabel(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        return name.Length > 0 ? name : path;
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
