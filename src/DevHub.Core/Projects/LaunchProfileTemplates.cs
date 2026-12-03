using System.Text.Json;
using DevHub.Core.Processes;

namespace DevHub.Core.Projects;

public static class LaunchProfileTemplates
{
    public static IReadOnlyList<LaunchProfile> ForProject(DiscoveredProject project)
    {
        return project.Kind switch
        {
            ProjectKind.DotnetProject => BuildDotnetProfiles(project),
            ProjectKind.DotnetSolution => BuildSolutionProfiles(project),
            ProjectKind.Node => BuildNodeProfiles(project),
            ProjectKind.Python => BuildPythonProfiles(project),
            ProjectKind.Go =>
            [
                Profile(project, "go run", "go", ["run", "./..."]),
                Profile(project, "go build", "go", ["build", "./..."])
            ],
            ProjectKind.Rust =>
            [
                Profile(project, "cargo run", "cargo", ["run"]),
                Profile(project, "cargo build", "cargo", ["build"])
            ],
            _ => []
        };
    }

    private static IReadOnlyList<LaunchProfile> BuildDotnetProfiles(DiscoveredProject project)
    {
        var projectFile = project.MarkerFile is { Length: > 0 } marker
            ? Path.Combine(project.Path, marker)
            : project.Path;

        return
        [
            Profile(project, "dotnet run", "dotnet", ["run", "--project", projectFile]),
            Profile(project, "dotnet build", "dotnet", ["build", projectFile]),
            Profile(project, "dotnet watch", "dotnet", ["watch", "--project", projectFile, "run"])
        ];
    }

    private static IReadOnlyList<LaunchProfile> BuildSolutionProfiles(DiscoveredProject project)
    {
        var solutionFile = project.MarkerFile is { Length: > 0 } marker
            ? Path.Combine(project.Path, marker)
            : project.Path;

        return
        [
            Profile(project, "dotnet build", "dotnet", ["build", solutionFile]),
            Profile(project, "dotnet test", "dotnet", ["test", solutionFile])
        ];
    }

    private static IReadOnlyList<LaunchProfile> BuildPythonProfiles(DiscoveredProject project) =>
    [
        Profile(project, "python main.py", "python", ["main.py"])
    ];

    private static IReadOnlyList<LaunchProfile> BuildNodeProfiles(DiscoveredProject project)
    {
        var packageJson = Path.Combine(project.Path, "package.json");
        var scripts = ReadPackageScripts(packageJson);
        if (scripts.Count == 0)
        {
            return [Profile(project, "npm start", "npm", ["start"])];
        }

        return scripts
            .Select(script => Profile(project, $"npm run {script}", "npm", ["run", script]))
            .ToList();
    }

    public static IReadOnlyList<string> ReadPackageScripts(string packageJsonPath)
    {
        if (!File.Exists(packageJsonPath))
        {
            return [];
        }

        try
        {
            using var stream = File.OpenRead(packageJsonPath);
            using var document = JsonDocument.Parse(stream);
            if (!document.RootElement.TryGetProperty("scripts", out var scripts) ||
                scripts.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            return scripts.EnumerateObject().Select(property => property.Name).ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static LaunchProfile Profile(
        DiscoveredProject project,
        string name,
        string command,
        IReadOnlyList<string> arguments) =>
        new()
        {
            Name = name,
            Command = command,
            Arguments = arguments,
            WorkingDirectory = project.Path
        };
}
