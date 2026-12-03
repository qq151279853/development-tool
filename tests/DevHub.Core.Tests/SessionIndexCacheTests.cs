using DevHub.Core.Claude;
using DevHub.Data;

namespace DevHub.Core.Tests;

public sealed class SessionIndexCacheTests
{
    private const string Line =
        """{"type":"user","message":{"role":"user","content":"缓存测试"},"timestamp":"2026-11-12T12:01:00.000Z","cwd":"D:\repo","sessionId":"abc-123","version":"2.1.268","gitBranch":"main"}""";

    [Fact]
    public async Task SecondRunReadsFromDatabaseInsteadOfReparsing()
    {
        using var temp = new TempDirectory();
        var projects = temp.CreateDirectory("projects", "D--repo");
        var file = Path.Combine(projects, "abc-123.jsonl");
        await File.WriteAllTextAsync(file, Line);

        var databasePath = Path.Combine(temp.Path, "data.db");
        var projectsDirectory = Path.Combine(temp.Path, "projects");

        using (var database = new DevHubDatabase(databasePath))
        {
            var index = new ClaudeSessionIndex(projectsDirectory, database);
            var sessions = await index.DiscoverAsync();
            Assert.Equal("缓存测试", Assert.Single(sessions).FirstPrompt);
        }

        using (var database = new DevHubDatabase(databasePath))
        {
            var cached = database.LoadAll();
            var entry = Assert.Single(cached);
            Assert.Equal("缓存测试", entry.Value.FirstPrompt);
            Assert.Equal("main", entry.Value.GitBranch);
            Assert.Equal("D:\repo", entry.Value.WorkingDirectory);
            Assert.Equal(new FileInfo(file).Length, entry.Value.FileSizeBytes);

            File.Delete(file);
            var index = new ClaudeSessionIndex(projectsDirectory, database);
            var sessions = await index.DiscoverAsync();

            Assert.Empty(sessions);
            Assert.Empty(database.LoadAll());
        }
    }

    [Fact]
    public async Task ChangedFileIsReparsed()
    {
        using var temp = new TempDirectory();
        var projects = temp.CreateDirectory("projects", "D--repo");
        var file = Path.Combine(projects, "abc-123.jsonl");
        await File.WriteAllTextAsync(file, Line);

        var databasePath = Path.Combine(temp.Path, "data.db");
        var projectsDirectory = Path.Combine(temp.Path, "projects");

        using var database = new DevHubDatabase(databasePath);
        var first = await new ClaudeSessionIndex(projectsDirectory, database).DiscoverAsync();
        Assert.Equal(1, Assert.Single(first).UserMessageCount);

        await File.AppendAllTextAsync(file, "\n" + Line.Replace("缓存测试", "第二条"));

        var second = await new ClaudeSessionIndex(projectsDirectory, database).DiscoverAsync();
        var session = Assert.Single(second);
        Assert.Equal(2, session.UserMessageCount);
        Assert.Equal("第二条", session.LastPrompt);
    }
}
