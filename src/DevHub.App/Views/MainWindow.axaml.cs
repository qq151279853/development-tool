using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DevHub.App.Services;
using DevHub.App.ViewModels;

namespace DevHub.App.Views;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title,
            AllowMultiple = false
        });

        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    protected override async void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (DataContext is not MainWindowViewModel viewModel)
        {
            return;
        }

        try
        {
            await viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            CrashLog.Write("InitializeAsync", ex);
            viewModel.Notify($"初始化失败：{ex.Message}，详情见 {CrashLog.FilePath}", isError: true);
        }
    }
}
