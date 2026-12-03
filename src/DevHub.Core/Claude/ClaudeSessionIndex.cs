using System.Collections.Concurrent;

namespace DevHub.Core.Claude;

public sealed class ClaudeSessionIndex
{
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _projectsDirectory;

    public ClaudeSessionIndex(string? projectsDirectory = null) =>
        _projectsDirectory = projectsDirectory ?? ClaudePaths.ProjectsDirectory;

    public bool IsAvailable => Directory.Exists(_projectsDirectory);

    public Task<IReadOnlyList<ClaudeSessionInfo>> DiscoverAsync(
        IProgress<int>? progress = null,
        CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<ClaudeSessionInfo>>(() =>
        {
            if (!Directory.Exists(_projectsDirectory))
            {
                return [];
            }

            var sessions = new List<ClaudeSessionInfo>();
            foreach (var file in Directory.EnumerateFiles(_projectsDirectory, "*.jsonl", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var info = GetOrParse(file, cancellationToken);
                if (info is not null)
                {
                    sessions.Add(info);
                    progress?.Report(sessions.Count);
                }
            }

            sessions.Sort(static (left, right) =>
                Nullable.Compare(right.LastActivityAt, left.LastActivityAt));
            return sessions;
        }, cancellationToken);

    public ClaudeSessionInfo? GetOrParse(string filePath, CancellationToken cancellationToken = default)
    {
        FileInfo fileInfo;
        try
        {
            fileInfo = new FileInfo(filePath);
            if (!fileInfo.Exists || fileInfo.Length == 0)
            {
                return null;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (_cache.TryGetValue(filePath, out var cached) &&
            cached.Length == fileInfo.Length &&
            cached.WriteTimeUtc == fileInfo.LastWriteTimeUtc)
        {
            return cached.Info;
        }

        var parsed = ClaudeSessionParser.Parse(filePath, cancellationToken);
        _cache[filePath] = new CacheEntry(fileInfo.Length, fileInfo.LastWriteTimeUtc, parsed);
        return parsed;
    }

    public void Invalidate(string filePath) => _cache.TryRemove(filePath, out _);

    public void Clear() => _cache.Clear();

    public static IReadOnlyList<ClaudeSessionInfo> FilterForProject(
        IEnumerable<ClaudeSessionInfo> sessions,
        string projectPath) =>
        sessions.Where(session => ClaudePaths.PathsEqual(session.WorkingDirectory, projectPath)).ToList();

    public static IReadOnlyList<ClaudeSessionInfo> Search(
        IEnumerable<ClaudeSessionInfo> sessions,
        string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return sessions.ToList();
        }

        return sessions
            .Where(session =>
                session.SearchText.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                session.SessionId.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (session.WorkingDirectory?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .ToList();
    }

    private readonly record struct CacheEntry(long Length, DateTime WriteTimeUtc, ClaudeSessionInfo Info);
}
