namespace DevHub.Core.Git;

public static class GitStatusParser
{
    public static GitStatus Parse(string porcelainV2Output)
    {
        string? branch = null;
        string? upstream = null;
        string? headCommit = null;
        var detached = false;
        var ahead = 0;
        var behind = 0;
        var staged = 0;
        var unstaged = 0;
        var untracked = 0;
        var conflicted = new List<string>();

        foreach (var rawLine in porcelainV2Output.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '#')
            {
                var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                {
                    continue;
                }

                switch (parts[1])
                {
                    case "branch.oid" when parts.Length > 2:
                        headCommit = parts[2];
                        break;
                    case "branch.head" when parts.Length > 2:
                        if (parts[2] == "(detached)")
                        {
                            detached = true;
                        }
                        else
                        {
                            branch = parts[2];
                        }

                        break;
                    case "branch.upstream" when parts.Length > 2:
                        upstream = parts[2];
                        break;
                    case "branch.ab" when parts.Length > 2:
                        foreach (var token in parts[2].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (token.Length < 2 || !int.TryParse(token[1..], out var value))
                            {
                                continue;
                            }

                            if (token[0] == '+')
                            {
                                ahead = value;
                            }
                            else if (token[0] == '-')
                            {
                                behind = value;
                            }
                        }

                        break;
                }

                continue;
            }

            switch (line[0])
            {
                case '1':
                case '2':
                {
                    var fields = line.Split(' ');
                    if (fields.Length < 2 || fields[1].Length < 2)
                    {
                        break;
                    }

                    if (fields[1][0] != '.')
                    {
                        staged++;
                    }

                    if (fields[1][1] != '.')
                    {
                        unstaged++;
                    }

                    break;
                }

                case 'u':
                {
                    var fields = line.Split(' ', 11);
                    conflicted.Add(fields.Length >= 11 ? fields[10] : line);
                    break;
                }

                case '?':
                    untracked++;
                    break;
            }
        }

        return new GitStatus
        {
            IsRepository = true,
            Branch = branch,
            Upstream = upstream,
            HeadCommit = headCommit,
            IsDetached = detached,
            Ahead = ahead,
            Behind = behind,
            StagedCount = staged,
            UnstagedCount = unstaged,
            UntrackedCount = untracked,
            ConflictedCount = conflicted.Count,
            ConflictedFiles = conflicted
        };
    }
}
