using System.Diagnostics;

namespace DevHub.Core.Processes;

public sealed record LaunchOutcome(bool Success, string Message)
{
    public static LaunchOutcome Ok(string message) => new(true, message);

    public static LaunchOutcome Error(string message) => new(false, message);
}

public static class ExternalToolLauncher
{
    public static LaunchOutcome OpenInEditor(ExternalTool editor, string targetPath)
    {
        if (!Directory.Exists(targetPath) && !File.Exists(targetPath))
        {
            return LaunchOutcome.Error($"路径不存在：{targetPath}");
        }

        var arguments = new List<string>(editor.OpenDirectoryArguments) { targetPath };
        return Start(editor.Executable, arguments, Path.GetDirectoryName(targetPath));
    }

    public static LaunchOutcome OpenInTerminal(ExternalTool terminal, string workingDirectory)
    {
        if (!Directory.Exists(workingDirectory))
        {
            return LaunchOutcome.Error($"目录不存在：{workingDirectory}");
        }

        var arguments = ShellCommandBuilder.BuildTerminalArguments(terminal, workingDirectory);
        return Start(terminal.Executable, arguments, workingDirectory);
    }

    public static LaunchOutcome RunInTerminal(
        ExternalTool terminal,
        string workingDirectory,
        string executable,
        IReadOnlyList<string> arguments)
    {
        if (!Directory.Exists(workingDirectory))
        {
            return LaunchOutcome.Error($"目录不存在：{workingDirectory}");
        }

        if (!terminal.SupportsRunningCommand)
        {
            return LaunchOutcome.Error($"{terminal.DisplayName} 不支持直接运行命令。");
        }

        var terminalArguments = ShellCommandBuilder.BuildTerminalArguments(
            terminal, workingDirectory, executable, arguments);
        return Start(terminal.Executable, terminalArguments, workingDirectory);
    }

    public static LaunchOutcome RevealInFileManager(string path)
    {
        if (Directory.Exists(path))
        {
            return Start("explorer.exe", [path], null);
        }

        if (File.Exists(path))
        {
            return Start("explorer.exe", ["/select,", path], null);
        }

        return LaunchOutcome.Error($"路径不存在：{path}");
    }

    private static LaunchOutcome Start(string fileName, IReadOnlyList<string> arguments, string? workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = true,
            WorkingDirectory = workingDirectory ?? string.Empty
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(startInfo);
            return LaunchOutcome.Ok($"已启动 {Path.GetFileName(fileName)}");
        }
        catch (Exception ex) when (ex is SystemException or IOException)
        {
            return LaunchOutcome.Error($"启动失败：{ex.Message}");
        }
    }
}
