namespace DevHub.Core.Claude;

public interface IClaudeSessionStore
{
    IReadOnlyDictionary<string, ClaudeSessionInfo> LoadAll();

    void Save(ClaudeSessionInfo info);

    void Remove(IEnumerable<string> filePaths);
}
