using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Claude;
using DevHub.Core.Processes;
using DevHub.Data;

namespace DevHub.App.ViewModels;

public sealed partial class ClaudeSessionItemViewModel(
    AppServices services,
    IShell shell,
    ClaudeSessionInfo session,
    ClaudeSessionMetaRecord? meta) : ViewModelBase
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    [NotifyPropertyChangedFor(nameof(LastActivityLabel))]
    [NotifyPropertyChangedFor(nameof(MessageCountLabel))]
    private ClaudeSessionInfo _session = session;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayTitle))]
    [NotifyPropertyChangedFor(nameof(IsPinned))]
    [NotifyPropertyChangedFor(nameof(Note))]
    private ClaudeSessionMetaRecord? _meta = meta;

    [ObservableProperty]
    private bool _isPreviewLoading;

    public string DisplayTitle => Meta?.Title is { Length: > 0 } title ? title : Session.DisplayTitle;

    public string SessionId => Session.SessionId;

    public string ProjectLabel => Session.WorkingDirectory is { Length: > 0 } directory
        ? Path.GetFileName(Path.TrimEndingDirectorySeparator(directory))
        : "未知项目";

    public string ProjectPath => Session.WorkingDirectory ?? string.Empty;

    public string LastActivityLabel => Session.LastActivityAt is { } time
        ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
        : "—";

    public string MessageCountLabel => $"{Session.MessageCount} 条消息";

    public string BranchLabel => Session.GitBranch is { Length: > 0 } branch ? branch : "—";

    public string SizeLabel => Session.FileSizeBytes switch
    {
        < 1024 => $"{Session.FileSizeBytes} B",
        < 1024 * 1024 => $"{Session.FileSizeBytes / 1024.0:F1} KB",
        _ => $"{Session.FileSizeBytes / (1024.0 * 1024.0):F1} MB"
    };

    public bool IsPinned => Meta?.Pinned ?? false;

    public bool ParseFailed => Session.ParseFailed;

    public string? Note => Meta?.Note;

    [RelayCommand]
    private void Resume() => Launch(ClaudeLaunchMode.Resume);

    [RelayCommand]
    private void Fork() => Launch(ClaudeLaunchMode.Fork);

    [RelayCommand]
    private void TogglePin()
    {
        var updated = (Meta ?? new ClaudeSessionMetaRecord { SessionId = SessionId }) with
        {
            Pinned = !IsPinned,
            UpdatedAt = DateTimeOffset.Now
        };

        services.Database.SaveSessionMeta(updated);
        Meta = updated;
    }

    [RelayCommand]
    private void RevealFile() => ExternalToolLauncher.RevealInFileManager(Session.FilePath);

    public void Rename(string? title)
    {
        var updated = (Meta ?? new ClaudeSessionMetaRecord { SessionId = SessionId }) with
        {
            Title = string.IsNullOrWhiteSpace(title) ? null : title.Trim(),
            UpdatedAt = DateTimeOffset.Now
        };

        services.Database.SaveSessionMeta(updated);
        Meta = updated;
    }

    public void SetNote(string? note)
    {
        var updated = (Meta ?? new ClaudeSessionMetaRecord { SessionId = SessionId }) with
        {
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            UpdatedAt = DateTimeOffset.Now
        };

        services.Database.SaveSessionMeta(updated);
        Meta = updated;
    }

    private void Launch(ClaudeLaunchMode mode)
    {
        if (Session.WorkingDirectory is not { Length: > 0 } directory || !Directory.Exists(directory))
        {
            shell.Notify($"会话原始目录不存在：{Session.WorkingDirectory}", isError: true);
            return;
        }

        if (services.DefaultTerminal is not { SupportsRunningCommand: true } terminal)
        {
            shell.Notify("未找到支持运行命令的终端。", isError: true);
            return;
        }

        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = directory,
            Mode = mode,
            SessionId = SessionId
        });

        var outcome = ExternalToolLauncher.RunInTerminal(
            terminal, directory, services.Claude.Executable, arguments);
        shell.Notify(outcome.Message, !outcome.Success);
    }
}
