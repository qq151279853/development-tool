using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using DevHub.App.Services;
using DevHub.App.ViewModels;
using DevHub.App.Views;
using DevHub.Data;

namespace DevHub.App;

public sealed partial class App : Application
{
    private AppServices? _services;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _services = AppServices.Create();
            ApplyTheme(_services.Settings.Theme);

            var window = new MainWindow();
            var viewModel = new MainWindowViewModel(_services, window.PickFolderAsync);
            viewModel.ThemeChanged += (_, _) => ApplyTheme(_services.Settings.Theme);
            window.DataContext = viewModel;

            desktop.MainWindow = window;
            desktop.ShutdownRequested += OnShutdownRequested;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ApplyTheme(AppTheme theme) =>
        RequestedThemeVariant = theme switch
        {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (_services is null)
        {
            return;
        }

        _services.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _services = null;
    }
}
