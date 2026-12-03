using DevHub.Core.Claude;

namespace DevHub.Core.Tests;

public sealed class ClaudeCliTests
{
    [Fact]
    public void BuildsResumeArguments()
    {
        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = "D:\\repo",
            Mode = ClaudeLaunchMode.Resume,
            SessionId = "abc-123"
        });

        Assert.Equal(["--resume", "abc-123"], arguments);
    }

    [Fact]
    public void BuildsForkArguments()
    {
        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = "D:\\repo",
            Mode = ClaudeLaunchMode.Fork,
            SessionId = "abc-123"
        });

        Assert.Equal(["--resume", "abc-123", "--fork-session"], arguments);
    }

    [Fact]
    public void BuildsContinueArguments()
    {
        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = "D:\\repo",
            Mode = ClaudeLaunchMode.ContinueLatest
        });

        Assert.Equal(["--continue"], arguments);
    }

    [Fact]
    public void OmitsResumeWhenSessionIdMissing()
    {
        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = "D:\\repo",
            Mode = ClaudeLaunchMode.Resume
        });

        Assert.Empty(arguments);
    }

    [Fact]
    public void BuildsNewSessionArgumentsWithOptions()
    {
        var arguments = ClaudeCli.BuildInteractiveArguments(new ClaudeLaunchRequest
        {
            WorkingDirectory = "D:\\repo",
            Options = new ClaudeLaunchOptions
            {
                Model = "claude-opus-5",
                PermissionMode = "plan",
                Effort = "high",
                AdditionalDirectories = ["D:\\shared", "  "],
                InitialPrompt = "开始开发"
            }
        });

        Assert.Equal(
        [
            "--model", "claude-opus-5",
            "--permission-mode", "plan",
            "--effort", "high",
            "--add-dir", "D:\\shared",
            "开始开发"
        ], arguments);
    }

    [Fact]
    public void BuildsHeadlessArgumentsWithToolAllowList()
    {
        var arguments = ClaudeCli.BuildHeadlessArguments("总结这个仓库", new ClaudeLaunchOptions
        {
            AllowedTools = ["Read", "Grep"],
            DisallowedTools = ["Bash"]
        });

        Assert.Equal(
        [
            "--print", "--output-format", "stream-json", "--verbose",
            "--allowed-tools", "Read,Grep",
            "--disallowed-tools", "Bash",
            "总结这个仓库"
        ], arguments);
    }

    [Fact]
    public void EncodesProjectPathLikeClaudeCode()
    {
        Assert.Equal("D--Private-AV", ClaudePaths.EncodeProjectPath("D:\\Private\\AV"));
        Assert.Equal("D--Private-TV-repos", ClaudePaths.EncodeProjectPath("D:\\Private\\TV\\repos\\"));
    }

    [Fact]
    public void ComparesPathsCaseInsensitivelyAcrossSeparators()
    {
        Assert.True(ClaudePaths.PathsEqual("d:/Work/One", "D:\\Work\\One\\"));
        Assert.False(ClaudePaths.PathsEqual("D:\\Work\\One", "D:\\Work\\Two"));
        Assert.False(ClaudePaths.PathsEqual(null, "D:\\Work\\One"));
    }
}
