namespace MmsImage.Server;

/// <summary>
/// Lightweight file logger — writes INFO and ERROR lines to a .log file
/// alongside the server process (satisfies "logovanje na server strani" zahtev).
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _path;
    private readonly StreamWriter _writer;
    private readonly object _lock = new();

    public FileLoggerProvider(string path)
    {
        _path   = path;
        _writer = new StreamWriter(path, append: true, System.Text.Encoding.UTF8) { AutoFlush = true };
    }

    public ILogger CreateLogger(string categoryName) =>
        new FileLogger(categoryName, _writer, _lock);

    public void Dispose() => _writer.Dispose();

    private sealed class FileLogger : ILogger
    {
        private readonly string _category;
        private readonly StreamWriter _writer;
        private readonly object _lock;

        public FileLogger(string category, StreamWriter writer, object @lock)
        {
            _category = category; _writer = writer; _lock = @lock;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel level) =>
            level is LogLevel.Information or LogLevel.Warning or LogLevel.Error or LogLevel.Critical;

        public void Log<TState>(
            LogLevel level, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(level)) return;
            var line = $"{DateTimeOffset.Now:O} [{level,-11}] {_category}: {formatter(state, exception)}";
            if (exception is not null) line += $"\n  EXCEPTION: {exception}";
            lock (_lock) { try { _writer.WriteLine(line); } catch { /* never crash server */ } }
        }
    }
}
