using DevHub.Core.Projects;

namespace DevHub.Core.Tests;

public sealed class WorkspaceScannerTests
{
    [Fact]
    public void FindsProjectsOfEachKind()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("api/api.csproj");
        temp.CreateFile("web/package.json", "{}");
        temp.CreateFile("tool/Cargo.toml");
        temp.CreateFile("service/go.mod");
        temp.CreateFile("script/pyproject.toml");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Equal(ProjectKind.DotnetProject, Find(projects, "api").Kind);
        Assert.Equal(ProjectKind.Node, Find(projects, "web").Kind);
        Assert.Equal(ProjectKind.Rust, Find(projects, "tool").Kind);
        Assert.Equal(ProjectKind.Go, Find(projects, "service").Kind);
        Assert.Equal(ProjectKind.Python, Find(projects, "script").Kind);
    }

    [Fact]
    public void StopsDescendingIntoDetectedNonSolutionProject()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("web/package.json", "{}");
        temp.CreateFile("web/nested/package.json", "{}");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Single(projects, project => project.Kind == ProjectKind.Node);
    }

    [Fact]
    public void DescendsIntoSolutionAndLinksChildProjects()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("repo/App.sln");
        temp.CreateFile("repo/src/Core/Core.csproj");
        temp.CreateFile("repo/src/Api/Api.csproj");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        var solution = Find(projects, "repo");
        Assert.Equal(ProjectKind.DotnetSolution, solution.Kind);

        var children = projects.Where(project => project.ParentPath == solution.Path).ToList();
        Assert.Equal(2, children.Count);
        Assert.All(children, child => Assert.Equal(ProjectKind.DotnetProject, child.Kind));
    }

    [Fact]
    public void SkipsExcludedAndHiddenDirectories()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("node_modules/pkg/package.json", "{}");
        temp.CreateFile("bin/tool/package.json", "{}");
        temp.CreateFile(".hidden/app/package.json", "{}");
        temp.CreateFile("real/package.json", "{}");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Single(projects);
        Assert.Equal("real", projects[0].Name);
    }

    [Fact]
    public void RespectsMaxDepth()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("a/b/c/d/deep/package.json", "{}");

        var shallow = new WorkspaceScanner().Scan(temp.Path, new ScanOptions { MaxDepth = 2 });
        var deep = new WorkspaceScanner().Scan(temp.Path, new ScanOptions { MaxDepth = 6 });

        Assert.Empty(shallow);
        Assert.Single(deep);
    }

    [Fact]
    public void DetectsGitRootForProjectsBelowRepositoryRoot()
    {
        using var temp = new TempDirectory();
        var repository = temp.CreateDirectory("repo");
        temp.CreateDirectory("repo", ".git");
        temp.CreateFile("repo/src/Api/Api.csproj");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        var api = Find(projects, "Api");
        Assert.Equal(repository, api.GitRoot);
        Assert.True(api.IsGitRepository);
    }

    [Fact]
    public void LinksProjectsBeneathBareGitRepositoryToThatRepository()
    {
        using var temp = new TempDirectory();
        var repository = temp.CreateDirectory("repo");
        temp.CreateDirectory("repo", ".git");
        temp.CreateFile("repo/src/Api/Api.csproj");
        temp.CreateFile("repo/web/package.json", "{}");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Equal(ProjectKind.GitRepository, Find(projects, "repo").Kind);
        Assert.Equal(repository, Find(projects, "Api").ParentPath);
        Assert.Equal(repository, Find(projects, "web").ParentPath);
    }

    [Fact]
    public void NestsSolutionInsideRepositoryAndProjectsInsideSolution()
    {
        using var temp = new TempDirectory();
        var repository = temp.CreateDirectory("repo");
        temp.CreateDirectory("repo", ".git");
        var solution = temp.CreateDirectory("repo", "services");
        temp.CreateFile("repo/services/App.sln");
        temp.CreateFile("repo/services/src/Api/Api.csproj");

        var projects = new WorkspaceScanner().Scan(temp.Path, new ScanOptions { MaxDepth = 6 });

        Assert.Null(Find(projects, "repo").ParentPath);
        Assert.Equal(repository, Find(projects, "services").ParentPath);
        Assert.Equal(solution, Find(projects, "Api").ParentPath);
    }

    [Fact]
    public void TopLevelProjectsOutsideAnyContainerHaveNoParent()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("standalone/package.json", "{}");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Null(Assert.Single(projects).ParentPath);
    }

    [Fact]
    public void ReportsBareGitRepositoryWithoutOtherMarkers()
    {
        using var temp = new TempDirectory();
        temp.CreateDirectory("docs", ".git");

        var projects = new WorkspaceScanner().Scan(temp.Path);

        Assert.Single(projects);
        Assert.Equal(ProjectKind.GitRepository, projects[0].Kind);
    }

    [Fact]
    public void ReportsProgressAndHonoursCancellation()
    {
        using var temp = new TempDirectory();
        for (var i = 0; i < 20; i++)
        {
            temp.CreateFile($"p{i}/package.json", "{}");
        }

        var reports = new List<ScanProgress>();
        var progress = new Progress<ScanProgress>(reports.Add);
        var projects = new WorkspaceScanner().Scan(temp.Path, progress: new SynchronousProgress(reports.Add));

        Assert.Equal(20, projects.Count);
        Assert.NotEmpty(reports);
        _ = progress;

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            new WorkspaceScanner().Scan(temp.Path, cancellationToken: cancellation.Token));
    }

    [Fact]
    public void IgnoresMissingRoot()
    {
        var projects = new WorkspaceScanner().Scan(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));
        Assert.Empty(projects);
    }

    private static DiscoveredProject Find(IReadOnlyList<DiscoveredProject> projects, string name) =>
        projects.Single(project => project.Name == name);

    private sealed class SynchronousProgress(Action<ScanProgress> handler) : IProgress<ScanProgress>
    {
        public void Report(ScanProgress value) => handler(value);
    }
}
