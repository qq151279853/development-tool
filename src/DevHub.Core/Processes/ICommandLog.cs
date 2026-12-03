namespace DevHub.Core.Processes;

public interface ICommandLog
{
    void Record(ProcessExecutionRecord record);
}

public sealed class NullCommandLog : ICommandLog
{
    public static readonly NullCommandLog Instance = new();

    public void Record(ProcessExecutionRecord record)
    {
    }
}

public sealed class RingBufferCommandLog : ICommandLog
{
    private readonly Lock _gate = new();
    private readonly Queue<ProcessExecutionRecord> _records = new();
    private readonly int _capacity;

    public RingBufferCommandLog(int capacity = 500) => _capacity = capacity;

    public event EventHandler<ProcessExecutionRecord>? RecordAdded;

    public void Record(ProcessExecutionRecord record)
    {
        lock (_gate)
        {
            _records.Enqueue(record);
            while (_records.Count > _capacity)
            {
                _records.Dequeue();
            }
        }

        RecordAdded?.Invoke(this, record);
    }

    public IReadOnlyList<ProcessExecutionRecord> Snapshot()
    {
        lock (_gate)
        {
            return _records.ToArray();
        }
    }
}
