using DevHub.Core.Claude;
using DevHub.Core.Git;
using DevHub.Core.Processes;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.App.Services;

public sealed class AppServices : IAsyncDisposable
{
    private AppServices(
        SettingsStore settingsStore,
        AppSettings settings,
        DevHubDatabase database,
        RingBufferCommandLog commandLog,
        ProcessRunner processRunner,
        GitService git,
        ClaudeCli claude,
        ClaudeSessionIndex sessionIndex,
        ProcessSupervisor supervisor,
        IReadOnlyList<ExternalTool> tools)
    {
        SettingsStore = settingsStore;
        Settings = settings;
        Database = database;
        CommandLog = commandLog;
        ProcessRunner = processRunner;
        Git = git;
        Claude = claude;
        SessionIndex = sessionIndex;
        Supervisor = supervisor;
        Tools = tools;
    }

    public SettingsStore SettingsStore { get; }

    public AppSettings Settings { get; }

    public DevHubDatabase Database { get; }

    public RingBufferCommandLog CommandLog { get; }

    public ProcessRunner ProcessRunner { get; }

    public GitService Git { get; }

    public ClaudeCli Claude { get; }

    public ClaudeSessionIndex SessionIndex { get; }

    public ProcessSupervisor Supervisor { get; }

    public WorkspaceScanner Scanner { get; } = new();

    public IReadOnlyList<ExternalTool> Tools { get; }

    public string? GitVersion { get; private set; }

    public string? ClaudeVersion { get; private set; }

    public IEnumerable<ExternalTool> Editors => Tools.Where(tool => tool.Kind == ExternalToolKind.Editor);

    public IEnumerable<ExternalTool> Terminals => Tools.Where(tool => tool.Kind == ExternalToolKind.Terminal);

    public static AppServices Create()
    {
        AppPaths.EnsureDataDirectory();

        var settingsStore = new SettingsStore();
        var settings = settingsStore.Load();
        var database = new DevHubDatabase();
        var commandLog = new RingBufferCommandLog();
        var processRunner = new ProcessRunner(commandLog);

        return new AppServices(
            settingsStore,
            settings,
            database,
            commandLog,
            processRunner,
            new GitService(processRunner, settings.GitExecutable),
            new ClaudeCli(processRunner, settings.ClaudeExecutable),
            new ClaudeSessionIndex(store: database),
            new ProcessSupervisor(),
            ExternalToolDetector.DetectAll());
    }

    public async Task DetectToolVersionsAsync(CancellationToken cancellationToken = default)
    {
        GitVersion = await Git.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        ClaudeVersion = await Claude.GetVersionAsync(cancellationToken).ConfigureAwait(false);
    }

    public ExternalTool? DefaultEditor =>
        Editors.FirstOrDefault(tool => tool.Id == Settings.DefaultEditorId) ?? Editors.FirstOrDefault();

    public ExternalTool? EditorFor(ProjectKind kind) =>
        ResolveEditor(Editors.ToList(), kind, Settings.EditorByProjectKind, DefaultEditor);

    public static ExternalTool? ResolveEditor(
        IReadOnlyList<ExternalTool> editors,
        ProjectKind kind,
        IReadOnlyDictionary<string, string> overrides,
        ExternalTool? fallback)
    {
        if (overrides.TryGetValue(kind.ToString(), out var configuredId) &&
            editors.FirstOrDefault(tool => tool.Id == configuredId) is { } configured)
        {
            return configured;
        }

        foreach (var candidateId in PreferredEditorIds(kind))
        {
            if (editors.FirstOrDefault(tool => tool.Id == candidateId) is { } preferred)
            {
                return preferred;
            }
        }

        return fallback ?? editors.FirstOrDefault();
    }

    public static IReadOnlyList<string> PreferredEditorIds(ProjectKind kind) => kind switch
    {
        ProjectKind.DotnetSolution or ProjectKind.DotnetProject =>
            ["visualstudio", "rider", "vscode", "cursor"],
        _ => ["vscode", "cursor", "rider", "visualstudio"]
    };

    public ExternalTool? DefaultTerminal =>
        Terminals.FirstOrDefault(tool => tool.Id == Settings.DefaultTerminalId) ?? Terminals.FirstOrDefault();

    public PullStrategy PullStrategy =>
        Enum.TryParse<PullStrategy>(Settings.PullStrategy, ignoreCase: true, out var strategy)
            ? strategy
            : PullStrategy.Default;

    public void SaveSettings() => SettingsStore.Save(Settings);

    public async ValueTask DisposeAsync()
    {
        await Supervisor.DisposeAsync().ConfigureAwait(false);
        Database.Dispose();
    }
}
