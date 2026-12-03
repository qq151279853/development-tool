using System.Diagnostics;
using System.Text;

namespace DevHub.Core.Processes;

public enum OutputChannel
{
    StandardOutput = 0,
    StandardError,
    System
}

public readonly record struct OutputLine(DateTimeOffset Timestamp, OutputChannel Channel, string Text);

public sealed class ManagedProcess : IDisposable
{
    private readonly Process _process;
    private readonly Queue<OutputLine> _buffer = new();
    private readonly Lock _gate = new();
    private readonly int _capacity;
    private bool _disposed;

    private ManagedProcess(Process process, LaunchProfile profile, int capacity)
    {
        _process = process;
        _capacity = capacity;
        Profile = profile;
        StartedAt = DateTimeOffset.Now;
    }

    public LaunchProfile Profile { get; }

    public DateTimeOffset StartedAt { get; }

    public int ProcessId { get; private set; }

    public bool HasExited
    {
        get
        {
            try
            {
                return _process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public int? ExitCode
    {
        get
        {
            try
            {
                return _process.HasExited ? _process.ExitCode : null;
            }
            catch (Exception ex) when (ex is InvalidOperationException or SystemException)
            {
                return null;
            }
        }
    }

    public long WorkingSetBytes
    {
        get
        {
            try
            {
                if (_process.HasExited)
                {
                    return 0;
                }

                _process.Refresh();
                return _process.WorkingSet64;
            }
            catch (Exception ex) when (ex is InvalidOperationException or SystemException)
            {
                return 0;
            }
        }
    }

    public event EventHandler<OutputLine>? OutputReceived;

    public event EventHandler<int?>? Exited;

    public static ManagedProcess Start(
        LaunchProfile profile,
        IReadOnlyDictionary<string, string?>? extraEnvironment = null,
        int outputCapacity = 5000)
    {
        var workingDirectory = profile.WorkingDirectory ?? Environment.CurrentDirectory;
        var startInfo = new ProcessStartInfo
        {
            FileName = profile.Command,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in profile.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var (key, value) in profile.Environment)
        {
            startInfo.Environment[key] = value;
        }

        if (extraEnvironment is not null)
        {
            foreach (var (key, value) in extraEnvironment)
            {
                if (value is null)
                {
                    startInfo.Environment.Remove(key);
                }
                else
                {
                    startInfo.Environment[key] = value;
                }
            }
        }

        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var managed = new ManagedProcess(process, profile, outputCapacity);

        process.OutputDataReceived += (_, args) => managed.Append(OutputChannel.StandardOutput, args.Data);
        process.ErrorDataReceived += (_, args) => managed.Append(OutputChannel.StandardError, args.Data);
        process.Exited += (_, _) =>
        {
            managed.Append(OutputChannel.System, $"进程已退出，退出码 {managed.ExitCode?.ToString() ?? "未知"}。");
            managed.Exited?.Invoke(managed, managed.ExitCode);
        };

        process.Start();
        managed.ProcessId = process.Id;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        managed.Append(OutputChannel.System, $"已启动 {profile.Command}（PID {process.Id}）。");

        return managed;
    }

    public IReadOnlyList<OutputLine> Snapshot()
    {
        lock (_gate)
        {
            return _buffer.ToArray();
        }
    }

    public async Task<bool> StopAsync(TimeSpan gracePeriod, CancellationToken cancellationToken = default)
    {
        if (HasExited)
        {
            return true;
        }

        try
        {
            if (_process.CloseMainWindow())
            {
                Append(OutputChannel.System, "已请求进程关闭，等待退出…");
                using var graceSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                graceSource.CancelAfter(gracePeriod);
                try
                {
                    await _process.WaitForExitAsync(graceSource.Token).ConfigureAwait(false);
                    return true;
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    Append(OutputChannel.System, "优雅退出超时，强制结束进程树。");
                }
            }

            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or SystemException)
        {
            Append(OutputChannel.System, $"结束进程失败：{ex.Message}");
            return false;
        }
    }

    private void Append(OutputChannel channel, string? text)
    {
        if (text is null)
        {
            return;
        }

        var line = new OutputLine(DateTimeOffset.Now, channel, text);
        lock (_gate)
        {
            _buffer.Enqueue(line);
            while (_buffer.Count > _capacity)
            {
                _buffer.Dequeue();
            }
        }

        OutputReceived?.Invoke(this, line);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _process.Dispose();
    }
}
