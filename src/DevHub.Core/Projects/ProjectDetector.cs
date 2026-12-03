namespace DevHub.Core.Projects;

public static class ProjectDetector
{
    private static readonly string[] SolutionExtensions = [".sln", ".slnx"];
    private static readonly string[] DotnetProjectExtensions = [".csproj", ".fsproj", ".vbproj"];

    private static readonly (string FileName, ProjectKind Kind)[] NamedMarkers =
    [
        ("package.json", ProjectKind.Node),
        ("pyproject.toml", ProjectKind.Python),
        ("requirements.txt", ProjectKind.Python),
        ("setup.py", ProjectKind.Python),
        ("go.mod", ProjectKind.Go),
        ("Cargo.toml", ProjectKind.Rust),
        ("pom.xml", ProjectKind.Java),
        ("build.gradle", ProjectKind.Java),
        ("build.gradle.kts", ProjectKind.Java)
    ];

    public static ProjectMarker? Detect(IReadOnlyList<string> fileNames, bool hasGitDirectory)
    {
        foreach (var fileName in fileNames)
        {
            var extension = Path.GetExtension(fileName);
            if (SolutionExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                return new ProjectMarker(ProjectKind.DotnetSolution, fileName);
            }
        }

        foreach (var fileName in fileNames)
        {
            var extension = Path.GetExtension(fileName);
            if (DotnetProjectExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                return new ProjectMarker(ProjectKind.DotnetProject, fileName);
            }
        }

        foreach (var (markerName, kind) in NamedMarkers)
        {
            foreach (var fileName in fileNames)
            {
                if (string.Equals(fileName, markerName, StringComparison.OrdinalIgnoreCase))
                {
                    return new ProjectMarker(kind, fileName);
                }
            }
        }

        return hasGitDirectory ? new ProjectMarker(ProjectKind.GitRepository, ".git") : null;
    }
}

public readonly record struct ProjectMarker(ProjectKind Kind, string MarkerFile);
