using DevHub.Core.Git;

namespace DevHub.Core.Projects;

public sealed class WorkspaceScanner
{
    private const int ProgressInterval = 128;

    public Task<IReadOnlyList<DiscoveredProject>> ScanAsync(
        IEnumerable<string> rootPaths,
        ScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var roots = rootPaths.ToList();
        return Task.Run<IReadOnlyList<DiscoveredProject>>(() =>
        {
            var results = new List<DiscoveredProject>();
            var visited = 0;
            foreach (var root in roots)
            {
                ScanRoot(root, options ?? ScanOptions.Default, results, progress, ref visited, cancellationToken);
            }

            return results;
        }, cancellationToken);
    }

    public IReadOnlyList<DiscoveredProject> Scan(
        string rootPath,
        ScanOptions? options = null,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<DiscoveredProject>();
        var visited = 0;
        ScanRoot(rootPath, options ?? ScanOptions.Default, results, progress, ref visited, cancellationToken);
        return results;
    }

    private static void ScanRoot(
        string rootPath,
        ScanOptions options,
        List<DiscoveredProject> results,
        IProgress<ScanProgress>? progress,
        ref int visited,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootPath))
        {
            return;
        }

        var normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        var inheritedGitRoot = GitRootLocator.Find(normalizedRoot);
        var pending = new Stack<PendingDirectory>();
        pending.Push(new PendingDirectory(normalizedRoot, 0, null, inheritedGitRoot));

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = pending.Pop();

            FileSystemInfo[] entries;
            try
            {
                entries = new DirectoryInfo(current.Path).GetFileSystemInfos();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or IOException)
            {
                continue;
            }

            visited++;
            if (visited % ProgressInterval == 0)
            {
                progress?.Report(new ScanProgress(visited, results.Count, current.Path));
            }

            var fileNames = new List<string>();
            var childDirectories = new List<DirectoryInfo>();
            var hasGitEntry = false;

            foreach (var entry in entries)
            {
                if (entry is DirectoryInfo directory)
                {
                    if (string.Equals(directory.Name, ".git", StringComparison.OrdinalIgnoreCase))
                    {
                        hasGitEntry = true;
                        continue;
                    }

                    childDirectories.Add(directory);
                }
                else
                {
                    if (string.Equals(entry.Name, ".git", StringComparison.OrdinalIgnoreCase))
                    {
                        hasGitEntry = true;
                        continue;
                    }

                    fileNames.Add(entry.Name);
                }
            }

            var gitRoot = hasGitEntry ? current.Path : current.GitRoot;
            var marker = ProjectDetector.Detect(fileNames, hasGitEntry);

            if (marker is { } found)
            {
                results.Add(new DiscoveredProject
                {
                    Path = current.Path,
                    Name = Path.GetFileName(current.Path) is { Length: > 0 } name
                        ? name
                        : current.Path,
                    Kind = found.Kind,
                    MarkerFile = found.MarkerFile,
                    GitRoot = gitRoot,
                    ParentPath = current.ContainerAncestor
                });

                progress?.Report(new ScanProgress(visited, results.Count, current.Path));

                if (found.Kind != ProjectKind.DotnetSolution && found.Kind != ProjectKind.GitRepository)
                {
                    continue;
                }
            }

            if (current.Depth >= options.MaxDepth)
            {
                continue;
            }

            var containerAncestor = marker?.Kind is ProjectKind.DotnetSolution or ProjectKind.GitRepository
                ? current.Path
                : current.ContainerAncestor;

            foreach (var child in childDirectories)
            {
                if (options.ExcludedDirectoryNames.Contains(child.Name))
                {
                    continue;
                }

                if (options.SkipHiddenDirectories && child.Name.StartsWith('.'))
                {
                    continue;
                }

                if (!options.FollowReparsePoints && child.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                pending.Push(new PendingDirectory(child.FullName, current.Depth + 1, containerAncestor, gitRoot));
            }
        }

        progress?.Report(new ScanProgress(visited, results.Count, normalizedRoot));
    }

    private readonly record struct PendingDirectory(string Path, int Depth, string? ContainerAncestor, string? GitRoot);
}
