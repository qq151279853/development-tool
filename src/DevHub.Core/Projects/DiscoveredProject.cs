namespace DevHub.Core.Projects;

public sealed record DiscoveredProject
{
    public required string Path { get; init; }

    public required string Name { get; init; }

    public required ProjectKind Kind { get; init; }

    public string? MarkerFile { get; init; }

    public string? GitRoot { get; init; }

    public string? ParentPath { get; init; }

    public bool IsGitRepository => GitRoot is not null;
}
