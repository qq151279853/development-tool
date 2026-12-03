using DevHub.Core.Projects;

namespace DevHub.Core.Tests;

public sealed class LaunchProfileTemplatesTests
{
    [Fact]
    public void BuildsDotnetRunProfileForProject()
    {
        var project = new DiscoveredProject
        {
            Path = "D:\\repo\\src\\Api",
            Name = "Api",
            Kind = ProjectKind.DotnetProject,
            MarkerFile = "Api.csproj"
        };

        var profiles = LaunchProfileTemplates.ForProject(project);

        var run = profiles[0];
        Assert.Equal("dotnet run", run.Name);
        Assert.Equal("dotnet", run.Command);
        Assert.Equal(["run", "--project", "D:\\repo\\src\\Api\\Api.csproj"], run.Arguments);
        Assert.Equal("D:\\repo\\src\\Api", run.WorkingDirectory);
    }

    [Fact]
    public void BuildsBuildAndTestProfilesForSolution()
    {
        var project = new DiscoveredProject
        {
            Path = "D:\\repo",
            Name = "repo",
            Kind = ProjectKind.DotnetSolution,
            MarkerFile = "App.sln"
        };

        var names = LaunchProfileTemplates.ForProject(project).Select(profile => profile.Name).ToList();

        Assert.Equal(["dotnet build", "dotnet test"], names);
    }

    [Fact]
    public void BuildsOneProfilePerNodeScript()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("package.json", """{"scripts":{"dev":"vite","build":"vite build"}}""");

        var project = new DiscoveredProject
        {
            Path = temp.Path,
            Name = "web",
            Kind = ProjectKind.Node,
            MarkerFile = "package.json"
        };

        var profiles = LaunchProfileTemplates.ForProject(project);

        Assert.Equal(["npm run dev", "npm run build"], profiles.Select(profile => profile.Name));
        Assert.Equal(["run", "dev"], profiles[0].Arguments);
    }

    [Fact]
    public void FallsBackToNpmStartWhenNoScripts()
    {
        using var temp = new TempDirectory();
        temp.CreateFile("package.json", "{}");

        var project = new DiscoveredProject
        {
            Path = temp.Path,
            Name = "web",
            Kind = ProjectKind.Node,
            MarkerFile = "package.json"
        };

        Assert.Equal("npm start", LaunchProfileTemplates.ForProject(project)[0].Name);
    }

    [Fact]
    public void ReturnsEmptyScriptsForMalformedPackageJson()
    {
        using var temp = new TempDirectory();
        var file = temp.CreateFile("package.json", "{ broken");

        Assert.Empty(LaunchProfileTemplates.ReadPackageScripts(file));
    }

    [Fact]
    public void ReturnsNoProfilesForUnknownKind()
    {
        var project = new DiscoveredProject
        {
            Path = "D:\\repo",
            Name = "repo",
            Kind = ProjectKind.GitRepository
        };

        Assert.Empty(LaunchProfileTemplates.ForProject(project));
    }
}
