using System.Windows;
using System.Windows.Threading;
using CmsAlarmNext.Desktop.Presentation;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop.Services;

/// <summary>
/// Bắt lỗi chưa xử lý (S1.6): ghi log + thông báo song ngữ. Lỗi trên luồng UI được đánh dấu đã xử lý để app không tắt;
/// lỗi luồng nền (<see cref="AppDomain.UnhandledException"/>) không chặn được việc tiến trình dừng — chỉ ghi log.
/// </summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, ILocalizer localizer)
{
    private int _showing;

    public void Register(Application application)
    {
        ArgumentNullException.ThrowIfNull(application);
        application.DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        logger.LogError(e.Exception, "Lỗi chưa xử lý trên luồng giao diện");
        e.Handled = true;
        ShowError(e.Exception);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e) =>
        logger.LogCritical(e.ExceptionObject as Exception, "Lỗi chưa xử lý trên luồng nền, ứng dụng sẽ dừng: {Terminating}", e.IsTerminating);

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        logger.LogError(e.Exception, "Lỗi trong tác vụ nền không được quan sát");
        e.SetObserved();
    }

    private void ShowError(Exception exception)
    {
        // Lỗi lặp liên tục không mở chồng nhiều hộp thoại.
        if (Interlocked.Exchange(ref _showing, 1) == 1)
        {
            return;
        }

        try
        {
            MessageBox.Show(
                string.Format(System.Globalization.CultureInfo.CurrentCulture, localizer["Error_Unexpected_Message"], exception.Message),
                localizer["Error_Unexpected_Title"],
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        finally
        {
            Volatile.Write(ref _showing, 0);
        }
    }
}
