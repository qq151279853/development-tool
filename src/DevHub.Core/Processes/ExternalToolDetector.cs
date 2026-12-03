using System.Diagnostics;

namespace DevHub.Core.Processes;

public static class ExternalToolDetector
{
    public static IReadOnlyList<ExternalTool> DetectAll()
    {
        var tools = new List<ExternalTool>();
        tools.AddRange(DetectEditors());
        tools.AddRange(DetectTerminals());
        return tools;
    }

    public static IReadOnlyList<ExternalTool> DetectEditors()
    {
        var tools = new List<ExternalTool>();

        var vsCode = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%LOCALAPPDATA%", "Programs", "Microsoft VS Code", "Code.exe"),
            ExecutableLocator.Expand("%ProgramFiles%", "Microsoft VS Code", "Code.exe"),
            ExecutableLocator.Expand("%ProgramFiles(x86)%", "Microsoft VS Code", "Code.exe"));
        if (vsCode is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "vscode",
                DisplayName = "Visual Studio Code",
                Executable = vsCode,
                Kind = ExternalToolKind.Editor,
                IsAutoDetected = true
            });
        }

        var cursor = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%LOCALAPPDATA%", "Programs", "cursor", "Cursor.exe"),
            ExecutableLocator.Expand("%ProgramFiles%", "cursor", "Cursor.exe"));
        if (cursor is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "cursor",
                DisplayName = "Cursor",
                Executable = cursor,
                Kind = ExternalToolKind.Editor,
                IsAutoDetected = true
            });
        }

        var rider = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%LOCALAPPDATA%", "Programs", "Rider", "bin", "rider64.exe"),
            ExecutableLocator.Expand("%LOCALAPPDATA%", "JetBrains", "Toolbox", "scripts", "rider.cmd"))
            ?? ExecutableLocator.FindOnPath("rider64.exe");
        if (rider is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "rider",
                DisplayName = "JetBrains Rider",
                Executable = rider,
                Kind = ExternalToolKind.Editor,
                IsAutoDetected = true
            });
        }

        if (FindVisualStudio() is { } visualStudio)
        {
            tools.Add(new ExternalTool
            {
                Id = "visualstudio",
                DisplayName = "Visual Studio",
                Executable = visualStudio,
                Kind = ExternalToolKind.Editor,
                IsAutoDetected = true
            });
        }

        return tools;
    }

    public static IReadOnlyList<ExternalTool> DetectTerminals()
    {
        var tools = new List<ExternalTool>();

        var windowsTerminal = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%LOCALAPPDATA%", "Microsoft", "WindowsApps", "wt.exe"))
            ?? ExecutableLocator.FindOnPath("wt.exe");
        if (windowsTerminal is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "windowsterminal",
                DisplayName = "Windows Terminal",
                Executable = windowsTerminal,
                Kind = ExternalToolKind.Terminal,
                SupportsRunningCommand = true,
                Shell = ShellFlavor.WindowsTerminal,
                IsAutoDetected = true
            });
        }

        var pwsh = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%ProgramFiles%", "PowerShell", "7", "pwsh.exe"))
            ?? ExecutableLocator.FindOnPath("pwsh.exe");
        if (pwsh is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "pwsh",
                DisplayName = "PowerShell 7",
                Executable = pwsh,
                Kind = ExternalToolKind.Terminal,
                SupportsRunningCommand = true,
                Shell = ShellFlavor.PowerShell,
                IsAutoDetected = true
            });
        }

        var windowsPowerShell = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%SystemRoot%", "System32", "WindowsPowerShell", "v1.0", "powershell.exe"));
        if (windowsPowerShell is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "powershell",
                DisplayName = "Windows PowerShell",
                Executable = windowsPowerShell,
                Kind = ExternalToolKind.Terminal,
                SupportsRunningCommand = true,
                Shell = ShellFlavor.PowerShell,
                IsAutoDetected = true
            });
        }

        var gitBash = FindGitBash();
        if (gitBash is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "gitbash",
                DisplayName = "Git Bash",
                Executable = gitBash,
                Kind = ExternalToolKind.Terminal,
                SupportsRunningCommand = true,
                Shell = ShellFlavor.Bash,
                IsAutoDetected = true
            });
        }

        var cmd = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%SystemRoot%", "System32", "cmd.exe"));
        if (cmd is not null)
        {
            tools.Add(new ExternalTool
            {
                Id = "cmd",
                DisplayName = "命令提示符",
                Executable = cmd,
                Kind = ExternalToolKind.Terminal,
                Shell = ShellFlavor.Cmd,
                IsAutoDetected = true
            });
        }

        return tools;
    }

    private static string? FindVisualStudio()
    {
        var vswhere = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%ProgramFiles(x86)%", "Microsoft Visual Studio", "Installer", "vswhere.exe"),
            ExecutableLocator.Expand("%ProgramFiles%", "Microsoft Visual Studio", "Installer", "vswhere.exe"));
        if (vswhere is null)
        {
            return null;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = vswhere,
                ArgumentList =
                {
                    "-prerelease", "-sort", "-nologo",
                    "-products",
                    "Microsoft.VisualStudio.Product.Enterprise",
                    "Microsoft.VisualStudio.Product.Professional",
                    "Microsoft.VisualStudio.Product.Community",
                    "-property", "productPath"
                },
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            var devenv = SelectDevenv(output);
            return devenv is not null && File.Exists(devenv) ? devenv : null;
        }
        catch (Exception ex) when (ex is IOException or SystemException)
        {
            return null;
        }
    }

    internal static string? SelectDevenv(string vswhereOutput)
    {
        foreach (var rawLine in vswhereOutput.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (string.Equals(Path.GetFileName(line), "devenv.exe", StringComparison.OrdinalIgnoreCase))
            {
                return line;
            }
        }

        return null;
    }

    private static string? FindGitBash()
    {
        var direct = ExecutableLocator.FirstExisting(
            ExecutableLocator.Expand("%ProgramFiles%", "Git", "bin", "bash.exe"),
            ExecutableLocator.Expand("%ProgramFiles(x86)%", "Git", "bin", "bash.exe"),
            ExecutableLocator.Expand("%LOCALAPPDATA%", "Programs", "Git", "bin", "bash.exe"));
        if (direct is not null)
        {
            return direct;
        }

        var git = ExecutableLocator.FindOnPath("git.exe");
        if (git is null)
        {
            return null;
        }

        var gitRoot = Path.GetDirectoryName(Path.GetDirectoryName(git));
        return gitRoot is null ? null : ExecutableLocator.FirstExisting(Path.Combine(gitRoot, "bin", "bash.exe"));
    }
}
