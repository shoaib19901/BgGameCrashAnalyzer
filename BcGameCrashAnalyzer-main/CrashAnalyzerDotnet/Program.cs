// ====== Models ======

public class LogEntry
{
    public DateTime Timestamp { get; set; }
    public double Value { get; set; }
    public string Tag { get; set; } = "normal";
}

// ====== Live Log Writer ======

public class LogWriter
{
    private readonly string _path;

    public LogWriter(string path)
    {
        _path = path;
    }

    public void Write(LogEntry entry)
    {
        var line = $"{entry.Timestamp:yyyy-MM-dd HH:mm:ss} | value={entry.Value:F2} | tag={entry.Tag}";
        File.AppendAllText(_path, line + Environment.NewLine);
    }
}

// ====== Rolling Memory Engine ======

public class MemoryBuffer
{
    private readonly int _capacity;
    private readonly Queue<LogEntry> _buffer = new();

    public MemoryBuffer(int capacity)
    {
        _capacity = capacity;
    }

    public void Add(LogEntry entry)
    {
        _buffer.Enqueue(entry);
        while (_buffer.Count > _capacity)
            _buffer.Dequeue();
    }

    public IReadOnlyList<LogEntry> Snapshot()
    {
        return _buffer.ToList();
    }

    public int Count => _buffer.Count;
}

// ====== Behavioral Pattern Detector ======

public class PatternDetector
{
    private readonly int _minPointsForTrend;
    private readonly int _streakWindow;
    private readonly double _trendThreshold;
    private readonly double _anomalyThreshold;

    private string? _lastTrend = null;

    public PatternDetector(
        int minPointsForTrend = 20,
        int streakWindow = 10,
        double trendThreshold = 0.02,
        double anomalyThreshold = 0.5)
    {
        _minPointsForTrend = minPointsForTrend;
        _streakWindow = streakWindow;
        _trendThreshold = trendThreshold;
        _anomalyThreshold = anomalyThreshold;
    }

    public IEnumerable<string> Analyze(IReadOnlyList<LogEntry> data)
    {
        var signals = new List<string>();
        if (data.Count < _minPointsForTrend)
            return signals;

        // 1) Trend detection (simple slope over window)
        var values = data.Select(d => d.Value).ToArray();
        var n = values.Length;
        var first = values[0];
        var last = values[^1];
        var change = last - first;
        var relChange = change / Math.Max(Math.Abs(first), 1e-6);

        string? trend = null;
        if (relChange > _trendThreshold)
            trend = "uptrend";
        else if (relChange < -_trendThreshold)
            trend = "downtrend";
        else
            trend = "flat";

        if (_lastTrend == null)
        {
            _lastTrend = trend;
            signals.Add($"[Analyzer] Initial trend: {trend}");
        }
        else
        {
            if (trend != _lastTrend)
            {
                signals.Add($"[Analyzer] Trend reversal: {_lastTrend} → {trend}");
                _lastTrend = trend;
            }
            else
            {
                if (trend == "uptrend")
                    signals.Add("[Analyzer] Uptrend continuing");
                else if (trend == "downtrend")
                    signals.Add("[Analyzer] Downtrend continuing");
                else
                    signals.Add("[Analyzer] Flat / sideways behavior");
            }
        }

        // 2) Momentum (is change accelerating?)
        if (n >= _minPointsForTrend * 2)
        {
            var mid = n / 2;
            var firstHalfChange = values[mid - 1] - values[0];
            var secondHalfChange = values[^1] - values[mid];

            var firstRel = firstHalfChange / Math.Max(Math.Abs(values[0]), 1e-6);
            var secondRel = secondHalfChange / Math.Max(Math.Abs(values[mid]), 1e-6);

            if (Math.Abs(secondRel) > Math.Abs(firstRel) * 1.5)
                signals.Add("[Analyzer] Momentum strengthening");
            else if (Math.Abs(secondRel) < Math.Abs(firstRel) * 0.5)
                signals.Add("[Analyzer] Momentum weakening");
        }

        // 3) Streak detection (recent similar direction)
        if (n >= _streakWindow + 1)
        {
            int upMoves = 0;
            int downMoves = 0;
            for (int i = n - _streakWindow; i < n - 1; i++)
            {
                var diff = values[i + 1] - values[i];
                if (diff > 0) upMoves++;
                else if (diff < 0) downMoves++;
            }

            if (upMoves >= _streakWindow * 0.8)
                signals.Add("[Analyzer] Upward streak forming");
            else if (downMoves >= _streakWindow * 0.8)
                signals.Add("[Analyzer] Downward streak forming");
        }

        // 4) Anomaly detection (last point vs recent average)
        var recentWindow = Math.Min(30, n);
        var recent = values[^recentWindow..];
        var avg = recent.Average();
        var lastVal = values[^1];
        var diffLast = lastVal - avg;

        if (Math.Abs(diffLast) > _anomalyThreshold * Math.Max(1.0, Math.Abs(avg)))
        {
            var direction = diffLast > 0 ? "spike" : "drop";
            signals.Add($"[Analyzer] Anomaly detected: {direction} (last={lastVal:F2}, avg={avg:F2})");
        }

        return signals;
    }
}

// ====== Value Generator (internal behavior) ======

public class ValueGenerator
{
    private readonly Random _rng = new();
    private double _current = 1.0;
    private double _drift = 0.0;

    public double Next()
    {
        // Slowly changing drift to create cycles
        _drift += (_rng.NextDouble() - 0.5) * 0.02;
        _drift = Math.Clamp(_drift, -0.1, 0.1);

        // Random noise + drift
        var noise = (_rng.NextDouble() - 0.5) * 0.3;
        _current += noise + _drift;

        // Keep value in a reasonable range
        if (_current < 0.1) _current = 0.1;
        if (_current > 10.0) _current = 10.0;

        return _current;
    }
}

// ====== Live Monitor / Orchestrator ======

public class LiveBot
{
    private readonly LogWriter _writer;
    private readonly MemoryBuffer _memory;
    private readonly PatternDetector _detector;
    private readonly ValueGenerator _generator;
    private readonly TimeSpan _tickInterval;

    public LiveBot(
        string logPath,
        int memorySize = 100_000,
        int tickMs = 200)
    {
        _writer = new LogWriter(logPath);
        _memory = new MemoryBuffer(memorySize);
        _detector = new PatternDetector();
        _generator = new ValueGenerator();
        _tickInterval = TimeSpan.FromMilliseconds(tickMs);
    }

    public void Run()
    {
        Console.WriteLine("Intelligent Live Bot started. Press Ctrl+C to stop.");

        while (true)
        {
            var value = _generator.Next();
            var entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Value = value,
                Tag = "normal"
            };

            // Write to log file (silent)
            _writer.Write(entry);

            // Update memory
            _memory.Add(entry);

            // Analyze behavior
            var snapshot = _memory.Snapshot();
            var signals = _detector.Analyze(snapshot);

            foreach (var signal in signals)
            {
                Console.WriteLine($"{DateTime.Now:HH:mm:ss} {signal}");
            }

            Thread.Sleep(_tickInterval);
        }
    }
}

// ====== Program Entry ======

public class Program
{
    public static void Main(string[] args)
    {
        var logPath = "livebot_log.txt";
        var bot = new LiveBot(logPath, memorySize: 10_000, tickMs: 200);
        bot.Run();
    }
}
