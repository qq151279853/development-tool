using DevHub.App.Services;
using DevHub.App.ViewModels;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.Core.Tests;

public sealed class ProjectTreeTests : IDisposable
{
    private readonly TempDirectory _dataDirectory = new();
    private readonly string? _previousDataDirectory;

    public ProjectTreeTests()
    {
        _previousDataDirectory = Environment.GetEnvironmentVariable(AppPaths.DataDirectoryVariable);
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, _dataDirectory.Path);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, _previousDataDirectory);
        _dataDirectory.Dispose();
    }

    [Fact]
    public async Task SolutionBecomesRootAndItsProjectsBecomeChildren()
    {
        await using var services = AppServices.Create();
        var workspace = services.Database.AddWorkspace("D:\\repos", 4, []);
        services.Database.SyncProjects(workspace,
        [
            Project("D:\\repos\\app", "app", ProjectKind.DotnetSolution),
            Project("D:\\repos\\app\\src\\Api", "Api", ProjectKind.DotnetProject, "D:\\repos\\app"),
            Project("D:\\repos\\app\\src\\Core", "Core", ProjectKind.DotnetProject, "D:\\repos\\app")
        ]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();

        var solution = Assert.Single(page.Projects);
        Assert.Equal("app", solution.Title);
        Assert.Equal(["Api", "Core"], solution.Children.Select(child => child.Title).Order());
        Assert.Equal("2 个子项目", solution.ChildCountLabel);
        Assert.Equal(3, page.EnumerateVisible().Count());
    }

    [Fact]
    public async Task NestsThreeLevelsRepositoryThenSolutionThenProject()
    {
        await using var services = AppServices.Create();
        var workspace = services.Database.AddWorkspace("D:\\repos", 6, []);
        services.Database.SyncProjects(workspace,
        [
            Project("D:\\repos\\mono", "mono", ProjectKind.GitRepository),
            Project("D:\\repos\\mono\\services", "services", ProjectKind.DotnetSolution, "D:\\repos\\mono"),
            Project("D:\\repos\\mono\\services\\Api", "Api", ProjectKind.DotnetProject, "D:\\repos\\mono\\services")
        ]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();

        var repository = Assert.Single(page.Projects);
        var solution = Assert.Single(repository.Children);
        var project = Assert.Single(solution.Children);

        Assert.Equal("mono", repository.Title);
        Assert.Equal("services", solution.Title);
        Assert.Equal("Api", project.Title);
    }

    [Fact]
    public async Task WorkspaceFilterLimitsTheTreeToOneWorkspace()
    {
        await using var services = AppServices.Create();
        var work = services.Database.AddWorkspace("D:\\work", 4, []);
        var personal = services.Database.AddWorkspace("D:\\personal", 4, []);
        services.Database.SyncProjects(work, [Project("D:\\work\\billing", "billing", ProjectKind.DotnetSolution)]);
        services.Database.SyncProjects(personal, [Project("D:\\personal\\blog", "blog", ProjectKind.Node)]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();

        Assert.Equal(3, page.WorkspaceFilters.Count);
        Assert.Equal(2, page.Projects.Count);

        page.SelectedWorkspace = page.WorkspaceFilters.Single(option => option.Label == "D:\\work");

        Assert.Equal("billing", Assert.Single(page.Projects).Title);
        Assert.Contains("work", page.ScanButtonLabel, StringComparison.Ordinal);

        page.SelectedWorkspace = page.WorkspaceFilters.Single(option => option.IsAll);
        Assert.Equal(2, page.Projects.Count);
        Assert.Equal("扫描全部工作区", page.ScanButtonLabel);
    }

    [Fact]
    public async Task SearchingForAChildKeepsItsSolutionVisible()
    {
        await using var services = AppServices.Create();
        var workspace = services.Database.AddWorkspace("D:\\repos", 4, []);
        services.Database.SyncProjects(workspace,
        [
            Project("D:\\repos\\app", "app", ProjectKind.DotnetSolution),
            Project("D:\\repos\\app\\src\\Billing", "Billing", ProjectKind.DotnetProject, "D:\\repos\\app"),
            Project("D:\\repos\\app\\src\\Core", "Core", ProjectKind.DotnetProject, "D:\\repos\\app"),
            Project("D:\\repos\\blog", "blog", ProjectKind.Node)
        ]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();

        page.SearchText = "Billing";

        var solution = Assert.Single(page.Projects);
        Assert.Equal("app", solution.Title);
        Assert.Equal("Billing", Assert.Single(solution.Children).Title);
    }

    [Fact]
    public async Task SearchingForASolutionKeepsAllOfItsProjects()
    {
        await using var services = AppServices.Create();
        var workspace = services.Database.AddWorkspace("D:\\repos", 4, []);
        services.Database.SyncProjects(workspace,
        [
            Project("D:\\repos\\app", "app", ProjectKind.DotnetSolution),
            Project("D:\\repos\\app\\src\\Billing", "Billing", ProjectKind.DotnetProject, "D:\\repos\\app"),
            Project("D:\\repos\\app\\src\\Core", "Core", ProjectKind.DotnetProject, "D:\\repos\\app")
        ]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();

        page.SearchText = "app";

        var solution = Assert.Single(page.Projects);
        Assert.Equal(2, solution.Children.Count);
    }

    [Fact]
    public async Task SelectAllCoversChildrenNotJustRoots()
    {
        await using var services = AppServices.Create();
        var workspace = services.Database.AddWorkspace("D:\\repos", 4, []);
        services.Database.SyncProjects(workspace,
        [
            Project("D:\\repos\\app", "app", ProjectKind.DotnetSolution),
            Project("D:\\repos\\app\\src\\Api", "Api", ProjectKind.DotnetProject, "D:\\repos\\app")
        ]);

        var page = new ProjectsPageViewModel(services, new SilentShell());
        page.LoadFromDatabase();
        page.SelectAllCommand.Execute(null);

        Assert.All(page.EnumerateVisible(), project => Assert.True(project.IsSelected));

        page.SelectAllCommand.Execute(null);
        Assert.All(page.EnumerateVisible(), project => Assert.False(project.IsSelected));
    }

    private static DiscoveredProject Project(string path, string name, ProjectKind kind, string? parent = null) =>
        new()
        {
            Path = path,
            Name = name,
            Kind = kind,
            GitRoot = path,
            ParentPath = parent
        };

    private sealed class SilentShell : IShell
    {
        public void Notify(string message, bool isError = false)
        {
        }

        public Task<int> AskAsync(string title, string message, params string[] options) => Task.FromResult(0);
    }
}
