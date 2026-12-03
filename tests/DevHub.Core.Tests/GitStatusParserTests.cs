using DevHub.Core.Git;

namespace DevHub.Core.Tests;

public sealed class GitStatusParserTests
{
    [Fact]
    public void ParsesBranchHeaderAndCounts()
    {
        const string output = """
            # branch.oid 1a2b3c4d5e
            # branch.head Development
            # branch.upstream origin/Development
            # branch.ab +3 -2
            1 M. N... 100644 100644 100644 aaa bbb staged.cs
            1 .M N... 100644 100644 100644 aaa bbb unstaged.cs
            1 MM N... 100644 100644 100644 aaa bbb both.cs
            ? untracked.cs
            ? another.cs
            """;

        var status = GitStatusParser.Parse(output);

        Assert.True(status.IsRepository);
        Assert.Equal("Development", status.Branch);
        Assert.Equal("origin/Development", status.Upstream);
        Assert.Equal("1a2b3c4d5e", status.HeadCommit);
        Assert.Equal(3, status.Ahead);
        Assert.Equal(2, status.Behind);
        Assert.Equal(2, status.StagedCount);
        Assert.Equal(2, status.UnstagedCount);
        Assert.Equal(2, status.UntrackedCount);
        Assert.True(status.IsDirty);
    }

    [Fact]
    public void ParsesDetachedHead()
    {
        const string output = """
            # branch.oid 1a2b3c4d5e
            # branch.head (detached)
            """;

        var status = GitStatusParser.Parse(output);

        Assert.True(status.IsDetached);
        Assert.Null(status.Branch);
    }

    [Fact]
    public void ParsesUnmergedEntriesAsConflicts()
    {
        const string output = """
            # branch.oid 1a2b3c4d5e
            # branch.head main
            u UU N... 100644 100644 100644 100644 aaa bbb ccc src/Conflicted.cs
            """;

        var status = GitStatusParser.Parse(output);

        Assert.Equal(1, status.ConflictedCount);
        Assert.Equal("src/Conflicted.cs", status.ConflictedFiles[0]);
        Assert.True(status.HasTrackedChanges);
    }

    [Fact]
    public void CleanRepositoryIsNotDirty()
    {
        const string output = """
            # branch.oid 1a2b3c4d5e
            # branch.head main
            # branch.upstream origin/main
            # branch.ab +0 -0
            """;

        var status = GitStatusParser.Parse(output);

        Assert.False(status.IsDirty);
        Assert.Equal(0, status.Ahead);
        Assert.Equal(0, status.Behind);
    }

    [Fact]
    public void HandlesEmptyOutput()
    {
        var status = GitStatusParser.Parse(string.Empty);

        Assert.True(status.IsRepository);
        Assert.Null(status.Branch);
        Assert.False(status.IsDirty);
    }
}
