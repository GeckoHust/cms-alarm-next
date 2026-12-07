using System.Data;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Maps;

/// <summary>
/// Lưu bản đồ vào PostgreSQL (MAP-02): <c>maps</c>, <c>map_items</c>, <c>map_images</c>, <c>map_icons</c>, <c>map_settings</c> (GIS-02) + dòng <c>audit_log</c> trong cùng giao dịch. Sửa / xoá chỉ khi bản đồ
/// còn đúng phiên bản lúc đọc (0 dòng ⇒ nơi khác đã sửa ⇒ huỷ cả giao dịch). Vi phạm ràng buộc đổi sang lỗi nghiệp vụ. Nạp danh mục không đọc dữ liệu ảnh nền.
/// </summary>
public sealed class EfMapStore : IMapStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;
    private readonly TimeProvider _time;

    public EfMapStore(DatabaseOptions options, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF (không tương thích giao dịch người dùng)
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<MapCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        // Các bảng đọc trên cùng một ảnh chụp. Chỉ đọc ⇒ không cần commit
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        var maps = await db.Maps.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = await db.MapItems.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var icons = await db.MapIcons.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var images = await ImageHeaders(db).ToDictionaryAsync(i => i.Id, cancellationToken).ConfigureAwait(false);
        var settings = await db.MapSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var itemsOf = items.ToLookup(i => i.MapId);
        return MapCatalogState.Create(
            maps.Select(m => ToRow(new MapRows(m, [.. itemsOf[m.Id]]), m.ImageId is { } image ? images[image] : null)),
            icons.Select(ToIcon)) with { Geo = ToGeoSettings(settings) };
    }

    public async Task<MapProblem?> SaveAsync(MapChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(audit);
        var now = _time.GetUtcNow();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var removing = false;
        try
        {
            // 1. Ảnh và icon mới trước — câu cập nhật bên dưới chạy ngay và trỏ tới chúng
            if (changes.ImagesAdded.Count + changes.IconsAdded.Count > 0)
            {
                db.MapImages.AddRange(changes.ImagesAdded.Select(i => ToEntity(i, now)));
                db.MapIcons.AddRange(changes.IconsAdded.Select(i => ToEntity(i, now)));
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                // Ảnh có thể tới 20 MB: không giữ trong bộ theo dõi của EF
                db.ChangeTracker.Clear();
            }

            // 2. Xoá bản đồ — nhả tên đang chiếm (unique); mục và liên kết trỏ tới mất theo, còn bản đồ con thì khoá ngoại chặn
            removing = true;
            foreach (var map in changes.MapsRemoved)
            {
                var rows = await db.Maps.Where(e => e.Id == map.Id && e.Revision == map.Revision).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                if (rows == 0)
                {
                    return new MapProblem(MapIssue.ModifiedElsewhere);
                }
            }

            // 3. Sửa. Mục chỉ ghi lại (nguyên khối) khi có đổi: đổi tên / thứ tự không được hồi sinh — cũng không được vấp vào — mục đã mất theo kênh
            removing = false;
            foreach (var (old, map) in changes.MapsChanged)
            {
                if (await UpdateAsync(db, old, map, now, cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new MapProblem(MapIssue.ModifiedElsewhere);
                }
            }

            if (changes.GeoChanged is { } geo && await SaveGeoAsync(db, geo.Old, geo.New, now, cancellationToken).ConfigureAwait(false) == 0)
            {
                return new MapProblem(MapIssue.ModifiedElsewhere);
            }

            var rewritten = changes.MapsChanged.Where(c => !c.Old.Settings.Items.Equals(c.New.Settings.Items)).Select(c => c.New).ToList();
            if (rewritten.Count > 0)
            {
                var ids = rewritten.Select(m => m.Id).ToList();
                await db.MapItems.Where(e => ids.Contains(e.MapId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }

            // 4. Thêm bản đồ, mục của bản đồ mới và bản đồ vừa đổi mục, nhật ký
            foreach (var rows in changes.MapsAdded.Select(m => ToRows(m, now)))
            {
                db.Maps.Add(rows.Map);
                db.MapItems.AddRange(rows.Items);
            }

            foreach (var rows in rewritten.Select(m => ToRows(m, now)))
            {
                db.MapItems.AddRange(rows.Items);
            }

            db.AddConsoleAudit(audit, actorLogin, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            // 5. Icon và ảnh không còn ai trỏ tới (sau khi bản đồ đã đổi)
            removing = true;
            foreach (var icon in changes.IconsRemoved)
            {
                if (await db.MapIcons.Where(e => e.Id == icon.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new MapProblem(MapIssue.ModifiedElsewhere);
                }
            }

            if (changes.ImagesRemoved.Count > 0)
            {
                await db.MapImages.Where(e => changes.ImagesRemoved.Contains(e.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (PostgresViolation.Find(ex) is { } violation)
        {
            return ToProblem(violation, removing);
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    /// <summary>Thông tin ảnh nền, <b>không có</b> cột dữ liệu.</summary>
    internal static IQueryable<ImageRow> ImageHeaders(CmsDbContext db) =>
        db.MapImages.AsNoTracking().Select(i => new ImageRow(i.Id, i.Format, i.Width, i.Height, i.ByteLength, i.Sha256));

    /// <param name="removing">Đang xoá bản đồ / icon: vi phạm khoá ngoại = còn thứ trỏ tới.</param>
    internal static MapProblem ToProblem(PostgresViolation violation, bool removing) => violation switch
    {
        { IsForeignKey: false, Constraint: MapEntity.NameUniqueIndex } => new MapProblem(MapIssue.NameDuplicate, MapField.Name),
        { IsForeignKey: true, Constraint: MapEntity.ParentForeignKey } when removing => new MapProblem(MapIssue.HasChildren),
        // Icon vừa được bản đồ khác dùng: đọc lại rồi xoá lại thì gỡ được
        { IsForeignKey: true } when removing => new MapProblem(MapIssue.ModifiedElsewhere),
        { IsForeignKey: true, Constraint: MapEntity.ParentForeignKey } => new MapProblem(MapIssue.ParentNotFound, MapField.Parent),
        { IsForeignKey: true, Constraint: MapEntity.SiteForeignKey } => new MapProblem(MapIssue.SiteNotFound, MapField.Site),
        { IsForeignKey: true, Constraint: MapItemEntity.ChannelForeignKey or MapItemEntity.CameraForeignKey or MapItemEntity.TargetForeignKey or MapItemEntity.SiteForeignKey } =>
            new MapProblem(MapIssue.ObjectNotFound, MapField.Items),
        { IsForeignKey: true, Constraint: MapItemEntity.IconForeignKey } => new MapProblem(MapIssue.IconInvalid, MapField.Items),
        // Khoá chính trùng (id đã có), bản đồ vừa bị xoá lúc ghi mục…: dữ liệu đã đổi ở nơi khác
        _ => new MapProblem(MapIssue.ModifiedElsewhere),
    };

    internal static MapRow ToRow(MapRows rows, ImageRow? image)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var e = rows.Map;
        var kind = MapCodes.ParseMapKind(e.Kind);
        GeoView? view = kind == MapKind.Geo
            ? new GeoView(
                e.GeoLat ?? throw MissingView(e), e.GeoLon ?? throw MissingView(e), e.GeoZoom ?? throw MissingView(e), e.GeoMaxZoom ?? throw MissingView(e))
            : null;
        // CSDL không giữ thứ tự mục: xếp lại như lúc lưu, nếu không thì đọc lại đã thấy "khác"
        var draft = new MapDraft(e.Name, e.SiteId, e.ParentId, e.SortOrder, e.Note, image is null ? null : ToInfo(image), rows.Items.Select(ToItem).ToValueList())
        {
            Kind = kind,
            DefaultView = view,
            Basemap = kind == MapKind.Geo ? MapCodes.ParseBasemap(e.GeoBasemap ?? throw MissingView(e)) : null,
        };
        return new MapRow(e.Id, e.Revision, MapRules.Normalize(draft));
    }

    internal static MapRows ToRows(MapRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        var s = row.Settings;
        return new MapRows(
            new MapEntity
            {
                Id = row.Id,
                Kind = MapCodes.Code(s.Kind),
                SiteId = s.SiteId,
                ParentId = s.ParentId,
                Name = s.Name,
                NameNormalized = MapRules.NameKey(s.Name),
                SortOrder = s.SortOrder,
                Note = s.Note,
                ImageId = s.Image?.Id,
                GeoLat = s.DefaultView?.Latitude,
                GeoLon = s.DefaultView?.Longitude,
                GeoZoom = s.DefaultView?.Zoom,
                GeoMaxZoom = s.DefaultView?.MaxZoom,
                GeoBasemap = s.Basemap is { } basemap ? MapCodes.Code(basemap) : null,
                Revision = row.Revision,
                CreatedAt = now,
                UpdatedAt = now,
            },
            [.. s.Items.Select(i => ToEntity(row.Id, i))]);
    }

    internal static MapImageInfo ToInfo(ImageRow i) => new(i.Id, MapCodes.ParseFormat(i.Format), i.Width, i.Height, i.ByteLength, i.Sha256);

    internal static MapImageEntity ToEntity(MapImageContent image, DateTimeOffset now) => new()
    {
        Id = image.Info.Id,
        Format = MapCodes.Code(image.Info.Format),
        Width = image.Info.Width,
        Height = image.Info.Height,
        ByteLength = image.Info.ByteLength,
        Sha256 = image.Info.Sha256,
        Data = image.Data.ToArray(),
        CreatedAt = now,
    };

    internal static MapIconEntity ToEntity(MapIconRow icon, DateTimeOffset now) =>
        new() { Id = icon.Id, Name = icon.Name, Data = icon.Image.Data.ToArray(), CreatedAt = now };

    /// <exception cref="InvalidOperationException">Dữ liệu icon trong CSDL hỏng.</exception>
    internal static MapIconRow ToIcon(MapIconEntity e) => new(e.Id, e.Name, MapIconImage.TryCreate(e.Data)
        ?? throw new InvalidOperationException($"Icon bản đồ '{e.Name}' trong CSDL không đọc được (không phải PNG ≤ {MapIconImage.MaxSide} px)"));

    private static MapItem ToItem(MapItemEntity e)
    {
        var target = MapCodes.ParseKind(e.Kind) switch
        {
            MapObjectKind.Input => MapObject.Input(e.DeviceId!.Value, e.ChannelIndex!.Value),
            MapObjectKind.Output => MapObject.Output(e.DeviceId!.Value, e.ChannelIndex!.Value),
            MapObjectKind.Camera => MapObject.Camera(e.CameraId!.Value),
            MapObjectKind.Site => MapObject.Site(e.SiteId!.Value),
            _ => MapObject.Map(e.TargetMapId!.Value),
        };
        var icon = e.IconId is { } id ? MapIconKeys.CustomKey(id) : e.BuiltinIcon is { } name ? MapIconKeys.BuiltinKey(name) : string.Empty;
        var fence = e.FencePoints is { } points
            ? new MapFence(points.Chunk(2).Select(p => new MapPoint(p[0], p[1])).ToValueList(), e.FenceWidth!.Value, ToOffset(e.FenceLabelDx, e.FenceLabelDy))
            : null;
        return new MapItem(target, new MapPoint(e.X, e.Y), icon, e.IconSize, new MapLabel(e.LabelHidden, e.LabelFontSize, ToOffset(e.LabelDx, e.LabelDy)), fence)
        {
            CameraView = e.Direction is { } direction && e.ViewAngle is { } angle ? new MapCameraView(direction, angle) : null,
        };
    }

    private static MapItemEntity ToEntity(Guid mapId, MapItem item)
    {
        var target = item.Object;
        return new MapItemEntity
        {
            Id = Guid.NewGuid(),
            MapId = mapId,
            Kind = MapCodes.Code(target.Kind),
            DeviceId = target.IsChannel ? target.Id : null,
            ChannelIndex = target.IsChannel ? target.Index : null,
            CameraId = target.Kind == MapObjectKind.Camera ? target.Id : null,
            TargetMapId = target.Kind == MapObjectKind.Map ? target.Id : null,
            SiteId = target.Kind == MapObjectKind.Site ? target.Id : null,
            X = item.Position.X,
            Y = item.Position.Y,
            BuiltinIcon = MapIconKeys.IsBuiltin(item.IconKey) ? item.IconKey[MapIconKeys.BuiltinPrefix.Length..] : null,
            IconId = MapIconKeys.CustomId(item.IconKey),
            IconSize = item.IconSize,
            LabelHidden = item.Label.Hidden,
            LabelFontSize = item.Label.FontSize,
            LabelDx = item.Label.Offset?.Dx,
            LabelDy = item.Label.Offset?.Dy,
            FencePoints = item.Fence is { } fence ? [.. fence.Points.SelectMany(p => new[] { p.X, p.Y })] : null,
            FenceWidth = item.Fence?.Width,
            FenceLabelDx = item.Fence?.LabelOffset?.Dx,
            FenceLabelDy = item.Fence?.LabelOffset?.Dy,
            Direction = (short?)item.CameraView?.Direction,
            ViewAngle = (short?)item.CameraView?.ViewAngle,
        };
    }

    private static MapOffset? ToOffset(double? dx, double? dy) => dx is { } x && dy is { } y ? new MapOffset(x, y) : null;

    /// <summary>Chưa có dòng = chưa cấu hình (revision 0).</summary>
    internal static MapGeoSettings ToGeoSettings(MapSettingsEntity? e) => e is null ? MapGeoSettings.Default : new MapGeoSettings(e.TileBaseUrl, e.Revision);

    /// <summary>0 dòng = nơi khác đã sửa (revision khác, hoặc vừa thêm dòng).</summary>
    private static async Task<int> SaveGeoAsync(CmsDbContext db, MapGeoSettings old, MapGeoSettings value, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (old.Revision == 0)
        {
            return await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO map_settings (id, tile_base_url, revision, updated_at) VALUES ({MapSettingsEntity.SingleId}, {value.TileBaseUrl}, {value.Revision}, {now}) ON CONFLICT (id) DO NOTHING",
                cancellationToken).ConfigureAwait(false);
        }

        return await db.MapSettings.Where(e => e.Id == MapSettingsEntity.SingleId && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.TileBaseUrl, value.TileBaseUrl)
                .SetProperty(e => e.Revision, value.Revision)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken).ConfigureAwait(false);
    }

    private static InvalidOperationException MissingView(MapEntity e) => new($"Bản đồ GIS '{e.Name}' trong CSDL thiếu khung mặc định");

    private static Task<int> UpdateAsync(CmsDbContext db, MapRow old, MapRow map, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var v = ToRows(map, now).Map;
        return db.Maps.Where(e => e.Id == map.Id && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.SiteId, v.SiteId)
                .SetProperty(e => e.ParentId, v.ParentId)
                .SetProperty(e => e.Name, v.Name)
                .SetProperty(e => e.NameNormalized, v.NameNormalized)
                .SetProperty(e => e.SortOrder, v.SortOrder)
                .SetProperty(e => e.Note, v.Note)
                .SetProperty(e => e.ImageId, v.ImageId)
                .SetProperty(e => e.GeoLat, v.GeoLat)
                .SetProperty(e => e.GeoLon, v.GeoLon)
                .SetProperty(e => e.GeoZoom, v.GeoZoom)
                .SetProperty(e => e.GeoMaxZoom, v.GeoMaxZoom)
                .SetProperty(e => e.GeoBasemap, v.GeoBasemap)
                .SetProperty(e => e.Revision, v.Revision)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken);
    }
}

/// <summary>Một bản đồ trong CSDL: dòng chính và các mục.</summary>
internal sealed record MapRows(MapEntity Map, IReadOnlyList<MapItemEntity> Items);

/// <summary>Thông tin ảnh nền đọc từ CSDL, không có dữ liệu ảnh.</summary>
internal sealed record ImageRow(Guid Id, string Format, int Width, int Height, long ByteLength, string Sha256);
