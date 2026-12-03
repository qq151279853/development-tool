using DevHub.Core.Git;

namespace DevHub.Core.Tests;

public sealed class GitRefNameValidatorTests
{
    [Theory]
    [InlineData("feature/login")]
    [InlineData("Development")]
    [InlineData("release-1.2.0")]
    [InlineData("fix/issue-123")]
    public void AcceptsValidNames(string name) => Assert.True(GitRefNameValidator.IsValidBranchName(name));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("@")]
    [InlineData("/leading")]
    [InlineData("trailing/")]
    [InlineData("trailing.")]
    [InlineData("double//slash")]
    [InlineData("two..dots")]
    [InlineData("ref@{0}")]
    [InlineData("with space")]
    [InlineData("with~tilde")]
    [InlineData("with^caret")]
    [InlineData("with:colon")]
    [InlineData("with?question")]
    [InlineData("with*star")]
    [InlineData("with[bracket")]
    [InlineData(".hiddenstart")]
    [InlineData("feature/.hidden")]
    [InlineData("feature/branch.lock")]
    public void RejectsInvalidNames(string name) => Assert.False(GitRefNameValidator.IsValidBranchName(name));

    [Fact]
    public void ReturnsReasonForInvalidName()
    {
        var reason = GitRefNameValidator.Validate("with space");
        Assert.NotNull(reason);
        Assert.Contains("空格", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ReturnsNullForValidName() => Assert.Null(GitRefNameValidator.Validate("feature/ok"));
}
