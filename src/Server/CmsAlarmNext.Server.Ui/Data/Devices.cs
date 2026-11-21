namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>Trạng thái kết nối thiết bị hiển thị trên danh sách. <see cref="Unknown"/> không bao giờ được coi là "mất kết nối".</summary>
public enum DeviceConnectionState
{
    Unknown,
    Connected,
    Disconnected,
    Disabled,
}

public enum ChannelKind
{
    DigitalInput,
    DigitalOutput,
}

/// <summary>Kiểu tiếp điểm: thường mở (NO) / thường đóng (NC).</summary>
public enum ContactType
{
    NormallyOpen,
    NormallyClosed,
}

/// <summary>Hồ sơ thiết bị: số kênh vào / ra tự sinh theo hồ sơ (kế hoạch mục 5.1), cổng mặc định.</summary>
public sealed record DeviceProfile(string Id, string DisplayName, int DefaultPort, int DigitalInputs, int DigitalOutputs);

/// <summary>Phần cấu hình người dùng nhập cho một thiết bị (không có trạng thái sống). Bỏ Line: thiết bị tự mang địa chỉ.</summary>
public sealed record DeviceDraft(
    string Code,
    string Name,
    string ProfileId,
    string Host,
    int Port,
    int UnitId,
    string Site,
    string Area,
    bool Enabled,
    int PollIntervalMs,
    string Note);

/// <summary>
/// Thiết bị trong danh mục. <paramref name="Revision"/> tăng mỗi lần sửa — lưu kèm số này để phát hiện nơi khác (WPF, API) đã sửa trước.
/// <paramref name="Deleted"/>: xoá mềm (ẩn, giữ lịch sử, khôi phục được — Q-UI2).
/// </summary>
public sealed record DeviceRecord(
    Guid Id,
    long Revision,
    DeviceDraft Settings,
    bool Deleted,
    DeviceConnectionState State,
    DateTimeOffset? LastReadAt);

/// <summary>Kênh vào / ra của thiết bị. <paramref name="Value"/> null = chưa rõ (chưa đọc được). <paramref name="Index"/> bắt đầu từ 1.</summary>
public sealed record ChannelRecord(
    Guid DeviceId,
    ChannelKind Kind,
    int Index,
    string Name,
    ContactType Contact,
    string Zone,
    bool? Value,
    DateTimeOffset? ChangedAt);

/// <summary>Mã lỗi kiểm tra — giao diện đổi sang chữ "DeviceIssue_&lt;mã&gt;". Luật nằm ở nơi cài đặt <see cref="IDeviceCatalog"/>.</summary>
public enum DeviceIssue
{
    CodeRequired,
    CodeDuplicate,
    CodeOfDeletedDevice,
    NameRequired,
    ProfileUnknown,
    HostInvalid,
    PortInvalid,
    UnitInvalid,
    PollIntervalInvalid,
    AddressDuplicate,
    NotFound,
    ModifiedElsewhere,
    DuplicateInFile,
    ChannelDeviceUnknown,
    ChannelInvalid,
    ValueInvalid,
    TooManyRows,

    /// <summary>Nguồn dữ liệu chỉ đọc (bản sao CSDL CMS cũ) — không cho thêm / sửa / xoá.</summary>
    ReadOnlySource,
}

/// <summary>Trường cấu hình thiết bị / kênh — dùng để báo trường nào lỗi / đổi (chữ "Field_&lt;tên&gt;").</summary>
public enum DeviceField
{
    Code,
    Name,
    Profile,
    Host,
    Port,
    UnitId,
    Site,
    Area,
    Enabled,
    PollInterval,
    Note,
    Device,
    ChannelKind,
    ChannelIndex,
    Contact,
    Zone,
}

public sealed record DeviceProblem(DeviceIssue Issue, DeviceField? Field = null);

/// <summary>Kết quả thao tác ghi: thành công hoặc danh sách lỗi theo vị trí (chỉ số trong danh sách gửi lên). Lỗi ⇒ không lưu gì.</summary>
public sealed record DeviceWriteResult(bool Succeeded, IReadOnlyList<Guid> Ids, IReadOnlyList<(int Position, DeviceProblem Problem)> Problems)
{
    public static DeviceWriteResult Success(IReadOnlyList<Guid> ids) => new(true, ids, []);

    public static DeviceWriteResult Failure(IReadOnlyList<(int Position, DeviceProblem Problem)> problems) => new(false, [], problems);
}

/// <summary>Sửa hàng loạt: trường null = giữ nguyên.</summary>
public sealed record DevicePatch(string? Site = null, string? Area = null, int? PollIntervalMs = null, bool? Enabled = null);

/// <summary>Ảnh hưởng khi xoá (kế hoạch mục 5.2) — hiện trong hộp xác nhận.</summary>
public sealed record DeleteImpact(int Devices, int ChannelsWithZone, int Rules, int MapItems);

/// <summary>Sửa kênh: trường null = giữ nguyên.</summary>
public sealed record ChannelUpdate(Guid DeviceId, ChannelKind Kind, int Index, string? Name, ContactType? Contact, string? Zone);

public enum ConnectionTestOutcome
{
    Succeeded,
    Failed,

    /// <summary>Không xác định được (hết giờ, lỗi giữa chừng) — không phải "thất bại".</summary>
    Unknown,
}

public sealed record ConnectionTestResult(ConnectionTestOutcome Outcome, string Detail);

/// <summary>
/// Dòng thiết bị đọc từ tệp nhập. Trường null = tệp không có cột đó → thiết bị cũ giữ nguyên, thiết bị mới lấy mặc định.
/// <paramref name="Problems"/>: lỗi đọc giá trị (vd cổng không phải số).
/// </summary>
public sealed record DeviceImportRow(
    int Row,
    string Code,
    string? Name,
    string? ProfileId,
    string? Host,
    int? Port,
    int? UnitId,
    string? Site,
    string? Area,
    bool? Enabled,
    int? PollIntervalMs,
    string? Note,
    IReadOnlyList<DeviceProblem> Problems);

/// <summary>Dòng kênh đọc từ tệp nhập (kênh tự sinh theo hồ sơ → chỉ cập nhật tên, NO / NC, vùng).</summary>
public sealed record ChannelImportRow(
    int Row,
    string DeviceCode,
    ChannelKind Kind,
    int Index,
    string? Name,
    ContactType? Contact,
    string? Zone,
    IReadOnlyList<DeviceProblem> Problems);

public sealed record DeviceImportSet(IReadOnlyList<DeviceImportRow> Devices, IReadOnlyList<ChannelImportRow> Channels);

public enum ImportAction
{
    Create,
    Update,
    Unchanged,
    Error,
}

public enum ImportSheet
{
    Devices,
    Channels,
}

public sealed record ImportPreviewRow(
    ImportSheet Sheet,
    int Row,
    string Key,
    ImportAction Action,
    IReadOnlyList<DeviceField> ChangedFields,
    IReadOnlyList<DeviceProblem> Problems);

public sealed record ImportPreview(IReadOnlyList<ImportPreviewRow> Rows)
{
    /// <summary>Còn dòng lỗi thì không cho áp dụng (áp dụng nguyên khối).</summary>
    public bool CanApply => Rows.Count > 0 && Rows.All(r => r.Action != ImportAction.Error);

    public int Count(ImportAction action) => Rows.Count(r => r.Action == action);
}

/// <summary>
/// Danh mục thiết bị cho trang Thiết bị (kế hoạch mục 5). Đọc: giao diện hỏi số phiên bản mỗi giây trên luồng giao diện → phải trả ngay
/// từ bộ nhớ. Ghi: luật (mã trùng, địa chỉ trùng, IP / cổng hợp lệ…) và nhật ký thao tác nằm ở nơi cài đặt (bản thật: UseCase dùng chung
/// WPF / API). Mọi thao tác ghi nhận người thực hiện; null ⇒ từ chối.
/// </summary>
public interface IDeviceCatalog
{
    IReadOnlyList<DeviceProfile> Profiles { get; }

    /// <summary>Tăng khi danh sách / cấu hình thiết bị hoặc kênh đổi.</summary>
    long ConfigurationVersion { get; }

    /// <summary>Tăng khi trạng thái sống đổi (kết nối, giá trị kênh, lần đọc cuối).</summary>
    long LiveVersion { get; }

    /// <summary>Mọi thiết bị, kể cả đã xoá mềm.</summary>
    IReadOnlyList<DeviceRecord> GetDevices();

    IReadOnlyList<ChannelRecord> GetChannels();

    /// <summary>Địa điểm, khu vực có sẵn để chọn (danh mục đầy đủ ở trang Hệ thống — GD-03).</summary>
    IReadOnlyList<string> GetSites();

    IReadOnlyList<string> GetAreas();

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa một thiết bị. Sửa phải kèm <paramref name="expectedRevision"/>.</summary>
    Task<DeviceWriteResult> SaveAsync(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Thêm nhiều thiết bị, nguyên khối: một dòng lỗi ⇒ không thêm gì.</summary>
    Task<DeviceWriteResult> CreateManyAsync(IReadOnlyList<DeviceDraft> drafts, AdminUser actor, CancellationToken cancellationToken);

    Task<DeviceWriteResult> UpdateManyAsync(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor, CancellationToken cancellationToken);

    DeleteImpact PreviewDelete(IReadOnlyList<Guid> ids);

    Task<DeviceWriteResult> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Khôi phục thiết bị đã xoá; lỗi nếu mã / địa chỉ nay đã có thiết bị khác dùng.</summary>
    Task<DeviceWriteResult> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    Task<DeviceWriteResult> UpdateChannelsAsync(IReadOnlyList<ChannelUpdate> updates, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xem trước nhập tệp — khớp dòng theo mã thiết bị (Q-UI1). Không ghi gì.</summary>
    ImportPreview PreviewImport(DeviceImportSet set);

    /// <summary>Áp dụng nhập: kiểm lại toàn bộ rồi lưu nguyên khối (lỗi ⇒ không lưu gì). Không xoá thiết bị không có trong tệp.</summary>
    Task<DeviceWriteResult> ApplyImportAsync(DeviceImportSet set, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Kiểm tra kết nối — chỉ đọc, không ghi / điều khiển thiết bị.</summary>
    Task<ConnectionTestResult> TestConnectionAsync(DeviceDraft draft, CancellationToken cancellationToken);
}
