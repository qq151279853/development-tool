using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.Core.Tests;

public sealed class DatabaseTests
{
    [Fact]
    public void SyncProjectsInsertsAndMarksMissingAsRemoved()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        var workspaceId = database.AddWorkspace("D:\\repos", 4, ["node_modules"]);
        database.SyncProjects(workspaceId,
        [
            Project("D:\\repos\\api", "api", ProjectKind.DotnetProject),
            Project("D:\\repos\\web", "web", ProjectKind.Node)
        ]);

        Assert.Equal(2, database.GetProjects().Count);

        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);

        var active = database.GetProjects();
        Assert.Single(active);
        Assert.Equal("api", active[0].Name);
        Assert.Equal(2, database.GetProjects(includeRemoved: true).Count);
    }

    [Fact]
    public void RescanRestoresPreviouslyRemovedProject()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        var workspaceId = database.AddWorkspace("D:\\repos", 4, []);
        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);
        database.SyncProjects(workspaceId, []);
        Assert.Empty(database.GetProjects());

        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);
        Assert.Single(database.GetProjects());
    }

    [Fact]
    public void PreservesUserMetadataAcrossRescan()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        var workspaceId = database.AddWorkspace("D:\\repos", 4, []);
        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);

        var project = database.GetProjects()[0];
        database.SetProjectFavorite(project.Id, true);
        database.SetProjectDisplayName(project.Id, "订单服务");
        database.SetProjectTags(project.Id, ["后端", "核心"]);

        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);

        var reloaded = database.GetProjects()[0];
        Assert.True(reloaded.Favorite);
        Assert.Equal("订单服务", reloaded.Title);
        Assert.Equal(["后端", "核心"], reloaded.Tags);
    }

    [Fact]
    public void AddWorkspaceIsIdempotentAndUpdatesSettings()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        var first = database.AddWorkspace("D:\\repos\\", 4, []);
        var second = database.AddWorkspace("D:\\repos", 6, ["dist"]);

        Assert.Equal(first, second);
        var workspace = Assert.Single(database.GetWorkspaces());
        Assert.Equal(6, workspace.MaxDepth);
        Assert.Equal(["dist"], workspace.Exclusions);
    }

    [Fact]
    public void RoundTripsLaunchProfiles()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        var workspaceId = database.AddWorkspace("D:\\repos", 4, []);
        database.SyncProjects(workspaceId, [Project("D:\\repos\\api", "api", ProjectKind.DotnetProject)]);
        var projectId = database.GetProjects()[0].Id;

        var id = database.SaveLaunchProfile(new LaunchProfileRecord
        {
            ProjectId = projectId,
            Name = "dotnet run",
            Command = "dotnet",
            Arguments = ["run", "--project", "api.csproj"],
            WorkingDirectory = "D:\\repos\\api",
            Environment = new Dictionary<string, string> { ["ASPNETCORE_ENVIRONMENT"] = "Development" },
            CaptureHttp = true,
            OpenUrl = "https://localhost:5001"
        });

        var profile = Assert.Single(database.GetLaunchProfiles(projectId));
        Assert.Equal(id, profile.Id);
        Assert.Equal(["run", "--project", "api.csproj"], profile.Arguments);
        Assert.Equal("Development", profile.Environment["ASPNETCORE_ENVIRONMENT"]);
        Assert.True(profile.CaptureHttp);

        database.DeleteLaunchProfile(id);
        Assert.Empty(database.GetLaunchProfiles(projectId));
    }

    [Fact]
    public void RoundTripsSessionMetadata()
    {
        using var temp = new TempDirectory();
        using var database = new DevHubDatabase(Path.Combine(temp.Path, "data.db"));

        database.SaveSessionMeta(new ClaudeSessionMetaRecord
        {
            SessionId = "abc-123",
            Title = "登录超时排查",
            Tags = ["bug"],
            Pinned = true,
            Note = "等待测试验证"
        });

        database.SaveSessionMeta(new ClaudeSessionMetaRecord
        {
            SessionId = "abc-123",
            Title = "登录超时排查（已修复）",
            Pinned = false
        });

        var meta = database.GetSessionMeta()["abc-123"];
        Assert.Equal("登录超时排查（已修复）", meta.Title);
        Assert.False(meta.Pinned);
    }

    [Fact]
    public void SettingsStoreRoundTripsAndRecoversFromCorruptFile()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "settings.json");
        var store = new SettingsStore(path);

        Assert.Equal(AppTheme.System, store.Load().Theme);

        store.Save(new AppSettings { Theme = AppTheme.Dark, DefaultTerminalId = "pwsh", BatchPullConcurrency = 8 });

        var loaded = store.Load();
        Assert.Equal(AppTheme.Dark, loaded.Theme);
        Assert.Equal("pwsh", loaded.DefaultTerminalId);
        Assert.Equal(8, loaded.BatchPullConcurrency);

        File.WriteAllText(path, "{ not json");
        Assert.Equal(AppTheme.System, store.Load().Theme);
    }

    private static DiscoveredProject Project(string path, string name, ProjectKind kind) =>
        new() { Path = path, Name = name, Kind = kind, GitRoot = path };
}
