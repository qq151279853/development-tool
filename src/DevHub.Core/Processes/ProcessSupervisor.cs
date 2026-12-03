using System.Collections.Concurrent;

namespace DevHub.Core.Processes;

public sealed class ProcessSupervisor : IAsyncDisposable
{
    private static readonly TimeSpan DefaultGracePeriod = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<Guid, ManagedProcess> _running = new();

    public event EventHandler<ManagedProcess>? Started;

    public event EventHandler<ManagedProcess>? Stopped;

    public IReadOnlyList<(Guid Id, ManagedProcess Process)> Running =>
        _running.Select(pair => (pair.Key, pair.Value)).ToList();

    public (Guid Id, ManagedProcess Process) Start(
        LaunchProfile profile,
        IReadOnlyDictionary<string, string?>? extraEnvironment = null)
    {
        var managed = ManagedProcess.Start(profile, extraEnvironment);
        var id = Guid.NewGuid();
        _running[id] = managed;

        managed.Exited += (_, _) =>
        {
            if (_running.TryRemove(id, out var finished))
            {
                Stopped?.Invoke(this, finished);
            }
        };

        Started?.Invoke(this, managed);
        return (id, managed);
    }

    public async Task<bool> StopAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!_running.TryGetValue(id, out var managed))
        {
            return false;
        }

        var stopped = await managed.StopAsync(DefaultGracePeriod, cancellationToken).ConfigureAwait(false);
        if (stopped && _running.TryRemove(id, out var removed))
        {
            Stopped?.Invoke(this, removed);
            removed.Dispose();
        }

        return stopped;
    }

    public async Task<(Guid Id, ManagedProcess Process)?> RestartAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (!_running.TryGetValue(id, out var managed))
        {
            return null;
        }

        var profile = managed.Profile;
        await StopAsync(id, cancellationToken).ConfigureAwait(false);
        return Start(profile);
    }

    public async Task StopAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var id in _running.Keys.ToList())
        {
            await StopAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAllAsync().ConfigureAwait(false);
        foreach (var managed in _running.Values)
        {
            managed.Dispose();
        }

        _running.Clear();
    }
}
