using DevHub.Data;

namespace DevHub.App.Services;

public static class CrashLog
{
    private static readonly Lock Gate = new();

    public static string FilePath => Path.Combine(AppPaths.LogDirectory, "devhub.log");

    public static void Install()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Write("UnhandledException", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Write("UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
    }

    public static void Write(string source, Exception? exception)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            var text = $"""

                ===== {DateTimeOffset.Now:O} [{source}] =====
                {exception?.ToString() ?? "(no exception object)"}
                """;

            lock (Gate)
            {
                File.AppendAllText(FilePath, text);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
