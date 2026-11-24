using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.EventAlarm.Model;

/// <summary>Kênh vào / ra nhìn từ luật. <paramref name="SiteId"/> null = thiết bị chưa có site (nhóm ARM riêng, không phải "không rõ").</summary>
public sealed record PointInfo(string DeviceName, string ChannelName, Guid? SiteId, bool DeviceEnabled, bool DeviceDeleted);

public sealed record CameraInfo(string Name, bool Enabled, bool Deleted);

/// <summary>Người nhận nhìn từ luật — không mang số / email / Zalo ID.</summary>
public sealed record ContactInfo(string Name, bool Enabled, bool Deleted, bool HasPhone, bool HasEmail, bool HasZalo);

/// <summary>Cách tra các tham chiếu của luật. Trả ngay từ bộ nhớ.</summary>
public sealed record RuleReferences(
    Func<InputRef, Lookup<PointInfo>> Input,
    Func<OutputRef, Lookup<PointInfo>> Output,
    Func<Guid, Lookup<CameraInfo>> Camera,
    Func<Guid, Lookup<ContactInfo>> Contact);

/// <summary>Vì sao luật "Cần xem lại" (chữ "RuleWarning_&lt;mã&gt;").</summary>
public enum RuleWarningKind
{
    InputMissing,
    InputDeviceDeleted,
    InputDeviceDisabled,
    OutputMissing,
    OutputDeviceDeleted,
    OutputDeviceDisabled,
    CameraMissing,
    CameraDeleted,
    CameraDisabled,
    ContactMissing,
    ContactDeleted,
    ContactDisabled,

    /// <summary>Tích SMS nhưng người nhận không có số điện thoại.</summary>
    ContactNoPhone,
    ContactNoEmail,
    ContactNoZalo,
}

/// <param name="Subject">Tên thiết bị / kênh, camera hoặc người nhận; trống khi không còn.</param>
public sealed record RuleWarning(RuleWarningKind Kind, string Subject);

/// <param name="Complete">false = có tham chiếu chưa kiểm được (danh mục chưa nạp) — "chưa kiểm được", không phải "không có vấn đề".</param>
public sealed record RuleReview(IReadOnlyList<RuleWarning> Warnings, bool Complete)
{
    public bool NeedsReview => Warnings.Count > 0;
}

/// <summary>
/// "Cần xem lại" (kế hoạch luật cảnh báo mục 3.5): một cơ chế cho mọi tham chiếu hỏng, tính lại từ trạng thái hiện tại, không lưu. Luật không có hành động là hợp lệ.
/// </summary>
public static class RuleWarnings
{
    public static RuleReview Review(AlarmRuleDraft rule, RuleReferences references)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(references);
        var review = new Builder();
        review.Point(references.Input(rule.Input),
            RuleWarningKind.InputMissing, RuleWarningKind.InputDeviceDeleted, RuleWarningKind.InputDeviceDisabled);
        foreach (var output in rule.Actions.Outputs)
        {
            review.Point(references.Output(output),
                RuleWarningKind.OutputMissing, RuleWarningKind.OutputDeviceDeleted, RuleWarningKind.OutputDeviceDisabled);
        }

        foreach (var camera in rule.Actions.Cameras)
        {
            review.Camera(references.Camera(camera));
        }

        foreach (var recipient in rule.Actions.Recipients)
        {
            review.Contact(references.Contact(recipient.ContactId), recipient);
        }

        return new RuleReview(review.Warnings, review.Complete);
    }

    private sealed class Builder
    {
        public List<RuleWarning> Warnings { get; } = [];

        public bool Complete { get; private set; } = true;

        public void Point(Lookup<PointInfo> lookup, RuleWarningKind missing, RuleWarningKind deleted, RuleWarningKind disabled)
        {
            if (Take(lookup, missing) is { } point)
            {
                var subject = $"{point.DeviceName} / {point.ChannelName}";
                State(point.DeviceDeleted, point.DeviceEnabled, deleted, disabled, subject);
            }
        }

        public void Camera(Lookup<CameraInfo> lookup)
        {
            if (Take(lookup, RuleWarningKind.CameraMissing) is { } camera)
            {
                State(camera.Deleted, camera.Enabled, RuleWarningKind.CameraDeleted, RuleWarningKind.CameraDisabled, camera.Name);
            }
        }

        public void Contact(Lookup<ContactInfo> lookup, RuleRecipient recipient)
        {
            if (Take(lookup, RuleWarningKind.ContactMissing) is not { } contact)
            {
                return;
            }

            State(contact.Deleted, contact.Enabled, RuleWarningKind.ContactDeleted, RuleWarningKind.ContactDisabled, contact.Name);
            Add(recipient.Sms && !contact.HasPhone, RuleWarningKind.ContactNoPhone, contact.Name);
            Add(recipient.Email && !contact.HasEmail, RuleWarningKind.ContactNoEmail, contact.Name);
            Add(recipient.Zalo && !contact.HasZalo, RuleWarningKind.ContactNoZalo, contact.Name);
        }

        private T? Take<T>(Lookup<T> lookup, RuleWarningKind missing)
            where T : class
        {
            Complete &= lookup.State != LookupState.Unknown;
            Add(lookup.State == LookupState.Missing, missing, string.Empty);
            return lookup.Value;
        }

        // Đã xoá thì không báo thêm "đã tắt"
        private void State(bool isDeleted, bool isEnabled, RuleWarningKind deleted, RuleWarningKind disabled, string subject)
        {
            Add(isDeleted, deleted, subject);
            Add(!isDeleted && !isEnabled, disabled, subject);
        }

        private void Add(bool condition, RuleWarningKind kind, string subject)
        {
            if (condition)
            {
                Warnings.Add(new RuleWarning(kind, subject));
            }
        }
    }
}
