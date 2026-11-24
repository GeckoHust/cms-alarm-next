using System.Globalization;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ và màu hiển thị cho trang Camera.</summary>
internal static class CameraFormat
{
    public static string Type(CameraType type) => UiText.Get("CamType_" + type);

    public static string Field(CameraField field) => UiText.Get("CamField_" + field);

    public static string Issue(CameraIssue issue) => UiText.Get("CamIssue_" + issue);

    public static string Problem(CameraProblem problem) =>
        problem.Field is { } field ? $"{Field(field)}: {Issue(problem.Issue)}" : Issue(problem.Issue);

    public static string Problems(IEnumerable<CameraProblem> problems) => string.Join("; ", problems.Select(Problem));

    /// <summary>Lỗi ghi theo dòng: "vị trí: lỗi; lỗi".</summary>
    public static IEnumerable<string> ProblemLines(CameraWriteResult result, Func<int, string> describePosition) =>
        result.Problems.GroupBy(p => p.Position).Select(g =>
        {
            var position = describePosition(g.Key);
            var text = Problems(g.Select(p => p.Problem));
            return position.Length == 0 ? text : $"{position}: {text}";
        });

    public static string State(CameraConnectionState state) => UiText.Get("CamState_" + state);

    public static string Reason(CameraStatusReason reason) => reason == CameraStatusReason.None ? string.Empty : UiText.Get("CamReason_" + reason);

    /// <summary>Trạng thái kèm lý do: "Mất kết nối — camera từ chối tài khoản".</summary>
    public static string Status(Camera camera, CameraStatus status)
    {
        if (camera.Deleted)
        {
            return UiText.Get("DevState_Deleted");
        }

        var reason = Reason(status.Reason);
        return reason.Length == 0 ? State(status.State) : $"{State(status.State)} — {reason}";
    }

    public static Color StateColor(Camera camera, CameraStatus status) => camera.Deleted ? UiTheme.StatusOff : status.State switch
    {
        CameraConnectionState.Connected => UiTheme.StatusOk,
        CameraConnectionState.Disconnected => UiTheme.StatusAlarm,
        CameraConnectionState.Disabled or CameraConnectionState.DisabledOnVms => UiTheme.StatusOff,
        _ => UiTheme.StatusTrouble,
    };

    /// <summary>"H265 2560×1440"; thiếu phần nào bỏ phần đó.</summary>
    public static string Codec(string codec, int width, int height) =>
        width > 0 && height > 0 ? string.Create(CultureInfo.InvariantCulture, $"{codec} {width}×{height}").Trim() : codec;

    /// <summary>Cột "Máy chủ VMS / địa chỉ". Link tự nhập không có tài khoản (tài khoản ở ô riêng), vẫn che phòng khi dữ liệu cũ có.</summary>
    public static string Address(CameraDraft draft, IReadOnlyDictionary<Guid, VmsServer> servers) => draft.Connection switch
    {
        VmsProConnection vms => servers.TryGetValue(vms.ServerId, out var server) ? server.Settings.Name : UiText.Get("Cam_ServerMissing"),
        VendorConnection vendor => vendor.RtspPort == RtspUrls.DefaultPort
            ? vendor.Host
            : string.Create(CultureInfo.InvariantCulture, $"{vendor.Host}:{vendor.RtspPort}"),
        CustomRtspConnection custom => RtspUrls.Mask(custom.MainUrl),
        _ => string.Empty,
    };

    /// <summary>Cột Kênh: số kênh với camera theo hãng, tên kênh bên VMS (khi đã biết) với VMS Pro.</summary>
    public static string Channel(CameraDraft draft, CameraStatus status) => draft.Connection switch
    {
        VmsProConnection => status.ChannelName,
        VendorConnection vendor when draft.Type != CameraType.Uniview => vendor.Channel.ToString(CultureInfo.InvariantCulture),
        _ => string.Empty,
    };

    public static string ServerAddress(VmsServerDraft server) => string.Create(CultureInfo.InvariantCulture, $"{server.Host}:{server.ApiPort}");

    public static string ChannelState(VmsChannelState state) => UiText.Get("VmsState_" + state);

    public static string Availability(VmsChannelChoice choice) => choice.Availability switch
    {
        VmsChannelAvailability.SameIpAsDirect => UiText.Format("VmsChannel_SameIpAsDirect", choice.OtherCameraName),
        _ => UiText.Get("VmsChannel_" + choice.Availability),
    };

    /// <summary>Vì sao không lấy được danh sách kênh.</summary>
    public static string ChannelListProblem(VmsChannelList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        return UiText.Format("Vms_ListFailed", list.Problem is { } problem ? Problem(problem) : Reason(list.Error ?? CameraStatusReason.None));
    }

    public static string ServerTest(VmsServerTestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Problem is { } problem ? Problem(problem)
            : result.Error is { } error ? UiText.Format("Vms_TestFailed", Reason(error))
            : UiText.Format("Vms_TestOk", result.Channels);
    }

    /// <summary>Màu kết quả: được = xanh; thiếu thông tin = đỏ (sửa được ngay); không gọi được VMS = vàng (chưa rõ).</summary>
    public static Color ServerTestColor(VmsServerTestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Succeeded ? UiTheme.StatusOk
            : result.Problem is not null || result.Error == CameraStatusReason.VmsLoginRefused ? UiTheme.StatusAlarm
            : UiTheme.StatusTrouble;
    }

    public static string Test(CameraTestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var parts = new List<string>();
        if (result.Problem is { } problem)
        {
            parts.Add(Problem(problem));
        }

        if (result.Reason != CameraStatusReason.None)
        {
            parts.Add(Reason(result.Reason));
        }

        if (result.CoreFault is { } fault)
        {
            parts.Add(CoreFault(fault));
        }

        if (Codec(result.Codec, result.Width, result.Height) is { Length: > 0 } codec)
        {
            parts.Add(codec);
        }

        var outcome = UiText.Get("DevTest_" + result.Outcome);
        return parts.Count == 0 ? outcome : $"{outcome} — {string.Join("; ", parts)}";
    }

    public static Color TestColor(CameraTestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Outcome switch
        {
            ConnectionTestOutcome.Succeeded => UiTheme.StatusOk,
            ConnectionTestOutcome.Failed => UiTheme.StatusAlarm,
            _ => UiTheme.StatusTrouble,
        };
    }

    public static string CoreFault(VmsCoreFault fault) => UiText.Get("VmsCoreFault_" + fault);

    public static string CoreState(VmsCoreView core)
    {
        ArgumentNullException.ThrowIfNull(core);
        return core.Managed ? UiText.Get("VmsCoreState_" + core.Status.State) : UiText.Get("VmsCore_Sample");
    }

    public static Color CoreColor(VmsCoreView core)
    {
        ArgumentNullException.ThrowIfNull(core);
        return !core.Managed ? UiTheme.StatusOff : core.Status.State switch
        {
            VmsCoreState.Running => UiTheme.StatusOk,
            VmsCoreState.Failed => UiTheme.StatusAlarm,
            VmsCoreState.Starting => UiTheme.StatusTrouble,
            _ => UiTheme.StatusOff,
        };
    }
}
