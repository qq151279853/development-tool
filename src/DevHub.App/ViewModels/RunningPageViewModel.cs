using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevHub.App.Services;
using DevHub.Core.Processes;

namespace DevHub.App.ViewModels;

public sealed partial class RunningProcessViewModel : ViewModelBase
{
    private readonly ManagedProcess _process;

    public RunningProcessViewModel(Guid id, ManagedProcess process)
    {
        Id = id;
        _process = process;

        foreach (var line in process.Snapshot())
        {
            Output.Add(line);
        }

        process.OutputReceived += OnOutputReceived;
        process.Exited += OnExited;
    }

    public Guid Id { get; }

    public ManagedProcess Process => _process;

    public ObservableCollection<OutputLine> Output { get; } = [];

    public string Name => _process.Profile.Name;

    public string Command => $"{_process.Profile.Command} {string.Join(' ', _process.Profile.Arguments)}".Trim();

    public int ProcessId => _process.ProcessId;

    public string StartedAtLabel => _process.StartedAt.ToString("HH:mm:ss");

    [ObservableProperty]
    private bool _hasExited;

    [ObservableProperty]
    private string _memoryLabel = "—";

    public void RefreshMetrics()
    {
        var bytes = _process.WorkingSetBytes;
        MemoryLabel = bytes == 0 ? "—" : $"{bytes / (1024.0 * 1024.0):F0} MB";
    }

    public void Detach()
    {
        _process.OutputReceived -= OnOutputReceived;
        _process.Exited -= OnExited;
    }

    private void OnOutputReceived(object? sender, OutputLine line) =>
        Dispatcher.UIThread.Post(() =>
        {
            Output.Add(line);
            while (Output.Count > 2000)
            {
                Output.RemoveAt(0);
            }
        });

    private void OnExited(object? sender, int? exitCode) =>
        Dispatcher.UIThread.Post(() => HasExited = true);
}

public sealed partial class RunningPageViewModel : ViewModelBase
{
    private readonly AppServices _services;
    private readonly IShell _shell;
    private readonly DispatcherTimer _metricsTimer;

    public RunningPageViewModel(AppServices services, IShell shell)
    {
        _services = services;
        _shell = shell;

        services.Supervisor.Started += OnStarted;
        services.Supervisor.Stopped += OnStopped;

        _metricsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _metricsTimer.Tick += (_, _) =>
        {
            foreach (var process in Processes)
            {
                process.RefreshMetrics();
            }
        };
        _metricsTimer.Start();
    }

    public ObservableCollection<RunningProcessViewModel> Processes { get; } = [];

    [ObservableProperty]
    private RunningProcessViewModel? _selectedProcess;

    public bool HasRunningProcesses => Processes.Any(process => !process.HasExited);

    [RelayCommand]
    private async Task StopAsync(RunningProcessViewModel? process)
    {
        if (process is null)
        {
            return;
        }

        var stopped = await _services.Supervisor.StopAsync(process.Id).ConfigureAwait(true);
        _shell.Notify(stopped ? $"已停止 {process.Name}" : $"停止 {process.Name} 失败", !stopped);
    }

    [RelayCommand]
    private async Task RestartAsync(RunningProcessViewModel? process)
    {
        if (process is null)
        {
            return;
        }

        var restarted = await _services.Supervisor.RestartAsync(process.Id).ConfigureAwait(true);
        _shell.Notify(restarted is null ? "重启失败" : $"已重启 {process.Name}", restarted is null);
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        await _services.Supervisor.StopAllAsync().ConfigureAwait(true);
        _shell.Notify("已停止所有进程。");
    }

    [RelayCommand]
    private void ClearExited()
    {
        foreach (var process in Processes.Where(item => item.HasExited).ToList())
        {
            process.Detach();
            Processes.Remove(process);
        }
    }

    private void OnStarted(object? sender, ManagedProcess process) =>
        Dispatcher.UIThread.Post(() =>
        {
            var entry = _services.Supervisor.Running.FirstOrDefault(item => ReferenceEquals(item.Process, process));
            if (entry.Process is null)
            {
                return;
            }

            var viewModel = new RunningProcessViewModel(entry.Id, process);
            Processes.Add(viewModel);
            SelectedProcess ??= viewModel;
            OnPropertyChanged(nameof(HasRunningProcesses));
        });

    private void OnStopped(object? sender, ManagedProcess process) =>
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var item in Processes.Where(entry => ReferenceEquals(entry.Process, process)))
            {
                item.HasExited = true;
            }

            OnPropertyChanged(nameof(HasRunningProcesses));
        });
}
