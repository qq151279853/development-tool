namespace DevHub.Core.Projects;

public enum ProjectKind
{
    Unknown = 0,
    DotnetSolution,
    DotnetProject,
    Node,
    Python,
    Go,
    Rust,
    Java,
    GitRepository
}
