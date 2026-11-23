using CmsAlarmNext.Core.Directory.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Server.Ui.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CmsAlarmNext.Server.Devices;

/// <summary>
/// Lưu danh mục thiết bị vào PostgreSQL (DB-02): bảng <c>sites</c>, <c>devices</c>, <c>device_channels</c> + dòng <c>audit_log</c> trong cùng giao dịch.
/// Cập nhật / xoá chỉ khi bản ghi còn đúng phiên bản lúc đọc (0 dòng ⇒ nơi khác đã sửa ⇒ huỷ cả giao dịch). Vi phạm ràng buộc (địa chỉ trùng,
/// tên site trùng, site còn thiết bị) đổi sang lỗi nghiệp vụ. Không đọc / ghi trạng thái sống của thiết bị.
/// </summary>
internal sealed class EfDeviceStore : IDeviceStore
{
    private const int MaxTarget = 200;
    private const int MaxDetail = 1000;
    private readonly DbContextOptions<CmsDbContext> _contextOptions;
    private readonly TimeProvider _time;

    public EfDeviceStore(DatabaseOptions options, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF (không tương thích giao dịch người dùng)
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<DeviceCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        var sites = await db.Sites.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var devices = await db.Devices.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var channels = await db.DeviceChannels.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        return new DeviceCatalogState(
            [.. sites.Select(ToSite)],
            [.. devices.OrderBy(d => d.CreatedAt).ThenBy(d => d.Id).Select(ToDevice)],
            [.. channels.Select(ToChannel)]);
    }

    public async Task<DeviceProblem?> SaveAsync(
        DeviceChangeSet changes, string actorLogin, IReadOnlyList<DeviceAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(audit);
        var now = _time.GetUtcNow();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 1. Sửa site (đổi tên / mô tả)
            foreach (var (old, site) in changes.SitesChanged)
            {
                var name = site.Name;
                var normalized = SiteEntity.Normalize(site.Name);
                var description = site.Description;
                var rows = await db.Sites.Where(s => s.Id == site.Id && s.Revision == old.Revision)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(s => s.Name, name)
                        .SetProperty(s => s.NameNormalized, normalized)
                        .SetProperty(s => s.Description, description)
                        .SetProperty(s => s.Revision, site.Revision)
                        .SetProperty(s => s.UpdatedAt, now), cancellationToken)
                    .ConfigureAwait(false);
                if (rows == 0)
                {
                    return new DeviceProblem(DeviceIssue.ModifiedElsewhere);
                }
            }

            // 2. Sửa thiết bị (cấu hình, xoá mềm / khôi phục) — trước khi xoá site để thiết bị kịp rời site
            foreach (var (old, device) in changes.DevicesChanged)
            {
                var s = device.Settings;
                var rows = await db.Devices.Where(d => d.Id == device.Id && d.Revision == old.Revision)
                    .ExecuteUpdateAsync(u => u
                        .SetProperty(d => d.Name, s.Name)
                        .SetProperty(d => d.ProfileId, s.ProfileId)
                        .SetProperty(d => d.Host, s.Host)
                        .SetProperty(d => d.Port, s.Port)
                        .SetProperty(d => d.UnitId, s.UnitId)
                        .SetProperty(d => d.SiteId, s.SiteId)
                        .SetProperty(d => d.Enabled, s.Enabled)
                        .SetProperty(d => d.PollIntervalMs, s.PollIntervalMs)
                        .SetProperty(d => d.Note, s.Note)
                        .SetProperty(d => d.Revision, device.Revision)
                        .SetProperty(d => d.Deleted, device.Deleted)
                        .SetProperty(d => d.UpdatedAt, now), cancellationToken)
                    .ConfigureAwait(false);
                if (rows == 0)
                {
                    return new DeviceProblem(DeviceIssue.ModifiedElsewhere);
                }
            }

            // 3. Thêm site, thiết bị, kênh + nhật ký (EF tự xếp thứ tự theo khoá ngoại)
            db.Sites.AddRange(changes.SitesAdded.Select(s => new SiteEntity
            {
                Id = s.Id,
                Name = s.Name,
                NameNormalized = SiteEntity.Normalize(s.Name),
                Description = s.Description,
                Revision = s.Revision,
                CreatedAt = now,
                UpdatedAt = now,
            }));
            db.Devices.AddRange(changes.DevicesAdded.Select(d => ToEntity(d, now)));
            db.DeviceChannels.AddRange(changes.ChannelsAdded.Select(ToEntity));
            var source = EfAuditLog.SourceName(AccessChannel.ServerConsole);
            db.AuditLog.AddRange(audit.Select(a => new AuditLogEntity
            {
                OccurredAt = now,
                ActorLogin = Truncate(actorLogin, 100),
                Source = source,
                Action = a.Code,
                Target = Truncate(a.Text, MaxTarget),
                Detail = Truncate(a.Detail, MaxDetail),
            }));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 4. Sửa kênh (tên, NO / NC)
            foreach (var channel in changes.ChannelsChanged)
            {
                var kind = KindText(channel.Kind);
                var contact = ContactText(channel.Contact);
                var rows = await db.DeviceChannels
                    .Where(c => c.DeviceId == channel.DeviceId && c.Kind == kind && c.ChannelIndex == channel.Index)
                    .ExecuteUpdateAsync(u => u.SetProperty(c => c.Name, channel.Name).SetProperty(c => c.Contact, contact), cancellationToken)
                    .ConfigureAwait(false);
                if (rows == 0)
                {
                    return new DeviceProblem(DeviceIssue.ChannelNotFound);
                }
            }

            // 5. Xoá kênh (xoá hẳn — GD-02c)
            foreach (var key in changes.ChannelsRemoved)
            {
                var kind = KindText(key.Kind);
                var rows = await db.DeviceChannels.Where(c => c.DeviceId == key.DeviceId && c.Kind == kind && c.ChannelIndex == key.Index)
                    .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                if (rows == 0)
                {
                    return new DeviceProblem(DeviceIssue.ChannelNotFound);
                }
            }

            // 6. Xoá site — khoá ngoại RESTRICT chặn khi còn thiết bị (kể cả thiết bị đã xoá mềm, hoặc nơi khác vừa gắn vào)
            foreach (var site in changes.SitesRemoved)
            {
                var rows = await db.Sites.Where(s => s.Id == site.Id && s.Revision == site.Revision)
                    .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                if (rows == 0)
                {
                    return new DeviceProblem(DeviceIssue.SiteNotFound);
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (Constraint(ex) is { } violation)
        {
            return violation switch
            {
                (PostgresErrorCodes.UniqueViolation, DeviceEntity.AddressUniqueIndex) => new DeviceProblem(DeviceIssue.AddressDuplicate, DeviceField.Host),
                (PostgresErrorCodes.UniqueViolation, SiteEntity.NameUniqueIndex) => new DeviceProblem(DeviceIssue.SiteNameDuplicate),
                (PostgresErrorCodes.UniqueViolation, "pk_device_channels") => new DeviceProblem(DeviceIssue.ChannelDuplicate, DeviceField.ChannelIndex),
                (PostgresErrorCodes.ForeignKeyViolation, DeviceEntity.SiteForeignKey) when changes.SitesRemoved.Count > 0 =>
                    new DeviceProblem(DeviceIssue.SiteNotEmpty),
                (PostgresErrorCodes.ForeignKeyViolation, DeviceEntity.SiteForeignKey) => new DeviceProblem(DeviceIssue.SiteNotFound, DeviceField.Site),
                (PostgresErrorCodes.ForeignKeyViolation, "fk_device_channels_devices") => new DeviceProblem(DeviceIssue.NotFound, DeviceField.Device),
                // Khoá chính trùng (id đã có — nơi khác vừa thêm) hoặc ràng buộc khác: coi là dữ liệu đã đổi ở nơi khác
                _ => new DeviceProblem(DeviceIssue.ModifiedElsewhere),
            };
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    /// <summary>
    /// Vi phạm unique / khoá ngoại trong chuỗi ngoại lệ. PostgreSQL 18 báo xoá dòng đang được tham chiếu qua khoá ngoại <c>ON DELETE RESTRICT</c>
    /// bằng mã riêng 23001 (<c>restrict_violation</c>), bản trước 18 báo 23503 — quy về 23503 để xử lý như nhau (xoá site còn thiết bị).
    /// </summary>
    internal static (string SqlState, string? ConstraintName)? Constraint(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation,
                } pg)
            {
                var state = pg.SqlState == PostgresErrorCodes.RestrictViolation ? PostgresErrorCodes.ForeignKeyViolation : pg.SqlState;
                return (state, pg.ConstraintName);
            }
        }

        return null;
    }

    private static DeviceSite ToSite(SiteEntity s) => new(s.Id, s.Name, s.Description ?? string.Empty, s.Revision);

    private static DeviceRecord ToDevice(DeviceEntity d)
    {
        var draft = new DeviceDraft(d.Name, d.ProfileId, d.Host, d.Port, d.UnitId, d.SiteId, d.Enabled, d.PollIntervalMs, d.Note);
        // Chưa đọc thiết bị (Device Gateway chưa chạy) ⇒ trạng thái "chưa rõ", không bao giờ là "mất kết nối"
        var state = d.Deleted || !d.Enabled ? DeviceConnectionState.Disabled : DeviceConnectionState.Unknown;
        return new DeviceRecord(d.Id, d.Revision, draft, d.Deleted, state, null);
    }

    private static ChannelRecord ToChannel(DeviceChannelEntity c) => new(
        c.DeviceId,
        c.Kind == DeviceChannelEntity.DigitalOutput ? ChannelKind.DigitalOutput : ChannelKind.DigitalInput,
        c.ChannelIndex,
        c.Name,
        c.Contact == DeviceChannelEntity.NormallyClosed ? ContactType.NormallyClosed : ContactType.NormallyOpen,
        null,
        null);

    private static DeviceEntity ToEntity(DeviceRecord d, DateTimeOffset now) => new()
    {
        Id = d.Id,
        Name = d.Settings.Name,
        ProfileId = d.Settings.ProfileId,
        Host = d.Settings.Host,
        Port = d.Settings.Port,
        UnitId = d.Settings.UnitId,
        SiteId = d.Settings.SiteId,
        Enabled = d.Settings.Enabled,
        PollIntervalMs = d.Settings.PollIntervalMs,
        Note = d.Settings.Note,
        Revision = d.Revision,
        Deleted = d.Deleted,
        CreatedAt = now,
        UpdatedAt = now,
    };

    private static DeviceChannelEntity ToEntity(ChannelRecord c) => new()
    {
        DeviceId = c.DeviceId,
        Kind = KindText(c.Kind),
        ChannelIndex = c.Index,
        Name = c.Name,
        Contact = ContactText(c.Contact),
    };

    private static string KindText(ChannelKind kind) =>
        kind == ChannelKind.DigitalOutput ? DeviceChannelEntity.DigitalOutput : DeviceChannelEntity.DigitalInput;

    private static string ContactText(ContactType contact) =>
        contact == ContactType.NormallyClosed ? DeviceChannelEntity.NormallyClosed : DeviceChannelEntity.NormallyOpen;

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
