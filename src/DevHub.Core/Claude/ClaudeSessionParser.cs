using System.Text;
using System.Text.Json;

namespace DevHub.Core.Claude;

public static class ClaudeSessionParser
{
    private const int MaxSearchTextLength = 32 * 1024;
    private const int PromptPreviewLength = 400;
    private const int MaxPreviewMessageLength = 8 * 1024;

    private static readonly string[] NoisePrefixes =
    [
        "<local-command-caveat>",
        "<command-name>",
        "<command-message>",
        "<command-args>",
        "<local-command-stdout>",
        "<local-command-stderr>",
        "<bash-input>",
        "<bash-stdout>",
        "Caveat: The messages below were generated"
    ];

    public static ClaudeSessionInfo Parse(string filePath, CancellationToken cancellationToken = default)
    {
        var fileInfo = new FileInfo(filePath);
        var sessionId = Path.GetFileNameWithoutExtension(filePath);

        string? workingDirectory = null;
        string? firstPrompt = null;
        string? lastPrompt = null;
        string? gitBranch = null;
        string? version = null;
        DateTimeOffset? startedAt = null;
        DateTimeOffset? lastActivity = null;
        var messageCount = 0;
        var userMessageCount = 0;
        var parseFailed = false;
        var searchText = new StringBuilder();

        try
        {
            using var reader = new StreamReader(
                new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
                Encoding.UTF8);

            while (reader.ReadLine() is { } line)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (line.Length == 0)
                {
                    continue;
                }

                JsonDocument document;
                try
                {
                    document = JsonDocument.Parse(line);
                }
                catch (JsonException)
                {
                    parseFailed = true;
                    continue;
                }

                using (document)
                {
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (workingDirectory is null && TryGetString(root, "cwd") is { Length: > 0 } cwd)
                    {
                        workingDirectory = cwd;
                    }

                    if (TryGetString(root, "gitBranch") is { Length: > 0 } branch)
                    {
                        gitBranch = branch;
                    }

                    if (TryGetString(root, "version") is { Length: > 0 } cliVersion)
                    {
                        version = cliVersion;
                    }

                    if (TryGetString(root, "sessionId") is { Length: > 0 } id)
                    {
                        sessionId = id;
                    }

                    if (TryGetString(root, "timestamp") is { Length: > 0 } rawTimestamp &&
                        DateTimeOffset.TryParse(rawTimestamp, out var parsedTimestamp))
                    {
                        startedAt ??= parsedTimestamp;
                        if (lastActivity is null || parsedTimestamp > lastActivity)
                        {
                            lastActivity = parsedTimestamp;
                        }
                    }

                    var recordType = TryGetString(root, "type");
                    if (recordType is not ("user" or "assistant"))
                    {
                        continue;
                    }

                    var isSidechain = root.TryGetProperty("isSidechain", out var sidechain) &&
                                      sidechain.ValueKind == JsonValueKind.True;
                    if (isSidechain)
                    {
                        continue;
                    }

                    messageCount++;

                    if (recordType != "user")
                    {
                        continue;
                    }

                    userMessageCount++;

                    var isMeta = root.TryGetProperty("isMeta", out var meta) && meta.ValueKind == JsonValueKind.True;
                    if (isMeta || !root.TryGetProperty("message", out var message))
                    {
                        continue;
                    }

                    var text = ExtractText(message);
                    if (text.Length == 0 || IsNoise(text))
                    {
                        continue;
                    }

                    firstPrompt ??= Truncate(text, PromptPreviewLength);
                    lastPrompt = Truncate(text, PromptPreviewLength);

                    if (searchText.Length < MaxSearchTextLength)
                    {
                        searchText.Append(text).Append('\n');
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            parseFailed = true;
        }

        return new ClaudeSessionInfo
        {
            SessionId = sessionId,
            FilePath = filePath,
            WorkingDirectory = workingDirectory,
            FirstPrompt = firstPrompt,
            LastPrompt = lastPrompt,
            StartedAt = startedAt,
            LastActivityAt = lastActivity ?? (fileInfo.Exists ? fileInfo.LastWriteTimeUtc : null),
            MessageCount = messageCount,
            UserMessageCount = userMessageCount,
            GitBranch = gitBranch,
            ClaudeVersion = version,
            FileSizeBytes = fileInfo.Exists ? fileInfo.Length : 0,
            FileWriteTimeUtc = fileInfo.Exists ? fileInfo.LastWriteTimeUtc : default,
            ParseFailed = parseFailed,
            SearchText = searchText.ToString()
        };
    }

    public static IReadOnlyList<ClaudeMessage> ReadMessages(
        string filePath,
        int maxMessages = 500,
        int maxCharacters = 2 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var messages = new List<ClaudeMessage>();
        var budget = maxCharacters;

        try
        {
            using var reader = new StreamReader(
                new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
                Encoding.UTF8);

            while (reader.ReadLine() is { } line && messages.Count < maxMessages && budget > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (line.Length == 0)
                {
                    continue;
                }

                JsonDocument document;
                try
                {
                    document = JsonDocument.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }

                using (document)
                {
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var recordType = TryGetString(root, "type");
                    if (recordType is not ("user" or "assistant") || !root.TryGetProperty("message", out var message))
                    {
                        continue;
                    }

                    var toolUses = new List<string>();
                    var hasThinking = false;
                    if (message.TryGetProperty("content", out var content) &&
                        content.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var block in content.EnumerateArray())
                        {
                            var blockType = TryGetString(block, "type");
                            if (blockType == "tool_use")
                            {
                                toolUses.Add(TryGetString(block, "name") ?? "tool");
                            }
                            else if (blockType == "thinking")
                            {
                                hasThinking = true;
                            }
                        }
                    }

                    var text = ExtractText(message);
                    if (text.Length == 0 && toolUses.Count == 0)
                    {
                        continue;
                    }

                    if (text.Length > MaxPreviewMessageLength)
                    {
                        text = text[..MaxPreviewMessageLength] + "\n…（内容过长，已截断）";
                    }

                    budget -= text.Length;

                    messages.Add(new ClaudeMessage
                    {
                        Role = recordType,
                        Text = text,
                        Timestamp = TryGetString(root, "timestamp") is { Length: > 0 } raw &&
                                    DateTimeOffset.TryParse(raw, out var parsed)
                            ? parsed
                            : null,
                        IsSidechain = root.TryGetProperty("isSidechain", out var sidechain) &&
                                      sidechain.ValueKind == JsonValueKind.True,
                        IsMeta = root.TryGetProperty("isMeta", out var meta) && meta.ValueKind == JsonValueKind.True,
                        ToolUses = toolUses,
                        HasThinking = hasThinking
                    });
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return messages;
        }

        return messages;
    }

    internal static string ExtractText(JsonElement message)
    {
        if (!message.TryGetProperty("content", out var content))
        {
            return string.Empty;
        }

        if (content.ValueKind == JsonValueKind.String)
        {
            return StripSystemReminders(content.GetString() ?? string.Empty);
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (TryGetString(block, "type") != "text")
            {
                continue;
            }

            if (TryGetString(block, "text") is { Length: > 0 } text)
            {
                if (builder.Length > 0)
                {
                    builder.Append('\n');
                }

                builder.Append(text);
            }
        }

        return StripSystemReminders(builder.ToString());
    }

    internal static string StripSystemReminders(string text)
    {
        const string open = "<system-reminder>";
        const string close = "</system-reminder>";

        var start = text.IndexOf(open, StringComparison.Ordinal);
        if (start < 0)
        {
            return text.Trim();
        }

        var builder = new StringBuilder(text.Length);
        var cursor = 0;
        while (start >= 0)
        {
            builder.Append(text, cursor, start - cursor);
            var end = text.IndexOf(close, start, StringComparison.Ordinal);
            if (end < 0)
            {
                cursor = text.Length;
                break;
            }

            cursor = end + close.Length;
            start = text.IndexOf(open, cursor, StringComparison.Ordinal);
        }

        if (cursor < text.Length)
        {
            builder.Append(text, cursor, text.Length - cursor);
        }

        return builder.ToString().Trim();
    }

    internal static bool IsNoise(string text)
    {
        foreach (var prefix in NoisePrefixes)
        {
            if (text.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static string Truncate(string value, int maxLength)
    {
        var normalized = value.ReplaceLineEndings(" ").Trim();
        return normalized.Length <= maxLength ? normalized : normalized[..maxLength] + "…";
    }

    private static string? TryGetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
}
