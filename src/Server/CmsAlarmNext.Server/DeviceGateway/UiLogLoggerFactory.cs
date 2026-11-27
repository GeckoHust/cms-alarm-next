using CmsAlarmNext.Server.Ui.Data;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Server.DeviceGateway;

/// <summary>
/// Chuyển log của Device Gateway (ILogger) vào trang Nhật ký của giao diện Server, nhóm <see cref="Category"/> (DG-02).
/// Mức thấp hơn <paramref name="minimumLevel"/> bị bỏ. Chưa có log tệp (Serilog — G1-A1).
/// </summary>
internal sealed class UiLogLoggerFactory(Action<UiLogLevel, string, string> write, LogLevel minimumLevel = LogLevel.Information) : ILoggerFactory
{
    public const string Category = "DeviceGateway";

    public ILogger CreateLogger(string categoryName) => new UiLogger(write, minimumLevel);

    public void AddProvider(ILoggerProvider provider)
    {
        // Không hỗ trợ thêm provider — log chỉ đi vào trang Nhật ký
    }

    public void Dispose()
    {
    }

    private sealed class UiLogger(Action<UiLogLevel, string, string> write, LogLevel minimumLevel) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            ArgumentNullException.ThrowIfNull(formatter);
            var message = formatter(state, exception);
            if (exception is not null)
            {
                message += $" — {exception.GetType().Name}: {exception.Message}";
            }

            write(Map(logLevel), Category, message);
        }

        private static UiLogLevel Map(LogLevel level) => level switch
        {
            LogLevel.Trace => UiLogLevel.Trace,
            LogLevel.Debug => UiLogLevel.Debug,
            LogLevel.Information => UiLogLevel.Information,
            LogLevel.Warning => UiLogLevel.Warning,
            LogLevel.Error => UiLogLevel.Error,
            _ => UiLogLevel.Critical,
        };
    }
}
