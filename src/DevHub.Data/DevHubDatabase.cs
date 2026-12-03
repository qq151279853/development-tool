using System.Text.Json;
using DevHub.Core.Claude;
using DevHub.Core.Projects;
using Microsoft.Data.Sqlite;

namespace DevHub.Data;

public sealed class DevHubDatabase : IDisposable, IClaudeSessionStore
{
    private const int SchemaVersion = 2;

    private readonly SqliteConnection _connection;

    public DevHubDatabase(string? databasePath = null)
    {
        var path = databasePath ?? AppPaths.DatabaseFile;
        if (!string.Equals(path, ":memory:", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        }

        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = false
        }.ToString());

        _connection.Open();
        Execute("PRAGMA journal_mode=WAL;");
        Execute("PRAGMA foreign_keys=ON;");
        Migrate();
    }

    public void Dispose() => _connection.Dispose();

    private void Migrate()
    {
        using var versionCommand = _connection.CreateCommand();
        versionCommand.CommandText = "PRAGMA user_version;";
        var current = Convert.ToInt32(versionCommand.ExecuteScalar() ?? 0);
        if (current >= SchemaVersion)
        {
            return;
        }

        Execute("""
            CREATE TABLE IF NOT EXISTS workspace (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                root_path   TEXT NOT NULL UNIQUE,
                max_depth   INTEGER NOT NULL DEFAULT 4,
                exclude_json TEXT NOT NULL DEFAULT '[]',
                last_scan_at TEXT
            );

            CREATE TABLE IF NOT EXISTS project (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                workspace_id  INTEGER NOT NULL REFERENCES workspace(id) ON DELETE CASCADE,
                path          TEXT NOT NULL UNIQUE,
                name          TEXT NOT NULL,
                display_name  TEXT,
                kind          INTEGER NOT NULL,
                marker_file   TEXT,
                git_root      TEXT,
                parent_path   TEXT,
                favorite      INTEGER NOT NULL DEFAULT 0,
                tags_json     TEXT NOT NULL DEFAULT '[]',
                last_opened_at TEXT,
                removed_at    TEXT
            );

            CREATE INDEX IF NOT EXISTS ix_project_workspace ON project(workspace_id);

            CREATE TABLE IF NOT EXISTS launch_profile (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                project_id INTEGER NOT NULL REFERENCES project(id) ON DELETE CASCADE,
                name       TEXT NOT NULL,
                command    TEXT NOT NULL,
                args_json  TEXT NOT NULL DEFAULT '[]',
                cwd        TEXT,
                env_json   TEXT NOT NULL DEFAULT '{}',
                http_capture INTEGER NOT NULL DEFAULT 0,
                open_url   TEXT
            );

            CREATE INDEX IF NOT EXISTS ix_launch_profile_project ON launch_profile(project_id);

            CREATE TABLE IF NOT EXISTS claude_session_meta (
                session_id TEXT PRIMARY KEY,
                title      TEXT,
                tags_json  TEXT NOT NULL DEFAULT '[]',
                pinned     INTEGER NOT NULL DEFAULT 0,
                archived   INTEGER NOT NULL DEFAULT 0,
                note       TEXT,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS http_capture_session (
                id                INTEGER PRIMARY KEY AUTOINCREMENT,
                project_id        INTEGER,
                launch_profile_id INTEGER,
                started_at        TEXT NOT NULL,
                ended_at          TEXT
            );

            CREATE TABLE IF NOT EXISTS http_exchange (
                id                 INTEGER PRIMARY KEY AUTOINCREMENT,
                capture_session_id INTEGER NOT NULL REFERENCES http_capture_session(id) ON DELETE CASCADE,
                started_at         TEXT NOT NULL,
                duration_ms        INTEGER NOT NULL DEFAULT 0,
                pid                INTEGER,
                method             TEXT NOT NULL,
                url                TEXT NOT NULL,
                host               TEXT,
                status             INTEGER,
                request_headers    TEXT,
                request_body       BLOB,
                response_headers   TEXT,
                response_body      BLOB,
                error              TEXT,
                replayed_from      INTEGER
            );

            CREATE INDEX IF NOT EXISTS ix_http_exchange_session ON http_exchange(capture_session_id);

            CREATE TABLE IF NOT EXISTS claude_session_index (
                file_path          TEXT PRIMARY KEY,
                session_id         TEXT NOT NULL,
                working_directory  TEXT,
                first_prompt       TEXT,
                last_prompt        TEXT,
                started_at         TEXT,
                last_activity_at   TEXT,
                message_count      INTEGER NOT NULL DEFAULT 0,
                user_message_count INTEGER NOT NULL DEFAULT 0,
                git_branch         TEXT,
                claude_version     TEXT,
                file_size          INTEGER NOT NULL DEFAULT 0,
                file_write_time    TEXT NOT NULL,
                parse_failed       INTEGER NOT NULL DEFAULT 0,
                search_text        TEXT NOT NULL DEFAULT ''
            );
            """);

        Execute($"PRAGMA user_version={SchemaVersion};");
    }

    public long AddWorkspace(string rootPath, int maxDepth, IReadOnlyList<string> exclusions)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO workspace (root_path, max_depth, exclude_json)
            VALUES ($root, $depth, $exclude)
            ON CONFLICT(root_path) DO UPDATE SET max_depth = $depth, exclude_json = $exclude
            RETURNING id;
            """;
        command.Parameters.AddWithValue("$root", Path.TrimEndingDirectorySeparator(rootPath));
        command.Parameters.AddWithValue("$depth", maxDepth);
        command.Parameters.AddWithValue("$exclude", SerializeList(exclusions));
        return Convert.ToInt64(command.ExecuteScalar()!);
    }

    public void RemoveWorkspace(long id)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM workspace WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<WorkspaceRecord> GetWorkspaces()
    {
        using var command = _connection.CreateCommand();
        command.CommandText =
            "SELECT id, root_path, max_depth, exclude_json, last_scan_at FROM workspace ORDER BY root_path;";

        var workspaces = new List<WorkspaceRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            workspaces.Add(new WorkspaceRecord
            {
                Id = reader.GetInt64(0),
                RootPath = reader.GetString(1),
                MaxDepth = reader.GetInt32(2),
                Exclusions = DeserializeList(reader.GetString(3)),
                LastScanAt = ReadDate(reader, 4)
            });
        }

        return workspaces;
    }

    public void MarkWorkspaceScanned(long id, DateTimeOffset timestamp)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE workspace SET last_scan_at = $at WHERE id = $id;";
        command.Parameters.AddWithValue("$at", timestamp.ToString("O"));
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public void SyncProjects(long workspaceId, IReadOnlyList<DiscoveredProject> discovered)
    {
        using var transaction = _connection.BeginTransaction();

        using (var clear = _connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "UPDATE project SET removed_at = $now WHERE workspace_id = $workspace;";
            clear.Parameters.AddWithValue("$now", DateTimeOffset.Now.ToString("O"));
            clear.Parameters.AddWithValue("$workspace", workspaceId);
            clear.ExecuteNonQuery();
        }

        foreach (var project in discovered)
        {
            using var upsert = _connection.CreateCommand();
            upsert.Transaction = transaction;
            upsert.CommandText = """
                INSERT INTO project (workspace_id, path, name, kind, marker_file, git_root, parent_path, removed_at)
                VALUES ($workspace, $path, $name, $kind, $marker, $gitRoot, $parent, NULL)
                ON CONFLICT(path) DO UPDATE SET
                    workspace_id = $workspace,
                    name = $name,
                    kind = $kind,
                    marker_file = $marker,
                    git_root = $gitRoot,
                    parent_path = $parent,
                    removed_at = NULL;
                """;
            upsert.Parameters.AddWithValue("$workspace", workspaceId);
            upsert.Parameters.AddWithValue("$path", project.Path);
            upsert.Parameters.AddWithValue("$name", project.Name);
            upsert.Parameters.AddWithValue("$kind", (int)project.Kind);
            upsert.Parameters.AddWithValue("$marker", (object?)project.MarkerFile ?? DBNull.Value);
            upsert.Parameters.AddWithValue("$gitRoot", (object?)project.GitRoot ?? DBNull.Value);
            upsert.Parameters.AddWithValue("$parent", (object?)project.ParentPath ?? DBNull.Value);
            upsert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public IReadOnlyList<ProjectRecord> GetProjects(bool includeRemoved = false)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"""
            SELECT id, workspace_id, path, name, display_name, kind, marker_file, git_root,
                   parent_path, favorite, tags_json, last_opened_at, removed_at
            FROM project
            {(includeRemoved ? string.Empty : "WHERE removed_at IS NULL")}
            ORDER BY favorite DESC, last_opened_at DESC, name;
            """;

        var projects = new List<ProjectRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            projects.Add(new ProjectRecord
            {
                Id = reader.GetInt64(0),
                WorkspaceId = reader.GetInt64(1),
                Path = reader.GetString(2),
                Name = reader.GetString(3),
                DisplayName = reader.IsDBNull(4) ? null : reader.GetString(4),
                Kind = (ProjectKind)reader.GetInt32(5),
                MarkerFile = reader.IsDBNull(6) ? null : reader.GetString(6),
                GitRoot = reader.IsDBNull(7) ? null : reader.GetString(7),
                ParentPath = reader.IsDBNull(8) ? null : reader.GetString(8),
                Favorite = reader.GetInt32(9) != 0,
                Tags = DeserializeList(reader.GetString(10)),
                LastOpenedAt = ReadDate(reader, 11),
                RemovedAt = ReadDate(reader, 12)
            });
        }

        return projects;
    }

    public void SetProjectFavorite(long projectId, bool favorite)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE project SET favorite = $favorite WHERE id = $id;";
        command.Parameters.AddWithValue("$favorite", favorite ? 1 : 0);
        command.Parameters.AddWithValue("$id", projectId);
        command.ExecuteNonQuery();
    }

    public void SetProjectDisplayName(long projectId, string? displayName)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE project SET display_name = $name WHERE id = $id;";
        command.Parameters.AddWithValue("$name", (object?)displayName ?? DBNull.Value);
        command.Parameters.AddWithValue("$id", projectId);
        command.ExecuteNonQuery();
    }

    public void SetProjectTags(long projectId, IReadOnlyList<string> tags)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE project SET tags_json = $tags WHERE id = $id;";
        command.Parameters.AddWithValue("$tags", SerializeList(tags));
        command.Parameters.AddWithValue("$id", projectId);
        command.ExecuteNonQuery();
    }

    public void TouchProject(long projectId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE project SET last_opened_at = $now WHERE id = $id;";
        command.Parameters.AddWithValue("$now", DateTimeOffset.Now.ToString("O"));
        command.Parameters.AddWithValue("$id", projectId);
        command.ExecuteNonQuery();
    }

    public long SaveLaunchProfile(LaunchProfileRecord profile)
    {
        using var command = _connection.CreateCommand();
        if (profile.Id == 0)
        {
            command.CommandText = """
                INSERT INTO launch_profile (project_id, name, command, args_json, cwd, env_json, http_capture, open_url)
                VALUES ($project, $name, $command, $args, $cwd, $env, $capture, $url)
                RETURNING id;
                """;
        }
        else
        {
            command.CommandText = """
                UPDATE launch_profile
                SET project_id = $project, name = $name, command = $command, args_json = $args,
                    cwd = $cwd, env_json = $env, http_capture = $capture, open_url = $url
                WHERE id = $id
                RETURNING id;
                """;
            command.Parameters.AddWithValue("$id", profile.Id);
        }

        command.Parameters.AddWithValue("$project", profile.ProjectId);
        command.Parameters.AddWithValue("$name", profile.Name);
        command.Parameters.AddWithValue("$command", profile.Command);
        command.Parameters.AddWithValue("$args", SerializeList(profile.Arguments));
        command.Parameters.AddWithValue("$cwd", (object?)profile.WorkingDirectory ?? DBNull.Value);
        command.Parameters.AddWithValue("$env", SerializeDictionary(profile.Environment));
        command.Parameters.AddWithValue("$capture", profile.CaptureHttp ? 1 : 0);
        command.Parameters.AddWithValue("$url", (object?)profile.OpenUrl ?? DBNull.Value);
        return Convert.ToInt64(command.ExecuteScalar()!);
    }

    public void DeleteLaunchProfile(long id)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM launch_profile WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<LaunchProfileRecord> GetLaunchProfiles(long projectId)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT id, project_id, name, command, args_json, cwd, env_json, http_capture, open_url
            FROM launch_profile WHERE project_id = $project ORDER BY id;
            """;
        command.Parameters.AddWithValue("$project", projectId);

        var profiles = new List<LaunchProfileRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            profiles.Add(new LaunchProfileRecord
            {
                Id = reader.GetInt64(0),
                ProjectId = reader.GetInt64(1),
                Name = reader.GetString(2),
                Command = reader.GetString(3),
                Arguments = DeserializeList(reader.GetString(4)),
                WorkingDirectory = reader.IsDBNull(5) ? null : reader.GetString(5),
                Environment = DeserializeDictionary(reader.GetString(6)),
                CaptureHttp = reader.GetInt32(7) != 0,
                OpenUrl = reader.IsDBNull(8) ? null : reader.GetString(8)
            });
        }

        return profiles;
    }

    public void SaveSessionMeta(ClaudeSessionMetaRecord meta)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO claude_session_meta (session_id, title, tags_json, pinned, archived, note, updated_at)
            VALUES ($id, $title, $tags, $pinned, $archived, $note, $updated)
            ON CONFLICT(session_id) DO UPDATE SET
                title = $title, tags_json = $tags, pinned = $pinned,
                archived = $archived, note = $note, updated_at = $updated;
            """;
        command.Parameters.AddWithValue("$id", meta.SessionId);
        command.Parameters.AddWithValue("$title", (object?)meta.Title ?? DBNull.Value);
        command.Parameters.AddWithValue("$tags", SerializeList(meta.Tags));
        command.Parameters.AddWithValue("$pinned", meta.Pinned ? 1 : 0);
        command.Parameters.AddWithValue("$archived", meta.Archived ? 1 : 0);
        command.Parameters.AddWithValue("$note", (object?)meta.Note ?? DBNull.Value);
        command.Parameters.AddWithValue("$updated", meta.UpdatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }

    public IReadOnlyDictionary<string, ClaudeSessionMetaRecord> GetSessionMeta()
    {
        using var command = _connection.CreateCommand();
        command.CommandText =
            "SELECT session_id, title, tags_json, pinned, archived, note, updated_at FROM claude_session_meta;";

        var result = new Dictionary<string, ClaudeSessionMetaRecord>(StringComparer.OrdinalIgnoreCase);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var sessionId = reader.GetString(0);
            result[sessionId] = new ClaudeSessionMetaRecord
            {
                SessionId = sessionId,
                Title = reader.IsDBNull(1) ? null : reader.GetString(1),
                Tags = DeserializeList(reader.GetString(2)),
                Pinned = reader.GetInt32(3) != 0,
                Archived = reader.GetInt32(4) != 0,
                Note = reader.IsDBNull(5) ? null : reader.GetString(5),
                UpdatedAt = DateTimeOffset.TryParse(reader.GetString(6), out var updated)
                    ? updated
                    : DateTimeOffset.MinValue
            };
        }

        return result;
    }

    public IReadOnlyDictionary<string, ClaudeSessionInfo> LoadAll()
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT file_path, session_id, working_directory, first_prompt, last_prompt, started_at,
                   last_activity_at, message_count, user_message_count, git_branch, claude_version,
                   file_size, file_write_time, parse_failed, search_text
            FROM claude_session_index;
            """;

        var result = new Dictionary<string, ClaudeSessionInfo>(StringComparer.OrdinalIgnoreCase);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var filePath = reader.GetString(0);
            result[filePath] = new ClaudeSessionInfo
            {
                FilePath = filePath,
                SessionId = reader.GetString(1),
                WorkingDirectory = reader.IsDBNull(2) ? null : reader.GetString(2),
                FirstPrompt = reader.IsDBNull(3) ? null : reader.GetString(3),
                LastPrompt = reader.IsDBNull(4) ? null : reader.GetString(4),
                StartedAt = ReadDate(reader, 5),
                LastActivityAt = ReadDate(reader, 6),
                MessageCount = reader.GetInt32(7),
                UserMessageCount = reader.GetInt32(8),
                GitBranch = reader.IsDBNull(9) ? null : reader.GetString(9),
                ClaudeVersion = reader.IsDBNull(10) ? null : reader.GetString(10),
                FileSizeBytes = reader.GetInt64(11),
                FileWriteTimeUtc = ReadDate(reader, 12) ?? default,
                ParseFailed = reader.GetInt32(13) != 0,
                SearchText = reader.GetString(14)
            };
        }

        return result;
    }

    public void Save(ClaudeSessionInfo info)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO claude_session_index (
                file_path, session_id, working_directory, first_prompt, last_prompt, started_at,
                last_activity_at, message_count, user_message_count, git_branch, claude_version,
                file_size, file_write_time, parse_failed, search_text)
            VALUES ($path, $session, $cwd, $first, $last, $started, $activity, $messages, $userMessages,
                    $branch, $version, $size, $written, $failed, $search)
            ON CONFLICT(file_path) DO UPDATE SET
                session_id = $session, working_directory = $cwd, first_prompt = $first,
                last_prompt = $last, started_at = $started, last_activity_at = $activity,
                message_count = $messages, user_message_count = $userMessages, git_branch = $branch,
                claude_version = $version, file_size = $size, file_write_time = $written,
                parse_failed = $failed, search_text = $search;
            """;

        command.Parameters.AddWithValue("$path", info.FilePath);
        command.Parameters.AddWithValue("$session", info.SessionId);
        command.Parameters.AddWithValue("$cwd", (object?)info.WorkingDirectory ?? DBNull.Value);
        command.Parameters.AddWithValue("$first", (object?)info.FirstPrompt ?? DBNull.Value);
        command.Parameters.AddWithValue("$last", (object?)info.LastPrompt ?? DBNull.Value);
        command.Parameters.AddWithValue("$started", (object?)info.StartedAt?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$activity", (object?)info.LastActivityAt?.ToString("O") ?? DBNull.Value);
        command.Parameters.AddWithValue("$messages", info.MessageCount);
        command.Parameters.AddWithValue("$userMessages", info.UserMessageCount);
        command.Parameters.AddWithValue("$branch", (object?)info.GitBranch ?? DBNull.Value);
        command.Parameters.AddWithValue("$version", (object?)info.ClaudeVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$size", info.FileSizeBytes);
        command.Parameters.AddWithValue("$written", info.FileWriteTimeUtc.ToString("O"));
        command.Parameters.AddWithValue("$failed", info.ParseFailed ? 1 : 0);
        command.Parameters.AddWithValue("$search", info.SearchText);
        command.ExecuteNonQuery();
    }

    public void Remove(IEnumerable<string> filePaths)
    {
        using var transaction = _connection.BeginTransaction();
        foreach (var path in filePaths)
        {
            using var command = _connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM claude_session_index WHERE file_path = $path;";
            command.Parameters.AddWithValue("$path", path);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static DateTimeOffset? ReadDate(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) || !DateTimeOffset.TryParse(reader.GetString(ordinal), out var value)
            ? null
            : value;

    private static string SerializeList(IReadOnlyList<string> values) =>
        JsonSerializer.Serialize(values.ToList(), AppSettingsJsonContext.Default.ListString);

    private static IReadOnlyList<string> DeserializeList(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.ListString) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string SerializeDictionary(IReadOnlyDictionary<string, string> values) =>
        JsonSerializer.Serialize(
            values.ToDictionary(pair => pair.Key, pair => pair.Value),
            AppSettingsJsonContext.Default.DictionaryStringString);

    private static IReadOnlyDictionary<string, string> DeserializeDictionary(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.DictionaryStringString)
                   ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }
}
