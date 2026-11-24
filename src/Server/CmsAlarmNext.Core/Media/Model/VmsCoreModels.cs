using System.Globalization;

namespace CmsAlarmNext.Core.Media.Model;

public enum VmsCoreState
{
    /// <summary>Không cần chạy (chưa có camera trực tiếp nào đang bật).</summary>
    Stopped,
    Starting,
    Running,
    Failed,
}

/// <summary>Vì sao VMS Core không chạy được (chữ "VmsCoreFault_&lt;mã&gt;").</summary>
public enum VmsCoreFault
{
    /// <summary>Không có <c>VMSCoreServer.exe</c>.</summary>
    NotInstalled,

    /// <summary>Máy đang chạy VMS Pro hoặc một VMS Core khác — bản Core hiện tại chỉ cho một bản, và VMS Pro quản lý Core theo tên tiến trình.</summary>
    AnotherInstance,

    /// <summary>Một CMS Alarm Next Server khác trên máy này đang giữ VMS Core.</summary>
    OtherServer,

    /// <summary>Cổng RTSP đã cấu hình đang bị chương trình khác dùng.</summary>
    PortBusy,

    /// <summary>Tệp cấu hình cổng hỏng.</summary>
    ConfigInvalid,
    StartFailed,

    /// <summary>Tiến trình thoát ngay sau khi chạy.</summary>
    ExitedEarly,

    /// <summary>Tiến trình chạy nhưng API không trả lời.</summary>
    NoAnswer,
}

/// <param name="Session">Tăng mỗi lần Core khởi chạy thành công — Core không giữ luồng qua lần khởi động lại.</param>
public sealed record VmsCoreStatus(VmsCoreState State, VmsCoreFault? Fault, int RtspPort, long Session, string? Detail)
{
    public static VmsCoreStatus Stopped { get; } = new(VmsCoreState.Stopped, null, 0, 0, null);
}

/// <summary>Một luồng Core đang có hình (<c>getMediaList</c>).</summary>
public sealed record VmsCoreStream(string Name, string Codec, int Width, int Height, bool HasVideo);

/// <summary>Tên luồng trên Core: <c>cms/cam{guid}</c> và <c>cms/cam{guid}_sub</c>.</summary>
public static class CoreStreamName
{
    public const string App = "cms";

    private const string Prefix = "cam";
    private const string SubSuffix = "_sub";

    public static string Of(Guid cameraId, bool sub = false) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{cameraId:D}{(sub ? SubSuffix : string.Empty)}");

    /// <summary>Luồng tạm cho nút Kiểm tra kết nối — không trùng camera nào nên hook từ chối mọi người xem.</summary>
    public static string ForTest(Guid testId) => string.Create(CultureInfo.InvariantCulture, $"test{testId:N}");

    public static bool TryParse(string? stream, out Guid cameraId)
    {
        cameraId = Guid.Empty;
        if (stream is null || !stream.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var id = stream.AsSpan(Prefix.Length);
        if (id.EndsWith(SubSuffix, StringComparison.Ordinal))
        {
            id = id[..^SubSuffix.Length];
        }

        return Guid.TryParseExact(id, "D", out cameraId);
    }
}
