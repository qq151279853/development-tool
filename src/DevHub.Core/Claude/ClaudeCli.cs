using DevHub.Core.Processes;

namespace DevHub.Core.Claude;

public enum ClaudeLaunchMode
{
    New = 0,
    Resume,
    Fork,
    ContinueLatest
}

public sealed record ClaudeLaunchOptions
{
    public string? Model { get; init; }

    public string? PermissionMode { get; init; }

    public string? Effort { get; init; }

    public string? Agent { get; init; }

    public IReadOnlyList<string> AdditionalDirectories { get; init; } = [];

    public IReadOnlyList<string> AllowedTools { get; init; } = [];

    public IReadOnlyList<string> DisallowedTools { get; init; } = [];

    public string? InitialPrompt { get; init; }
}

public sealed record ClaudeLaunchRequest
{
    public required string WorkingDirectory { get; init; }

    public ClaudeLaunchMode Mode { get; init; } = ClaudeLaunchMode.New;

    public string? SessionId { get; init; }

    public ClaudeLaunchOptions Options { get; init; } = new();
}

public sealed class ClaudeCli(ProcessRunner runner, string executable = "claude")
{
    public string Executable => executable;

    public async Task<string?> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var result = await runner.RunAsync(
            executable,
            ["--version"],
            timeout: TimeSpan.FromSeconds(20),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return result.Succeeded ? result.StandardOutput.Trim() : null;
    }

    public static IReadOnlyList<string> BuildInteractiveArguments(ClaudeLaunchRequest request)
    {
        var arguments = new List<string>();

        switch (request.Mode)
        {
            case ClaudeLaunchMode.Resume when !string.IsNullOrWhiteSpace(request.SessionId):
                arguments.Add("--resume");
                arguments.Add(request.SessionId);
                break;
            case ClaudeLaunchMode.Fork when !string.IsNullOrWhiteSpace(request.SessionId):
                arguments.Add("--resume");
                arguments.Add(request.SessionId);
                arguments.Add("--fork-session");
                break;
            case ClaudeLaunchMode.ContinueLatest:
                arguments.Add("--continue");
                break;
        }

        AppendCommonOptions(arguments, request.Options);

        if (!string.IsNullOrWhiteSpace(request.Options.InitialPrompt))
        {
            arguments.Add(request.Options.InitialPrompt);
        }

        return arguments;
    }

    public static IReadOnlyList<string> BuildHeadlessArguments(string prompt, ClaudeLaunchOptions options)
    {
        var arguments = new List<string>
        {
            "--print",
            "--output-format",
            "stream-json",
            "--verbose"
        };

        AppendCommonOptions(arguments, options);
        arguments.Add(prompt);
        return arguments;
    }

    private static void AppendCommonOptions(List<string> arguments, ClaudeLaunchOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            arguments.Add("--model");
            arguments.Add(options.Model);
        }

        if (!string.IsNullOrWhiteSpace(options.PermissionMode))
        {
            arguments.Add("--permission-mode");
            arguments.Add(options.PermissionMode);
        }

        if (!string.IsNullOrWhiteSpace(options.Effort))
        {
            arguments.Add("--effort");
            arguments.Add(options.Effort);
        }

        if (!string.IsNullOrWhiteSpace(options.Agent))
        {
            arguments.Add("--agent");
            arguments.Add(options.Agent);
        }

        foreach (var directory in options.AdditionalDirectories)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                continue;
            }

            arguments.Add("--add-dir");
            arguments.Add(directory);
        }

        if (options.AllowedTools.Count > 0)
        {
            arguments.Add("--allowed-tools");
            arguments.Add(string.Join(',', options.AllowedTools));
        }

        if (options.DisallowedTools.Count > 0)
        {
            arguments.Add("--disallowed-tools");
            arguments.Add(string.Join(',', options.DisallowedTools));
        }
    }
}
