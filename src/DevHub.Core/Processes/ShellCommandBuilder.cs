namespace DevHub.Core.Processes;

public static class ShellCommandBuilder
{
    public static string QuotePowerShell(string value) => $"'{value.Replace("'", "''")}'";

    public static string QuoteBash(string value) => $"'{value.Replace("'", "'\\''")}'";

    public static string BuildPowerShellCommand(
        string workingDirectory,
        string executable,
        IReadOnlyList<string> arguments)
    {
        var parts = new List<string>(arguments.Count + 1) { QuotePowerShell(executable) };
        parts.AddRange(arguments.Select(QuotePowerShell));
        return $"Set-Location -LiteralPath {QuotePowerShell(workingDirectory)}; & {string.Join(' ', parts)}";
    }

    public static string BuildBashCommand(
        string workingDirectory,
        string executable,
        IReadOnlyList<string> arguments)
    {
        var parts = new List<string>(arguments.Count + 1) { QuoteBash(executable) };
        parts.AddRange(arguments.Select(QuoteBash));
        return $"cd {QuoteBash(workingDirectory)} && {string.Join(' ', parts)}";
    }

    public static IReadOnlyList<string> BuildTerminalArguments(
        ExternalTool terminal,
        string workingDirectory,
        string? executable = null,
        IReadOnlyList<string>? arguments = null)
    {
        var hasCommand = !string.IsNullOrWhiteSpace(executable);
        var commandArguments = arguments ?? [];

        switch (terminal.Shell)
        {
            case ShellFlavor.PowerShell:
                return hasCommand
                    ?
                    [
                        "-NoExit", "-Command",
                        BuildPowerShellCommand(workingDirectory, executable!, commandArguments)
                    ]
                    : ["-NoExit", "-Command", $"Set-Location -LiteralPath {QuotePowerShell(workingDirectory)}"];

            case ShellFlavor.Bash:
                return hasCommand
                    ? ["-i", "-c", BuildBashCommand(workingDirectory, executable!, commandArguments) + "; exec bash -i"]
                    : ["-i", "-c", $"cd {QuoteBash(workingDirectory)} && exec bash -i"];

            case ShellFlavor.Cmd:
                return ["/k", "cd", "/d", workingDirectory];

            case ShellFlavor.WindowsTerminal:
            {
                var result = new List<string> { "-d", workingDirectory };
                if (!hasCommand)
                {
                    return result;
                }

                var shell = ExecutableLocator.FirstExisting(
                                ExecutableLocator.Expand("%ProgramFiles%", "PowerShell", "7", "pwsh.exe"))
                            ?? ExecutableLocator.Expand("%SystemRoot%", "System32", "WindowsPowerShell", "v1.0",
                                "powershell.exe");

                result.Add(shell);
                result.Add("-NoExit");
                result.Add("-Command");
                result.Add(BuildPowerShellCommand(workingDirectory, executable!, commandArguments));
                return result;
            }

            default:
                return [];
        }
    }
}
