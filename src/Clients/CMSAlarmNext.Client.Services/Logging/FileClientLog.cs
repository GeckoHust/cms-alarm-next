using System.Diagnostics;
using CMSAlarmNext.Client.Presentation.Contracts;
namespace CMSAlarmNext.Client.Services.Logging;

public sealed class FileClientLog(string directory) : IClientLog
{
    private readonly object _gate = new();
    public void Error(string operation, Exception exception)
    {
        // Chỉ ghi ngữ cảnh và loại lỗi; không ghi payload đăng nhập hay bí mật.
        var line = $"{DateTimeOffset.UtcNow:O} {operation}: {exception.GetType().Name}{Environment.NewLine}";
        lock (_gate)
        {
            try { Directory.CreateDirectory(directory); File.AppendAllText(Path.Combine(directory, "client-v2-errors.log"), line); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Trace.TraceError("Không ghi được log Client V2: {0}", e.GetType().Name); }
        }
    }
}
