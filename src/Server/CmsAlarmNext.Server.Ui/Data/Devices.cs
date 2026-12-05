using System.Globalization;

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

/// <summary>
/// Mã hiệu thiết bị (vd ADAM-6060): dải số kênh vào / ra (kế hoạch mục 5.1), cổng mặc định. <paramref name="Category"/> = chủng loại
/// (GD-02e — "Loại thiết bị" của Line ở CMS cũ, vd ADAM60XX): mỗi mã hiệu thuộc đúng một chủng loại, nên chủng loại suy ra từ mã hiệu, không lưu riêng.
/// </summary>
public sealed record DeviceProfile(string Id, string DisplayName, string Category, int DefaultPort, int DigitalInputs, int DigitalOutputs);

/// <summary>
/// Site — danh mục nhóm thiết bị một cấp (GD-02f, thay hai ô chữ Địa điểm / Khu vực). Tên duy nhất không phân biệt hoa / thường.
/// Sau sẽ mở rộng thành cây nhiều cấp kiểu VMS (bảng CSDL có sẵn <c>parent_id</c> — DB-02). <paramref name="Revision"/> tăng mỗi lần sửa.
/// </summary>
public sealed record DeviceSite(Guid Id, string Name, string Description, long Revision)
{
    public const int MaxNameLength = 100;

    public const int MaxDescriptionLength = 500;

    /// <summary>Quy tắc so tên site (cùng quy tắc với cột <c>name_normalized</c> chữ thường ở CSDL).</summary>
    public static bool SameName(string? a, string? b) =>
        string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tên dành riêng cho site Local (GD-05g): site thường không được đặt tên này (ô Excel ghi "Local" luôn hiểu là site Local). Site Local được mang tên này.
    /// </summary>
    public const string ReservedLocalName = "Local";

    /// <summary>
    /// Site Local của server (GD-05f / GD-05g): thiết bị / camera <c>SiteId</c> null. Không có dòng trong bảng <c>sites</c> — <see cref="Id"/> = <see cref="Guid.Empty"/>;
    /// tên / mô tả đổi được (lưu riêng), không xoá được. <see cref="Revision"/> 0 = chưa từng sửa (tên mặc định).
    /// </summary>
    public static DeviceSite DefaultLocal { get; } = new(Guid.Empty, ReservedLocalName, string.Empty, 0);

    public bool IsLocal => Id == Guid.Empty;
}

/// <summary>
/// Phần cấu hình người dùng nhập cho một thiết bị (không có trạng thái sống). Bỏ Line: thiết bị tự mang địa chỉ.
/// Không có mã thiết bị (GD-02e): thiết bị nhận diện bằng địa chỉ — xem <see cref="DeviceAddress"/>.
/// <paramref name="SiteId"/>: site của thiết bị (<see cref="DeviceSite"/>), null = chưa có site (GD-02f).
/// </summary>
public sealed record DeviceDraft(
    string Name,
    string ProfileId,
    string Host,
    int Port,
    int UnitId,
    Guid? SiteId,
    bool Enabled,
    int PollIntervalMs,
    string Note);

/// <summary>
/// Địa chỉ thiết bị IP + cổng + Unit ID — khoá nhận diện thiết bị (GD-02e bỏ Mã; như CMS cũ: Line = IP). Hai thiết bị chưa xoá không được
/// cùng địa chỉ (không hai kết nối tới một bộ ADAM). So IP nguyên văn chuỗi (như luật địa chỉ trùng trước đây).
/// </summary>
public readonly record struct DeviceAddress(string Host, int Port, int UnitId)
{
    /// <summary>Cổng Modbus TCP — mặc định khi tệp nhập không ghi cổng và không rõ mã hiệu.</summary>
    public const int DefaultPort = 502;

    public const int DefaultUnitId = 1;

    public static DeviceAddress Of(DeviceDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return new DeviceAddress(draft.Host.Trim(), draft.Port, draft.UnitId);
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Host}:{Port} / {UnitId}");
}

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

/// <summary>
/// Kênh vào / ra của thiết bị. <paramref name="Value"/> null = chưa rõ (chưa đọc được). <paramref name="Index"/> đếm từ 0 (DI0…DI5 như nhãn
/// trên ADAM-6060 và <c>ioindex</c> của CMS cũ — GD-02c), trong dải hồ sơ thiết bị.
/// Kênh không mang vùng (GD-02g): gắn vùng ↔ kênh làm ở tab Vùng của trang Hệ thống (GD-03).
/// </summary>
public sealed record ChannelRecord(
    Guid DeviceId,
    ChannelKind Kind,
    int Index,
    string Name,
    ContactType Contact,
    bool? Value,
    DateTimeOffset? ChangedAt);

/// <summary>Mã lỗi kiểm tra — giao diện đổi sang chữ "DeviceIssue_&lt;mã&gt;". Luật nằm ở nơi cài đặt <see cref="IDeviceCatalog"/>.</summary>
public enum DeviceIssue
{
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

    /// <summary>Thiết bị đã có kênh này (cùng loại, cùng số) — hoặc trùng trong cùng lô thêm.</summary>
    ChannelDuplicate,

    /// <summary>Kênh không còn (có thể đã bị xoá ở nơi khác).</summary>
    ChannelNotFound,

    /// <summary>Tên site trống (GD-02f).</summary>
    SiteNameRequired,

    /// <summary>Tên site dài quá <see cref="DeviceSite.MaxNameLength"/> hoặc mô tả quá <see cref="DeviceSite.MaxDescriptionLength"/> ký tự.</summary>
    SiteTextTooLong,

    /// <summary>Đã có site cùng tên (không phân biệt hoa / thường) — kể cả tên hiện tại của site Local (GD-05g).</summary>
    SiteNameDuplicate,

    /// <summary>Tên "Local" dành cho site Local, site khác không được đặt (GD-05g).</summary>
    SiteNameReserved,

    /// <summary>Site còn thiết bị hoặc camera (kể cả đã xoá mềm) — không xoá được.</summary>
    SiteNotEmpty,

    /// <summary>Site không còn (có thể đã bị xoá ở nơi khác).</summary>
    SiteNotFound,

    /// <summary>Chưa đọc được danh mục luật: không biết xoá kênh sẽ mất luật nào — chưa cho xoá (LCB-03).</summary>
    RulesUnavailable,

    /// <summary>Người thao tác không có quyền quản lý thiết bị (DB-02 — nơi lưu kiểm lại, không chỉ dựa vào giao diện).</summary>
    PermissionDenied,

    /// <summary>Chưa đọc được danh mục từ CSDL (chưa kết nối / chưa cập nhật lược đồ) — chưa cho ghi (DB-02).</summary>
    SourceUnavailable,
}

/// <summary>Trường cấu hình thiết bị / kênh — dùng để báo trường nào lỗi / đổi (chữ "Field_&lt;tên&gt;").</summary>
public enum DeviceField
{
    Name,
    Profile,
    Host,
    Port,
    UnitId,
    Site,
    Enabled,
    PollInterval,
    Note,
    Device,
    ChannelKind,
    ChannelIndex,
    Contact,
}

public sealed record DeviceProblem(DeviceIssue Issue, DeviceField? Field = null);

/// <summary>Kết quả thao tác ghi: thành công hoặc danh sách lỗi theo vị trí (chỉ số trong danh sách gửi lên). Lỗi ⇒ không lưu gì.</summary>
public sealed record DeviceWriteResult(bool Succeeded, IReadOnlyList<Guid> Ids, IReadOnlyList<(int Position, DeviceProblem Problem)> Problems)
{
    public static DeviceWriteResult Success(IReadOnlyList<Guid> ids) => new(true, ids, []);

    public static DeviceWriteResult Failure(IReadOnlyList<(int Position, DeviceProblem Problem)> problems) => new(false, [], problems);
}

/// <summary>Đổi site trong sửa hàng loạt: <paramref name="SiteId"/> null = bỏ site (chưa có site).</summary>
public sealed record SiteChange(Guid? SiteId);

/// <summary>Sửa hàng loạt: trường null = giữ nguyên.</summary>
public sealed record DevicePatch(SiteChange? Site = null, int? PollIntervalMs = null, bool? Enabled = null);

/// <summary>Ảnh hưởng khi xoá (kế hoạch mục 5.2) — hiện trong hộp xác nhận. GD-02g bỏ "số kênh gắn vùng" (kênh không còn vùng).</summary>
/// <param name="Rules">Số luật có đầu vào hoặc output thuộc thiết bị; null = chưa biết (danh mục luật chưa nạp), không phải 0.</param>
/// <param name="MapItems">Số mục trên bản đồ của các kênh thuộc thiết bị (MAP-06); null = chưa biết (danh mục bản đồ chưa nạp), không phải 0.</param>
public sealed record DeleteImpact(int Devices, int? Rules, int? MapItems);

/// <summary>Sửa kênh: trường null = giữ nguyên.</summary>
public sealed record ChannelUpdate(Guid DeviceId, ChannelKind Kind, int Index, string? Name, ContactType? Contact);

/// <summary>Kênh thêm mới (GD-02c: kênh do người dùng thêm, không tự sinh). Tên rỗng ⇒ tên mặc định ("DI0").</summary>
public sealed record ChannelDraft(Guid DeviceId, ChannelKind Kind, int Index, string Name, ContactType Contact);

/// <summary>Khoá một kênh: thiết bị + loại + số kênh.</summary>
public sealed record ChannelKey(Guid DeviceId, ChannelKind Kind, int Index)
{
    public static ChannelKey Of(ChannelRecord channel) => new(channel.DeviceId, channel.Kind, channel.Index);
}

/// <summary>Ảnh hưởng khi xoá kênh — hiện trong hộp xác nhận.</summary>
/// <param name="RulesDeleted">Số luật của các kênh vào này — bị xoá theo. null = chưa biết (danh mục luật chưa nạp), không phải 0.</param>
/// <param name="RulesLosingOutputs">Số luật còn lại nhưng mất output. null = chưa biết.</param>
/// <param name="MapItems">Số mục trên bản đồ bị gỡ theo (MAP-06). null = chưa biết — vẫn cho xoá (mất biểu tượng không làm mất bảo vệ như mất luật).</param>
public sealed record ChannelDeleteImpact(int Channels, int? RulesDeleted, int? RulesLosingOutputs, int? MapItems)
{
    /// <summary>Chưa biết luật nào bị ảnh hưởng ⇒ chưa cho xoá. Số mục bản đồ chưa biết không chặn.</summary>
    public bool IsUnknown => RulesDeleted is null || RulesLosingOutputs is null;
}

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
/// Dòng khớp thiết bị đang có theo địa chỉ (<paramref name="Host"/> + cổng + unit — GD-02e). <paramref name="Problems"/>: lỗi đọc giá trị
/// (vd cổng không phải số). <paramref name="SiteName"/>: tên site (GD-02f) — "" = bỏ site; site chưa có ⇒ tạo khi áp dụng.
/// </summary>
public sealed record DeviceImportRow(
    int Row,
    string? Name,
    string? ProfileId,
    string? Host,
    int? Port,
    int? UnitId,
    string? SiteName,
    bool? Enabled,
    int? PollIntervalMs,
    string? Note,
    IReadOnlyList<DeviceProblem> Problems);

/// <summary>
/// Dòng kênh đọc từ tệp nhập. Thiết bị chỉ theo địa chỉ (GD-02e): <paramref name="DeviceHost"/> + <paramref name="DevicePort"/> /
/// <paramref name="DeviceUnitId"/> (null = tệp không ghi ⇒ <see cref="DeviceAddress.DefaultPort"/> / <see cref="DeviceAddress.DefaultUnitId"/>).
/// </summary>
public sealed record ChannelImportRow(
    int Row,
    string DeviceHost,
    int? DevicePort,
    int? DeviceUnitId,
    ChannelKind Kind,
    int Index,
    string? Name,
    ContactType? Contact,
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

/// <summary><paramref name="NewSites"/>: tên site trong tệp chưa có trong danh mục — sẽ tạo khi áp dụng (GD-02f).</summary>
public sealed record ImportPreview(IReadOnlyList<ImportPreviewRow> Rows, IReadOnlyList<string>? NewSites = null)
{
    public IReadOnlyList<string> SitesToCreate => NewSites ?? [];

    /// <summary>Còn dòng lỗi thì không cho áp dụng (áp dụng nguyên khối).</summary>
    public bool CanApply => Rows.Count > 0 && Rows.All(r => r.Action != ImportAction.Error);

    public int Count(ImportAction action) => Rows.Count(r => r.Action == action);
}

/// <summary>
/// Danh mục thiết bị cho trang Thiết bị (kế hoạch mục 5). Đọc: giao diện hỏi số phiên bản mỗi giây trên luồng giao diện → phải trả ngay
/// từ bộ nhớ. Ghi: luật (địa chỉ trùng, IP / cổng hợp lệ…) và nhật ký thao tác nằm ở nơi cài đặt (bản thật: UseCase dùng chung
/// WPF / API). Mọi thao tác ghi nhận người thực hiện; null ⇒ từ chối.
/// </summary>
public interface IDeviceCatalog
{
    IReadOnlyList<DeviceProfile> Profiles { get; }

    /// <summary>Tăng khi danh sách / cấu hình thiết bị, kênh hoặc site đổi.</summary>
    long ConfigurationVersion { get; }

    /// <summary>Tăng khi trạng thái sống đổi (kết nối, giá trị kênh, lần đọc cuối).</summary>
    long LiveVersion { get; }

    /// <summary>Mọi thiết bị, kể cả đã xoá mềm.</summary>
    IReadOnlyList<DeviceRecord> GetDevices();

    IReadOnlyList<ChannelRecord> GetChannels();

    /// <summary>Danh mục site (GD-02f), xếp theo tên.</summary>
    IReadOnlyList<DeviceSite> GetSites();

    /// <summary>Thêm site. Tên bắt buộc, duy nhất (không phân biệt hoa / thường). Thành công: <c>Ids[0]</c> = id site mới.</summary>
    Task<DeviceWriteResult> CreateSiteAsync(string name, string description, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Sửa tên / mô tả site, kèm <paramref name="expectedRevision"/> (khác ⇒ <see cref="DeviceIssue.ModifiedElsewhere"/>).</summary>
    Task<DeviceWriteResult> UpdateSiteAsync(Guid id, long expectedRevision, string name, string description, AdminUser actor,
        CancellationToken cancellationToken);

    /// <summary>
    /// Site Local (GD-05g): tên / mô tả hiện tại (<see cref="DeviceSite.IsLocal"/>). Chưa nạp ⇒ <see cref="DeviceSite.DefaultLocal"/>. Trả ngay từ bộ nhớ.
    /// </summary>
    DeviceSite LocalSite { get; }

    /// <summary>
    /// Đổi tên / mô tả site Local (kèm revision). Luật như site thường; không được trùng tên site nào. Thành công ⇒ <see cref="ConfigurationVersion"/> tăng.
    /// </summary>
    Task<DeviceWriteResult> UpdateLocalSiteAsync(long expectedRevision, string name, string description, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xoá site. Site còn thiết bị (kể cả đã xoá mềm) ⇒ <see cref="DeviceIssue.SiteNotEmpty"/>.</summary>
    Task<DeviceWriteResult> DeleteSiteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Thêm (<paramref name="id"/> null) hoặc sửa một thiết bị. Sửa phải kèm <paramref name="expectedRevision"/>.</summary>
    Task<DeviceWriteResult> SaveAsync(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Thêm nhiều thiết bị, nguyên khối: một dòng lỗi ⇒ không thêm gì.</summary>
    Task<DeviceWriteResult> CreateManyAsync(IReadOnlyList<DeviceDraft> drafts, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>
    /// Kiểm trước một lô thêm mới — cùng luật với <see cref="CreateManyAsync"/> (địa chỉ trùng / trùng trong lô, giá trị sai), chỉ đọc,
    /// không ghi. Dùng cho xem trước "Thêm hàng loạt"; lúc tạo vẫn kiểm lại (danh mục có thể đã đổi). Rỗng = hợp lệ.
    /// </summary>
    IReadOnlyList<(int Position, DeviceProblem Problem)> ValidateCreate(IReadOnlyList<DeviceDraft> drafts);

    Task<DeviceWriteResult> UpdateManyAsync(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor, CancellationToken cancellationToken);

    DeleteImpact PreviewDelete(IReadOnlyList<Guid> ids);

    Task<DeviceWriteResult> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Khôi phục thiết bị đã xoá; lỗi nếu địa chỉ nay đã có thiết bị khác dùng.</summary>
    Task<DeviceWriteResult> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken);

    Task<DeviceWriteResult> UpdateChannelsAsync(IReadOnlyList<ChannelUpdate> updates, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>
    /// Thêm kênh, nguyên khối (một dòng lỗi ⇒ không thêm gì). Luật ở nơi cài đặt: thiết bị còn (chưa xoá); số kênh trong dải hồ sơ
    /// (0 … số DI / DO − 1, vd ADAM-6060: 0–5 — số 6 ⇒ <see cref="DeviceIssue.ChannelInvalid"/>); không trùng kênh đã có / trong lô.
    /// </summary>
    Task<DeviceWriteResult> AddChannelsAsync(IReadOnlyList<ChannelDraft> channels, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Ảnh hưởng khi xoá kênh (kênh đang gắn vùng, luật).</summary>
    ChannelDeleteImpact PreviewDeleteChannels(IReadOnlyList<ChannelKey> keys);

    /// <summary>Xoá HẲN kênh (chủ dự án chốt GD-02c — không khôi phục; thêm lại là kênh mới). Nguyên khối.</summary>
    Task<DeviceWriteResult> DeleteChannelsAsync(IReadOnlyList<ChannelKey> keys, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Xem trước nhập tệp — khớp dòng theo địa chỉ thiết bị (GD-02e, trước là mã — Q-UI1). Không ghi gì.</summary>
    ImportPreview PreviewImport(DeviceImportSet set);

    /// <summary>Áp dụng nhập: kiểm lại toàn bộ rồi lưu nguyên khối (lỗi ⇒ không lưu gì). Không xoá thiết bị không có trong tệp.</summary>
    Task<DeviceWriteResult> ApplyImportAsync(DeviceImportSet set, AdminUser actor, CancellationToken cancellationToken);

    /// <summary>Kiểm tra kết nối — chỉ đọc, không ghi / điều khiển thiết bị.</summary>
    Task<ConnectionTestResult> TestConnectionAsync(DeviceDraft draft, CancellationToken cancellationToken);
}
