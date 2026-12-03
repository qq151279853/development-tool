using DevHub.Core.Processes;

namespace DevHub.Core.Git;

public enum GitOutcome
{
    Succeeded = 0,
    Conflict,
    AuthenticationRequired,
    WorkingTreeDirty,
    Failed,
    GitUnavailable
}

public sealed record GitOperationResult
{
    public required GitOutcome Outcome { get; init; }

    public required string Message { get; init; }

    public IReadOnlyList<string> ConflictedFiles { get; init; } = [];

    public ProcessExecutionRecord? Execution { get; init; }

    public bool Succeeded => Outcome == GitOutcome.Succeeded;

    public static GitOperationResult FromExecution(ProcessExecutionRecord execution)
    {
        if (execution.Succeeded)
        {
            var successText = execution.StandardOutput.Trim();
            return new GitOperationResult
            {
                Outcome = GitOutcome.Succeeded,
                Message = successText.Length > 0 ? successText : "完成。",
                Execution = execution
            };
        }

        var combined = execution.StandardError + "\n" + execution.StandardOutput;
        var outcome = Classify(combined, execution.TimedOut);
        var message = execution.StandardError.Trim();
        if (message.Length == 0)
        {
            message = execution.StandardOutput.Trim();
        }

        if (message.Length == 0)
        {
            message = execution.TimedOut ? "命令超时。" : $"命令失败，退出码 {execution.ExitCode}。";
        }

        return new GitOperationResult
        {
            Outcome = outcome,
            Message = message,
            ConflictedFiles = outcome == GitOutcome.Conflict ? ExtractConflicts(combined) : [],
            Execution = execution
        };
    }

    private static GitOutcome Classify(string output, bool timedOut)
    {
        if (timedOut)
        {
            return GitOutcome.Failed;
        }

        if (Contains(output, "CONFLICT") ||
            Contains(output, "Automatic merge failed") ||
            Contains(output, "fix conflicts and then commit"))
        {
            return GitOutcome.Conflict;
        }

        if (Contains(output, "could not read Username") ||
            Contains(output, "terminal prompts disabled") ||
            Contains(output, "Authentication failed") ||
            Contains(output, "Permission denied (publickey)") ||
            Contains(output, "could not read Password"))
        {
            return GitOutcome.AuthenticationRequired;
        }

        if (Contains(output, "would be overwritten by") ||
            Contains(output, "Please commit your changes or stash them") ||
            Contains(output, "You have unstaged changes") ||
            Contains(output, "cannot pull with rebase"))
        {
            return GitOutcome.WorkingTreeDirty;
        }

        return GitOutcome.Failed;
    }

    private static bool Contains(string haystack, string needle) =>
        haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> ExtractConflicts(string output)
    {
        var files = new List<string>();
        foreach (var rawLine in output.Split('\n'))
        {
            var line = rawLine.Trim();
            const string marker = "Merge conflict in ";
            var index = line.IndexOf(marker, StringComparison.Ordinal);
            if (index >= 0)
            {
                var file = line[(index + marker.Length)..].Trim();
                if (file.Length > 0 && !files.Contains(file))
                {
                    files.Add(file);
                }
            }
        }

        return files;
    }
}
