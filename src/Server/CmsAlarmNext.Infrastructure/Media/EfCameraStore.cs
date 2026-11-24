using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Media;

/// <summary>
/// Lưu danh mục camera vào PostgreSQL (CAM-02): bảng <c>vms_servers</c>, <c>cameras</c> + dòng <c>audit_log</c> trong cùng giao dịch. Sửa chỉ khi bản ghi còn
/// đúng phiên bản lúc đọc (0 dòng ⇒ nơi khác đã sửa ⇒ huỷ cả giao dịch). Vi phạm ràng buộc đổi sang lỗi nghiệp vụ. Không có xoá hẳn (xoá mềm).
/// </summary>
public sealed class EfCameraStore : ICameraStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;
    private readonly TimeProvider _time;

    public EfCameraStore(DatabaseOptions options, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF (không tương thích giao dịch người dùng)
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<CameraCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var servers = await db.VmsServers.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var cameras = await db.Cameras.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return CameraCatalogState.Create(cameras.Select(ToRow), servers.Select(ToRow));
    }

    public async Task<CameraProblem?> SaveAsync(
        CameraChangeSet changes, string actorLogin, IReadOnlyList<CameraAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(audit);
        var now = _time.GetUtcNow();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 1. Máy chủ VMS trước (camera tham chiếu tới)
            foreach (var (old, server) in changes.ServersChanged)
            {
                if (await UpdateAsync(db, old, server, now, cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new CameraProblem(CameraIssue.ModifiedElsewhere);
                }
            }

            db.VmsServers.AddRange(changes.ServersAdded.Select(s => ToEntity(s, now)));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 2. Sửa / xoá mềm camera trước khi thêm — nhả luồng đang chiếm (unique stream_key)
            foreach (var (old, camera) in changes.CamerasChanged)
            {
                if (await UpdateAsync(db, old, camera, now, cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new CameraProblem(CameraIssue.ModifiedElsewhere);
                }
            }

            // 3. Thêm camera + nhật ký
            db.Cameras.AddRange(changes.CamerasAdded.Select(c => ToEntity(c, now)));
            var source = EfAuditLog.SourceName(AccessChannel.ServerConsole);
            db.AuditLog.AddRange(audit.Select(a => new AuditLogEntity
            {
                OccurredAt = now,
                ActorLogin = Truncate(actorLogin, 100),
                Source = source,
                Action = a.Code,
                Target = Truncate(a.Text, 200),
                Detail = Truncate(a.Detail, 1000),
            }));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (PostgresViolation.Find(ex) is { } violation)
        {
            return ToProblem(violation);
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    internal static CameraProblem ToProblem(PostgresViolation violation) => violation switch
    {
        { IsForeignKey: false, Constraint: CameraEntity.StreamUniqueIndex } => new CameraProblem(CameraIssue.DuplicateStream),
        { IsForeignKey: false, Constraint: VmsServerEntity.EndpointUniqueIndex } => new CameraProblem(CameraIssue.VmsServerDuplicate, CameraField.Host),
        { IsForeignKey: true, Constraint: CameraEntity.SiteForeignKey } => new CameraProblem(CameraIssue.SiteNotFound, CameraField.Site),
        { IsForeignKey: true, Constraint: CameraEntity.VmsServerForeignKey } => new CameraProblem(CameraIssue.VmsServerNotFound, CameraField.VmsServer),
        // Khoá chính trùng (id đã có — nơi khác vừa thêm) hoặc ràng buộc khác: dữ liệu đã đổi ở nơi khác
        _ => new CameraProblem(CameraIssue.ModifiedElsewhere),
    };

    internal static CameraRow ToRow(CameraEntity e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var type = CameraTypeCodes.Parse(e.Type);
        CameraConnection connection = type switch
        {
            CameraType.VmsPro => new VmsProConnection(Required(e.VmsServerId, e), Required(e.VmsChannelId, e)),
            CameraType.CustomRtsp => new CustomRtspConnection(Required(e.MainUrl, e), e.SubUrl),
            _ => new VendorConnection(Required(e.Host, e), Required(e.RtspPort, e), Required(e.Channel, e)),
        };
        return new CameraRow(e.Id, e.Revision, new CameraDraft(e.Name, type, connection, e.Username, e.SiteId, e.Enabled, e.Note),
            e.PasswordProtected, e.Deleted);
    }

    internal static CameraEntity ToEntity(CameraRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        var s = row.Settings;
        var vms = s.Connection as VmsProConnection;
        var vendor = s.Connection as VendorConnection;
        var custom = s.Connection as CustomRtspConnection;
        return new CameraEntity
        {
            Id = row.Id,
            Name = s.Name,
            Type = CameraTypeCodes.Code(s.Type),
            SiteId = s.SiteId,
            Enabled = s.Enabled,
            Note = s.Note,
            VmsServerId = vms?.ServerId,
            VmsChannelId = vms?.ChannelId,
            Host = vendor?.Host,
            RtspPort = vendor?.RtspPort,
            Channel = vendor?.Channel,
            MainUrl = custom?.MainUrl,
            SubUrl = custom?.SubUrl,
            Username = s.Username,
            PasswordProtected = row.ProtectedPassword,
            StreamKey = RtspUrls.StreamKey(s),
            Revision = row.Revision,
            Deleted = row.Deleted,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static Task<int> UpdateAsync(CmsDbContext db, VmsServerRow old, VmsServerRow server, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var s = server.Settings;
        return db.VmsServers.Where(e => e.Id == server.Id && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.Name, s.Name)
                .SetProperty(e => e.Host, s.Host)
                .SetProperty(e => e.ApiPort, s.ApiPort)
                .SetProperty(e => e.Username, s.Username)
                .SetProperty(e => e.PasswordProtected, server.ProtectedPassword)
                .SetProperty(e => e.Revision, server.Revision)
                .SetProperty(e => e.Deleted, server.Deleted)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken);
    }

    private static Task<int> UpdateAsync(CmsDbContext db, CameraRow old, CameraRow camera, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var v = ToEntity(camera, now);
        return db.Cameras.Where(e => e.Id == camera.Id && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.Name, v.Name)
                .SetProperty(e => e.Type, v.Type)
                .SetProperty(e => e.SiteId, v.SiteId)
                .SetProperty(e => e.Enabled, v.Enabled)
                .SetProperty(e => e.Note, v.Note)
                .SetProperty(e => e.VmsServerId, v.VmsServerId)
                .SetProperty(e => e.VmsChannelId, v.VmsChannelId)
                .SetProperty(e => e.Host, v.Host)
                .SetProperty(e => e.RtspPort, v.RtspPort)
                .SetProperty(e => e.Channel, v.Channel)
                .SetProperty(e => e.MainUrl, v.MainUrl)
                .SetProperty(e => e.SubUrl, v.SubUrl)
                .SetProperty(e => e.Username, v.Username)
                .SetProperty(e => e.PasswordProtected, v.PasswordProtected)
                .SetProperty(e => e.StreamKey, v.StreamKey)
                .SetProperty(e => e.Revision, v.Revision)
                .SetProperty(e => e.Deleted, v.Deleted)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken);
    }

    private static VmsServerRow ToRow(VmsServerEntity e) =>
        new(e.Id, e.Revision, new VmsServerDraft(e.Name, e.Host, e.ApiPort, e.Username), e.PasswordProtected, e.Deleted);

    private static VmsServerEntity ToEntity(VmsServerRow row, DateTimeOffset now) => new()
    {
        Id = row.Id,
        Name = row.Settings.Name,
        Host = row.Settings.Host,
        ApiPort = row.Settings.ApiPort,
        Username = row.Settings.Username,
        PasswordProtected = row.ProtectedPassword,
        Revision = row.Revision,
        Deleted = row.Deleted,
        CreatedAt = now,
        UpdatedAt = now,
    };

    // CHECK ở CSDL bảo đảm; thiếu = dữ liệu bị sửa tay ⇒ báo rõ camera nào, không đoán
    private static T Required<T>(T? value, CameraEntity e)
        where T : struct => value ?? throw Missing(e);

    private static string Required(string? value, CameraEntity e) => value ?? throw Missing(e);

    private static InvalidOperationException Missing(CameraEntity e) =>
        new($"Camera {e.Id} trong CSDL thiếu thông tin kết nối của loại '{e.Type}'");

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
