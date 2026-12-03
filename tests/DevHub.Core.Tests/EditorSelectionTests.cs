using DevHub.App.Services;
using DevHub.Core.Processes;
using DevHub.Core.Projects;
using DevHub.Data;

namespace DevHub.Core.Tests;

public sealed class EditorSelectionTests
{
    private const string SsmsPath =
        @"C:\Program Files\Microsoft SQL Server Management Studio 21\Release\Common7\IDE\SSMS.exe";

    private const string DevenvPath =
        @"C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\devenv.exe";

    private static readonly ExternalTool VisualStudio = Editor("visualstudio", "Visual Studio");
    private static readonly ExternalTool VsCode = Editor("vscode", "Visual Studio Code");
    private static readonly ExternalTool Rider = Editor("rider", "JetBrains Rider");
    private static readonly ExternalTool Cursor = Editor("cursor", "Cursor");

    private static readonly IReadOnlyList<ExternalTool> All = [VsCode, Cursor, Rider, VisualStudio];

    private static readonly Dictionary<string, string> NoOverrides = [];

    [Theory]
    [InlineData(ProjectKind.DotnetSolution, "visualstudio")]
    [InlineData(ProjectKind.DotnetProject, "visualstudio")]
    [InlineData(ProjectKind.Node, "vscode")]
    [InlineData(ProjectKind.Python, "vscode")]
    [InlineData(ProjectKind.Go, "vscode")]
    [InlineData(ProjectKind.Rust, "vscode")]
    [InlineData(ProjectKind.GitRepository, "vscode")]
    public void PicksVisualStudioForDotnetAndVsCodeForTheRest(ProjectKind kind, string expectedId)
    {
        var editor = AppServices.ResolveEditor(All, kind, NoOverrides, fallback: null);
        Assert.Equal(expectedId, editor?.Id);
    }

    [Fact]
    public void FallsBackToRiderForDotnetWhenVisualStudioIsMissing()
    {
        var editor = AppServices.ResolveEditor([VsCode, Rider], ProjectKind.DotnetSolution, NoOverrides, null);
        Assert.Equal("rider", editor?.Id);
    }

    [Fact]
    public void FallsBackToCursorForFrontendWhenVsCodeIsMissing()
    {
        var editor = AppServices.ResolveEditor([Cursor, VisualStudio], ProjectKind.Node, NoOverrides, null);
        Assert.Equal("cursor", editor?.Id);
    }

    [Fact]
    public void ExplicitPerKindOverrideWins()
    {
        var overrides = new Dictionary<string, string> { [nameof(ProjectKind.DotnetProject)] = "vscode" };

        Assert.Equal("vscode", AppServices.ResolveEditor(All, ProjectKind.DotnetProject, overrides, null)?.Id);
        Assert.Equal("visualstudio", AppServices.ResolveEditor(All, ProjectKind.DotnetSolution, overrides, null)?.Id);
    }

    [Fact]
    public void IgnoresOverridePointingAtAnEditorThatIsNotInstalled()
    {
        var overrides = new Dictionary<string, string> { [nameof(ProjectKind.Node)] = "sublime" };

        Assert.Equal("vscode", AppServices.ResolveEditor(All, ProjectKind.Node, overrides, null)?.Id);
    }

    [Fact]
    public void ReturnsNullWhenNoEditorIsInstalled() =>
        Assert.Null(AppServices.ResolveEditor([], ProjectKind.Node, NoOverrides, null));

    [Fact]
    public void VisualStudioOpensTheSolutionFileRatherThanTheFolder()
    {
        var project = Record(@"D:\repo", ProjectKind.DotnetSolution, "App.sln");

        Assert.Equal(@"D:\repo\App.sln", EditorTargetResolver.Resolve(VisualStudio, project));
        Assert.Equal(@"D:\repo\App.sln", EditorTargetResolver.Resolve(Rider, project));
    }

    [Fact]
    public void VisualStudioOpensTheProjectFileForAChildProject()
    {
        var project = Record(@"D:\repo\src\Api", ProjectKind.DotnetProject, "Api.csproj");

        Assert.Equal(@"D:\repo\src\Api\Api.csproj", EditorTargetResolver.Resolve(VisualStudio, project));
    }

    [Fact]
    public void FolderEditorsAlwaysOpenTheDirectory()
    {
        var project = Record(@"D:\repo", ProjectKind.DotnetSolution, "App.sln");

        Assert.Equal(@"D:\repo", EditorTargetResolver.Resolve(VsCode, project));
        Assert.Equal(@"D:\repo", EditorTargetResolver.Resolve(Cursor, project));
    }

    [Fact]
    public void SolutionAwareEditorsOpenTheDirectoryForNonDotnetProjects()
    {
        Assert.Equal(@"D:\web",
            EditorTargetResolver.Resolve(VisualStudio, Record(@"D:\web", ProjectKind.Node, "package.json")));
        Assert.Equal(@"D:\docs",
            EditorTargetResolver.Resolve(VisualStudio, Record(@"D:\docs", ProjectKind.GitRepository, ".git")));
    }

    [Fact]
    public void SkipsSqlServerManagementStudioAndPicksDevenv()
    {
        var output = SsmsPath + "\r\n" + DevenvPath + "\r\n";

        Assert.Equal(DevenvPath, ExternalToolDetector.SelectDevenv(output));
    }

    [Fact]
    public void ReturnsNullWhenVsWhereFindsNoIde()
    {
        Assert.Null(ExternalToolDetector.SelectDevenv(string.Empty));
        Assert.Null(ExternalToolDetector.SelectDevenv("  \r\n  \r\n"));
        Assert.Null(ExternalToolDetector.SelectDevenv(SsmsPath));
    }

    private static ExternalTool Editor(string id, string name) => new()
    {
        Id = id,
        DisplayName = name,
        Executable = $"{id}.exe",
        Kind = ExternalToolKind.Editor
    };

    private static ProjectRecord Record(string path, ProjectKind kind, string marker) => new()
    {
        Path = path,
        Name = System.IO.Path.GetFileName(path),
        Kind = kind,
        MarkerFile = marker
    };
}
