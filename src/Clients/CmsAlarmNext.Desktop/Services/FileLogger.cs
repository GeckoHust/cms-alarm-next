using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Ghi log ra tệp UTF-8 theo ngày: <c>desktop-yyyyMMdd.log</c>. Tối thiểu, không thêm gói. Ghi đồng bộ có khoá —
/// lượng log của client nhỏ; lỗi ghi tệp bị bỏ qua để log không làm hỏng app.
/// </summary>
public sealed class FileLoggerProvider(string directory, LogLevel minimumLevel) : ILoggerProvider
{
    private readonly Lock _lock = new();

    public string Directory { get; } = directory;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
    }

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var now = DateTime.Now;
        var line = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(" [").Append(level).Append("] ")
            .Append(category).Append(": ")
            .Append(message)
            .AppendLine();
        if (exception is not null)
        {
            line.AppendLine(exception.ToString());
        }

        lock (_lock)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                var path = Path.Combine(Directory, $"desktop-{now:yyyyMMdd}.log");
                File.AppendAllText(path, line.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (IOException)
            {
                // Không ghi được log (đĩa đầy, tệp bị khoá…) — không làm hỏng app.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= provider.MinimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }

    internal LogLevel MinimumLevel { get; } = minimumLevel;
}
