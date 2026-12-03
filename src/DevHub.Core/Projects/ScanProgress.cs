namespace DevHub.Core.Projects;

public readonly record struct ScanProgress(int DirectoriesVisited, int ProjectsFound, string CurrentPath);
