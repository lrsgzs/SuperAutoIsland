namespace SuperAutoIsland.Services.Mcp;

/// <summary>
///     一条脚本日志。
/// </summary>
/// <param name="Level">级别（INFO/WARN/ERROR/DEBUG）</param>
/// <param name="Message">内容</param>
/// <param name="AtMs">相对本次运行开始的毫秒数</param>
public sealed record RunLogEntry(string Level, string Message, long AtMs);

/// <summary>
///     一次脚本运行的日志与状态，供 <c>sai_get_logs</c> 按页增量拉取。
/// </summary>
public sealed class ScriptRun(string runId, string tool)
{
    /// <summary>单次运行最多保留多少条日志，超出部分只计数（<see cref="DroppedLogs" />）。</summary>
    public const int MaxEntries = 20000;

    private readonly object _gate = new();
    private readonly List<RunLogEntry> _logs = [];
    private int _dropped;

    /// <summary>运行 id（返回给调用方，用于后续拉日志）。</summary>
    public string RunId { get; } = runId;

    /// <summary>发起这次运行的工具名。</summary>
    public string Tool { get; } = tool;

    /// <summary>运行状态：running / ok / timedOut / error。</summary>
    public string State { get; private set; } = "running";

    /// <summary>失败时的错误说明。</summary>
    public string? Error { get; private set; }

    /// <summary>运行耗时（毫秒）；未结束时为 0。</summary>
    public long ElapsedMs { get; private set; }

    /// <summary>因超过 <see cref="MaxEntries" /> 而丢弃的日志条数。</summary>
    public int DroppedLogs
    {
        get
        {
            lock (_gate) return _dropped;
        }
    }

    /// <summary>日志总数（含已丢弃的）。</summary>
    public int Total
    {
        get
        {
            lock (_gate) return _logs.Count + _dropped;
        }
    }

    /// <summary>追加一条日志。</summary>
    public void Add(string level, string message, long atMs)
    {
        lock (_gate)
        {
            if (_logs.Count < MaxEntries)
                _logs.Add(new RunLogEntry(level, message, atMs));
            else
                _dropped++;
        }
    }

    /// <summary>标记运行结束。</summary>
    public void Complete(string state, long elapsedMs, string? error = null)
    {
        lock (_gate)
        {
            State = state;
            ElapsedMs = elapsedMs;
            Error = error;
        }
    }

    /// <summary>
    ///     取一页日志。
    /// </summary>
    /// <param name="offset">起始下标（从 0 开始）</param>
    /// <param name="limit">最多取多少条</param>
    public (List<RunLogEntry> Page, int Total) Page(int offset, int limit)
    {
        lock (_gate)
        {
            var total = _logs.Count + _dropped;
            if (offset >= _logs.Count) return ([], total);

            var count = Math.Min(limit, _logs.Count - offset);
            return (_logs.GetRange(offset, count), total);
        }
    }
}

/// <summary>
///     最近若干次脚本运行的日志存储（进程内，仅保留最近的运行，避免长脚本把内存吃光）。
/// </summary>
public sealed class RunLogStore
{
    /// <summary>最多保留多少次运行的日志。</summary>
    public const int MaxRetainedRuns = 8;

    private readonly object _gate = new();
    private readonly Dictionary<string, ScriptRun> _runs = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();

    /// <summary>创建一次运行记录，并淘汰最老的记录。</summary>
    public ScriptRun Create(string tool)
    {
        var run = new ScriptRun(Guid.NewGuid().ToString("N")[..12], tool);

        lock (_gate)
        {
            while (_order.Count >= MaxRetainedRuns)
            {
                _runs.Remove(_order.Dequeue());
            }

            _runs[run.RunId] = run;
            _order.Enqueue(run.RunId);
        }

        return run;
    }

    /// <summary>按 id 取运行记录。</summary>
    public bool TryGet(string runId, out ScriptRun run)
    {
        lock (_gate) return _runs.TryGetValue(runId, out run!);
    }
}
