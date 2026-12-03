using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Processes;

namespace DevHub.App.ViewModels;

public sealed partial class LogPageViewModel : ViewModelBase
{
    public LogPageViewModel(AppServices services)
    {
        foreach (var record in services.CommandLog.Snapshot())
        {
            Records.Insert(0, record);
        }

        services.CommandLog.RecordAdded += (_, record) => Dispatcher.UIThread.Post(() =>
        {
            Records.Insert(0, record);
            while (Records.Count > 500)
            {
                Records.RemoveAt(Records.Count - 1);
            }
        });
    }

    public ObservableCollection<ProcessExecutionRecord> Records { get; } = [];

    [ObservableProperty]
    private ProcessExecutionRecord? _selectedRecord;

    [RelayCommand]
    private void Clear()
    {
        Records.Clear();
        SelectedRecord = null;
    }
}
