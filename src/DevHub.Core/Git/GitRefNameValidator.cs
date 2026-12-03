namespace DevHub.Core.Git;

public static class GitRefNameValidator
{
    private static readonly char[] ForbiddenCharacters = ['~', '^', ':', '?', '*', '[', '\\', ' '];

    public static bool IsValidBranchName(string? name) => Validate(name) is null;

    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "分支名不能为空。";
        }

        if (name == "@")
        {
            return "分支名不能是 @。";
        }

        if (name.StartsWith('/') || name.EndsWith('/'))
        {
            return "分支名不能以 / 开头或结尾。";
        }

        if (name.EndsWith('.'))
        {
            return "分支名不能以 . 结尾。";
        }

        if (name.Contains("//", StringComparison.Ordinal))
        {
            return "分支名不能包含连续的 /。";
        }

        if (name.Contains("..", StringComparison.Ordinal))
        {
            return "分支名不能包含 ..。";
        }

        if (name.Contains("@{", StringComparison.Ordinal))
        {
            return "分支名不能包含 @{。";
        }

        foreach (var character in name)
        {
            if (char.IsControl(character))
            {
                return "分支名不能包含控制字符。";
            }

            if (character == ' ')
            {
                return "分支名不能包含空格。";
            }

            if (ForbiddenCharacters.Contains(character))
            {
                return $"分支名不能包含字符 '{character}'。";
            }
        }

        foreach (var segment in name.Split('/'))
        {
            if (segment.Length == 0)
            {
                return "分支名不能包含空的路径片段。";
            }

            if (segment.StartsWith('.'))
            {
                return "分支名的每一段都不能以 . 开头。";
            }

            if (segment.EndsWith(".lock", StringComparison.Ordinal))
            {
                return "分支名的每一段都不能以 .lock 结尾。";
            }
        }

        return null;
    }
}
