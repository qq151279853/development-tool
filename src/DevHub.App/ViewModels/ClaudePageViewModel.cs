using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Claude;

namespace DevHub.App.ViewModels;

public sealed partial class ClaudePageViewModel(AppServices services, IShell shell) : ViewModelBase
{
    private const string AllProjects = "全部项目";

    private readonly List<ClaudeSessionItemViewModel> _all = [];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _projectFilter = AllProjects;

    [ObservableProperty]
    private bool _pinnedOnly;

    [ObservableProperty]
    private ClaudeSessionItemViewModel? _selectedSession;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _editTitle = string.Empty;

    [ObservableProperty]
    private string _editNote = string.Empty;

    [ObservableProperty]
    private bool _isActive;

    public ObservableCollection<ClaudeSessionItemViewModel> Sessions { get; } = [];

    public ObservableCollection<string> ProjectFilters { get; } = [AllProjects];

    public ObservableCollection<ClaudeMessage> Preview { get; } = [];

    public IReadOnlyList<ClaudeSessionItemViewModel> AllSessions => _all;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!services.SessionIndex.IsAvailable)
        {
            StatusText = "未找到 Claude 会话目录，请确认已安装并使用过 Claude Code。";
            return;
        }

        IsLoading = true;
        StatusText = "正在读取会话…";

        try
        {
            var meta = services.Database.GetSessionMeta();
            var sessions = await services.SessionIndex.DiscoverAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(true);

            _all.Clear();
            foreach (var session in sessions)
            {
                meta.TryGetValue(session.SessionId, out var sessionMeta);
                _all.Add(new ClaudeSessionItemViewModel(services, shell, session, sessionMeta));
            }

            RebuildProjectFilters();
            ApplyFilter();
            StatusText = $"共 {_all.Count} 个会话";
        }
        catch (OperationCanceledException)
        {
            StatusText = "读取已取消";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"读取失败：{ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnProjectFilterChanged(string value) => ApplyFilter();

    partial void OnPinnedOnlyChanged(bool value) => ApplyFilter();

    partial void OnSelectedSessionChanged(ClaudeSessionItemViewModel? value)
    {
        Preview.Clear();
        EditTitle = value?.Meta?.Title ?? string.Empty;
        EditNote = value?.Note ?? string.Empty;

        if (value is not null && IsActive)
        {
            _ = LoadPreviewAsync(value);
        }
    }

    partial void OnIsActiveChanged(bool value)
    {
        if (value && Preview.Count == 0 && SelectedSession is { } session)
        {
            _ = LoadPreviewAsync(session);
        }
        else if (!value)
        {
            Preview.Clear();
        }
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private void SaveMetadata()
    {
        if (SelectedSession is not { } session)
        {
            return;
        }

        session.Rename(EditTitle);
        session.SetNote(EditNote);
        shell.Notify("会话信息已保存。");
        ApplyFilter();
    }

    private async Task LoadPreviewAsync(ClaudeSessionItemViewModel session)
    {
        session.IsPreviewLoading = true;
        try
        {
            var messages = await Task.Run(() =>
                ClaudeSessionParser.ReadMessages(session.Session.FilePath, 300)).ConfigureAwait(true);

            Preview.Clear();
            if (!ReferenceEquals(session, SelectedSession))
            {
                return;
            }

            foreach (var message in messages.Where(item => !item.IsMeta && !item.IsSidechain))
            {
                Preview.Add(message);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            shell.Notify($"无法读取会话内容：{ex.Message}", isError: true);
        }
        finally
        {
            session.IsPreviewLoading = false;
        }
    }

    private void RebuildProjectFilters()
    {
        var projects = _all.Select(session => session.ProjectLabel).Distinct().OrderBy(name => name).ToList();
        ProjectFilters.Clear();
        ProjectFilters.Add(AllProjects);
        foreach (var project in projects)
        {
            ProjectFilters.Add(project);
        }

        if (!ProjectFilters.Contains(ProjectFilter))
        {
            ProjectFilter = AllProjects;
        }
    }

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var previous = SelectedSession;

        var filtered = _all.Where(session =>
        {
            if (PinnedOnly && !session.IsPinned)
            {
                return false;
            }

            if (ProjectFilter != AllProjects && session.ProjectLabel != ProjectFilter)
            {
                return false;
            }

            if (query.Length == 0)
            {
                return true;
            }

            return session.DisplayTitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   session.Session.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                   session.SessionId.Contains(query, StringComparison.OrdinalIgnoreCase);
        }).OrderByDescending(session => session.IsPinned)
          .ThenByDescending(session => session.Session.LastActivityAt);

        Sessions.Clear();
        foreach (var session in filtered)
        {
            Sessions.Add(session);
        }

        SelectedSession = previous is not null && Sessions.Contains(previous) ? previous : Sessions.FirstOrDefault();
    }
}
