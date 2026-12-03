using DevHub.Core.Processes;

namespace DevHub.Core.Tests;

public sealed class ShellCommandBuilderTests
{
    [Fact]
    public void EscapesSingleQuotesForPowerShell()
    {
        Assert.Equal("'it''s'", ShellCommandBuilder.QuotePowerShell("it's"));
    }

    [Fact]
    public void EscapesSingleQuotesForBash()
    {
        Assert.Equal("'it'\\''s'", ShellCommandBuilder.QuoteBash("it's"));
    }

    [Fact]
    public void PowerShellCommandSetsLocationThenInvokes()
    {
        var command = ShellCommandBuilder.BuildPowerShellCommand(
            "D:\\my repo", "claude", ["--resume", "abc"]);

        Assert.Equal("Set-Location -LiteralPath 'D:\\my repo'; & 'claude' '--resume' 'abc'", command);
    }

    [Fact]
    public void BashCommandChangesDirectoryThenInvokes()
    {
        var command = ShellCommandBuilder.BuildBashCommand("/d/repo", "claude", ["--continue"]);

        Assert.Equal("cd '/d/repo' && 'claude' '--continue'", command);
    }

    [Fact]
    public void PowerShellTerminalWithoutCommandOnlyChangesDirectory()
    {
        var terminal = new ExternalTool
        {
            Id = "pwsh",
            DisplayName = "PowerShell 7",
            Executable = "pwsh.exe",
            Kind = ExternalToolKind.Terminal,
            Shell = ShellFlavor.PowerShell,
            SupportsRunningCommand = true
        };

        var arguments = ShellCommandBuilder.BuildTerminalArguments(terminal, "D:\\repo");

        Assert.Equal(["-NoExit", "-Command", "Set-Location -LiteralPath 'D:\\repo'"], arguments);
    }

    [Fact]
    public void CmdTerminalOpensDirectory()
    {
        var terminal = new ExternalTool
        {
            Id = "cmd",
            DisplayName = "cmd",
            Executable = "cmd.exe",
            Kind = ExternalToolKind.Terminal,
            Shell = ShellFlavor.Cmd
        };

        Assert.Equal(["/k", "cd", "/d", "D:\\repo"],
            ShellCommandBuilder.BuildTerminalArguments(terminal, "D:\\repo"));
    }

    [Fact]
    public void WindowsTerminalPassesDirectoryAndNestedShell()
    {
        var terminal = new ExternalTool
        {
            Id = "wt",
            DisplayName = "Windows Terminal",
            Executable = "wt.exe",
            Kind = ExternalToolKind.Terminal,
            Shell = ShellFlavor.WindowsTerminal,
            SupportsRunningCommand = true
        };

        var arguments = ShellCommandBuilder.BuildTerminalArguments(terminal, "D:\\repo", "claude", ["--continue"]);

        Assert.Equal("-d", arguments[0]);
        Assert.Equal("D:\\repo", arguments[1]);
        Assert.Equal("-NoExit", arguments[^3]);
        Assert.Equal("-Command", arguments[^2]);
        Assert.Contains("& 'claude' '--continue'", arguments[^1], StringComparison.Ordinal);
    }
}
