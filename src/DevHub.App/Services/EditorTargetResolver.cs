using DevHub.Core.Processes;
using DevHub.Data;

namespace DevHub.App.Services;

public static class EditorTargetResolver
{
    private static readonly string[] SolutionAwareEditorIds = ["visualstudio", "rider"];

    private static readonly string[] OpenableProjectExtensions =
        [".sln", ".slnx", ".csproj", ".fsproj", ".vbproj"];

    public static string Resolve(ExternalTool editor, ProjectRecord project)
    {
        if (!SolutionAwareEditorIds.Contains(editor.Id, StringComparer.OrdinalIgnoreCase))
        {
            return project.Path;
        }

        if (project.MarkerFile is not { Length: > 0 } marker)
        {
            return project.Path;
        }

        var extension = Path.GetExtension(marker);
        if (!OpenableProjectExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            return project.Path;
        }

        return Path.Combine(project.Path, marker);
    }
}
