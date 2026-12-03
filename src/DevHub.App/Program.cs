using Avalonia;
using DevHub.App.Services;

namespace DevHub.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        CrashLog.Install();
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            CrashLog.Write("Startup", ex);
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
