using System.Collections.Concurrent;
using DevHub.Core.Processes;

namespace DevHub.Core.Git;

public enum PullStrategy
{
    Default = 0,
    Merge,
    Rebase,
    FastForwardOnly
}

public sealed class GitService(ProcessRunner runner, string gitExecutable = "git")
{
    private const char UnitSeparator = '';

    private static readonly TimeSpan LocalTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan NetworkTimeout = TimeSpan.FromMinutes(5);

    private static readonly IReadOnlyDictionary<string, string?> GitEnvironment = new Dictionary<string, string?>
    {
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GIT_PAGER"] = "cat",
        ["GCM_INTERACTIVE"] = "never",
        ["LC_ALL"] = "C"
    };

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _writeLocks = new(StringComparer.OrdinalIgnoreCase);

    public async Task<string?> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(gitExecutable, ["--version"], timeout: LocalTimeout,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return result.Succeeded ? result.StandardOutput.Trim() : null;
    }

    public async Task<GitStatus> GetStatusAsync(string repositoryRoot, CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(
            gitExecutable,
            ["--no-optional-locks", "status", "--porcelain=v2", "--branch", "--untracked-files=normal"],
            repositoryRoot,
            GitEnvironment,
            LocalTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return GitStatus.Unavailable;
        }

        return GitStatusParser.Parse(result.StandardOutput) with
        {
            InProgress = DetectOperation(repositoryRoot)
        };
    }

    public async Task<IReadOnlyList<GitBranch>> GetBranchesAsync(
        string repositoryRoot,
        CancellationToken cancellationToken = default)
    {
        const string format =
            "%(refname)%1f%(refname:short)%1f%(objectname:short)%1f%(committerdate:iso-strict)%1f" +
            "%(authorname)%1f%(upstream:short)%1f%(HEAD)%1f%(contents:subject)";

        var result = await runner.RunAsync(
            gitExecutable,
            ["--no-optional-locks", "for-each-ref", "--format", format, "refs/heads", "refs/remotes"],
            repositoryRoot,
            GitEnvironment,
            LocalTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!result.Succeeded)
        {
            return [];
        }

        var branches = new List<GitBranch>();
        foreach (var rawLine in result.StandardOutput.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            var fields = line.Split(UnitSeparator);
            if (fields.Length < 7)
            {
                continue;
            }

            var fullRef = fields[0];
            var shortName = fields[1];
            if (shortName.EndsWith("/HEAD", StringComparison.Ordinal))
            {
                continue;
            }

            branches.Add(new GitBranch
            {
                FullRef = fullRef,
                ShortName = shortName,
                IsRemote = fullRef.StartsWith("refs/remotes/", StringComparison.Ordinal),
                Commit = fields[2].Length > 0 ? fields[2] : null,
                LastCommitDate = DateTimeOffset.TryParse(fields[3], out var date) ? date : null,
                LastCommitAuthor = fields[4].Length > 0 ? fields[4] : null,
                Upstream = fields[5].Length > 0 ? fields[5] : null,
                IsCurrent = fields[6] == "*",
                LastCommitSubject = fields.Length > 7 && fields[7].Length > 0 ? fields[7] : null
            });
        }

        return branches;
    }

    public Task<GitOperationResult> FetchAsync(string repositoryRoot, CancellationToken cancellationToken = default) =>
        RunWriteAsync(repositoryRoot, ["fetch", "--all", "--prune"], NetworkTimeout, cancellationToken);

    public Task<GitOperationResult> PullAsync(
        string repositoryRoot,
        PullStrategy strategy = PullStrategy.Default,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string> { "pull" };
        switch (strategy)
        {
            case PullStrategy.Merge:
                arguments.Add("--no-rebase");
                break;
            case PullStrategy.Rebase:
                arguments.Add("--rebase");
                break;
            case PullStrategy.FastForwardOnly:
                arguments.Add("--ff-only");
                break;
        }

        return RunWriteAsync(repositoryRoot, arguments, NetworkTimeout, cancellationToken);
    }

    public Task<GitOperationResult> SwitchBranchAsync(
        string repositoryRoot,
        GitBranch branch,
        CancellationToken cancellationToken = default)
    {
        var arguments = branch.IsRemote
            ? new List<string> { "switch", "--track", branch.ShortName }
            : ["switch", branch.ShortName];

        return RunWriteAsync(repositoryRoot, arguments, LocalTimeout, cancellationToken);
    }

    public async Task<GitOperationResult> CreateBranchAsync(
        string repositoryRoot,
        string branchName,
        string? startPoint = null,
        bool checkout = true,
        bool pushUpstream = false,
        CancellationToken cancellationToken = default)
    {
        if (GitRefNameValidator.Validate(branchName) is { } validationError)
        {
            return new GitOperationResult { Outcome = GitOutcome.Failed, Message = validationError };
        }

        var arguments = checkout
            ? new List<string> { "switch", "--create", branchName }
            : ["branch", branchName];

        if (!string.IsNullOrWhiteSpace(startPoint))
        {
            arguments.Add(startPoint);
        }

        var created = await RunWriteAsync(repositoryRoot, arguments, LocalTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!created.Succeeded || !pushUpstream)
        {
            return created;
        }

        return await RunWriteAsync(
            repositoryRoot,
            ["push", "--set-upstream", "origin", branchName],
            NetworkTimeout,
            cancellationToken).ConfigureAwait(false);
    }

    public Task<GitOperationResult> MergeAsync(
        string repositoryRoot,
        string sourceBranch,
        bool noFastForward = false,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string> { "merge" };
        if (noFastForward)
        {
            arguments.Add("--no-ff");
        }

        arguments.Add(sourceBranch);
        return RunWriteAsync(repositoryRoot, arguments, NetworkTimeout, cancellationToken);
    }

    public Task<GitOperationResult> AbortMergeAsync(
        string repositoryRoot,
        CancellationToken cancellationToken = default) =>
        RunWriteAsync(repositoryRoot, ["merge", "--abort"], LocalTimeout, cancellationToken);

    public Task<GitOperationResult> DeleteBranchAsync(
        string repositoryRoot,
        string branchName,
        bool force = false,
        CancellationToken cancellationToken = default) =>
        RunWriteAsync(repositoryRoot, ["branch", force ? "-D" : "-d", branchName], LocalTimeout, cancellationToken);

    public Task<GitOperationResult> StashAsync(
        string repositoryRoot,
        string message,
        bool includeUntracked = true,
        CancellationToken cancellationToken = default)
    {
        var arguments = new List<string> { "stash", "push" };
        if (includeUntracked)
        {
            arguments.Add("--include-untracked");
        }

        arguments.Add("--message");
        arguments.Add(message);
        return RunWriteAsync(repositoryRoot, arguments, LocalTimeout, cancellationToken);
    }

    public async Task<GitOperationResult> PullManyAsync(
        IReadOnlyList<string> repositoryRoots,
        PullStrategy strategy,
        int maxConcurrency,
        IProgress<(string Repository, GitOperationResult Result)>? progress,
        CancellationToken cancellationToken = default)
    {
        using var throttle = new SemaphoreSlim(Math.Max(1, maxConcurrency));
        var failures = 0;

        var tasks = repositoryRoots.Select(async repository =>
        {
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await PullAsync(repository, strategy, cancellationToken).ConfigureAwait(false);
                if (!result.Succeeded)
                {
                    Interlocked.Increment(ref failures);
                }

                progress?.Report((repository, result));
            }
            finally
            {
                throttle.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);

        return new GitOperationResult
        {
            Outcome = failures == 0 ? GitOutcome.Succeeded : GitOutcome.Failed,
            Message = failures == 0
                ? $"{repositoryRoots.Count} 个仓库全部拉取成功。"
                : $"{repositoryRoots.Count} 个仓库中有 {failures} 个失败。"
        };
    }

    private async Task<GitOperationResult> RunWriteAsync(
        string repositoryRoot,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var gate = _writeLocks.GetOrAdd(repositoryRoot, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var execution = await runner.RunAsync(
                gitExecutable,
                arguments,
                repositoryRoot,
                GitEnvironment,
                timeout,
                cancellationToken).ConfigureAwait(false);

            var result = GitOperationResult.FromExecution(execution);
            if (result.Outcome != GitOutcome.Conflict || result.ConflictedFiles.Count > 0)
            {
                return result;
            }

            var status = await GetStatusAsync(repositoryRoot, cancellationToken).ConfigureAwait(false);
            return result with { ConflictedFiles = status.ConflictedFiles };
        }
        finally
        {
            gate.Release();
        }
    }

    public static string? ResolveGitDirectory(string repositoryRoot)
    {
        var candidate = Path.Combine(repositoryRoot, ".git");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        if (!File.Exists(candidate))
        {
            return null;
        }

        try
        {
            foreach (var line in File.ReadLines(candidate))
            {
                const string prefix = "gitdir:";
                if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var target = line[prefix.Length..].Trim();
                return Path.IsPathRooted(target) ? target : Path.GetFullPath(Path.Combine(repositoryRoot, target));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    public static RepositoryOperation DetectOperation(string repositoryRoot)
    {
        var gitDirectory = ResolveGitDirectory(repositoryRoot);
        if (gitDirectory is null)
        {
            return RepositoryOperation.None;
        }

        if (File.Exists(Path.Combine(gitDirectory, "MERGE_HEAD")))
        {
            return RepositoryOperation.Merge;
        }

        if (Directory.Exists(Path.Combine(gitDirectory, "rebase-merge")) ||
            Directory.Exists(Path.Combine(gitDirectory, "rebase-apply")))
        {
            return RepositoryOperation.Rebase;
        }

        if (File.Exists(Path.Combine(gitDirectory, "CHERRY_PICK_HEAD")))
        {
            return RepositoryOperation.CherryPick;
        }

        if (File.Exists(Path.Combine(gitDirectory, "REVERT_HEAD")))
        {
            return RepositoryOperation.Revert;
        }

        return File.Exists(Path.Combine(gitDirectory, "BISECT_LOG"))
            ? RepositoryOperation.Bisect
            : RepositoryOperation.None;
    }
}
