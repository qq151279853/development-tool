using System.Diagnostics;
using System.Text;

namespace DevHub.Core.Processes;

public sealed class ProcessRunner(ICommandLog? commandLog = null)
{
    private readonly ICommandLog _commandLog = commandLog ?? NullCommandLog.Instance;

    public async Task<ProcessExecutionRecord> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory ?? string.Empty,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var (key, value) in environment)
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

        var startedAt = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            var failure = new ProcessExecutionRecord
            {
                StartedAt = startedAt,
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                Duration = stopwatch.Elapsed,
                ExitCode = -1,
                StandardOutput = string.Empty,
                StandardError = ex.Message
            };
            _commandLog.Record(failure);
            return failure;
        }

        process.StandardInput.Close();

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

        using var timeoutSource = new CancellationTokenSource();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        if (timeout is { } limit)
        {
            timeoutSource.CancelAfter(limit);
        }

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or SystemException)
            {
            }

            if (!timedOut)
            {
                stopwatch.Stop();
                throw;
            }
        }

        stopwatch.Stop();

        var standardOutput = await SafeRead(stdoutTask).ConfigureAwait(false);
        var standardError = await SafeRead(stderrTask).ConfigureAwait(false);

        var record = new ProcessExecutionRecord
        {
            StartedAt = startedAt,
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            Duration = stopwatch.Elapsed,
            ExitCode = timedOut ? -1 : process.ExitCode,
            StandardOutput = standardOutput,
            StandardError = standardError,
            TimedOut = timedOut
        };

        _commandLog.Record(record);
        return record;

        static async Task<string> SafeRead(Task<string> task)
        {
            try
            {
                return await task.ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
                return string.Empty;
            }
        }
    }
}
