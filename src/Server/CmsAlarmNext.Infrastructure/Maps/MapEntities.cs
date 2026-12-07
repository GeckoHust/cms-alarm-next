using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CmsAlarmNext.Infrastructure.Maps;

/// <summary>
/// Bảng <c>maps</c> (MAP-02): bản đồ mặt bằng hoặc GIS (<see cref="Kind"/>, GIS-02). Tên duy nhất trong cùng site + cha theo <see cref="NameNormalized"/>. Xoá hẳn, không có xoá mềm.
/// Cột <c>geo_*</c> chỉ có ở bản đồ GIS (CHECK <c>ck_maps_geo</c>).
/// </summary>
public sealed class MapEntity
{
    public const string Floor = "floor";

    public const string Geo = "geo";

    public const string NameUniqueIndex = "ux_maps_name";

    public const string ImageUniqueIndex = "ux_maps_image_id";

    public const string SiteForeignKey = "fk_maps_sites";

    public const string ParentForeignKey = "fk_maps_parent";

    public Guid Id { get; set; }

    public string Kind { get; set; } = Floor;

    /// <summary>null = chung toàn hệ thống.</summary>
    public Guid? SiteId { get; set; }

    public Guid? ParentId { get; set; }

    public required string Name { get; set; }

    /// <summary><see cref="MapRules.NameKey"/> của tên.</summary>
    public required string NameNormalized { get; set; }

    public int SortOrder { get; set; }

    public required string Note { get; set; }

    public Guid? ImageId { get; set; }

    /// <summary>Khung mặc định của bản đồ GIS (<see cref="GeoView"/>); NULL ở mặt bằng.</summary>
    public double? GeoLat { get; set; }

    public double? GeoLon { get; set; }

    public double? GeoZoom { get; set; }

    public int? GeoMaxZoom { get; set; }

    /// <summary>Nền của bản đồ GIS (<see cref="GeoBasemap"/>, mã <see cref="MapCodes.Code(GeoBasemap)"/>); NULL ở mặt bằng (VMC-2).</summary>
    public string? GeoBasemap { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Bảng <c>map_images</c>: ảnh nền, bất biến, mỗi ảnh đúng một bản đồ. <see cref="Data"/> có thể tới 20 MB ⇒ <b>không</b> truy vấn cả entity khi nạp danh mục, luôn chọn cột.
/// </summary>
public sealed class MapImageEntity
{
    public Guid Id { get; set; }

    /// <summary>Mã ổn định (<see cref="MapCodes"/>).</summary>
    public required string Format { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public long ByteLength { get; set; }

    public required string Sha256 { get; set; }

    public required byte[] Data { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Bảng <c>map_items</c>: mục trên bản đồ. Cột nào có giá trị do <see cref="Kind"/> quyết định (CHECK): "DI" / "DO" ⇒ thiết bị + số kênh, "CAM" ⇒ camera, "MAP" ⇒ bản đồ đích,
/// "SIT" ⇒ site (GIS-04; site đang đặt trên bản đồ không xoá được — RESTRICT).
/// Mỗi đối tượng một mục trên một bản đồ. Xoá kênh ⇒ mục mất theo (không tăng phiên bản của bản đồ).
/// </summary>
public sealed class MapItemEntity
{
    public const string ObjectUniqueIndex = "ux_map_items_object";

    public const string MapForeignKey = "fk_map_items_maps";

    public const string ChannelForeignKey = "fk_map_items_device_channels";

    public const string CameraForeignKey = "fk_map_items_cameras";

    public const string TargetForeignKey = "fk_map_items_target_maps";

    public const string IconForeignKey = "fk_map_items_map_icons";

    public const string SiteForeignKey = "fk_map_items_sites";

    /// <summary>Khoá nội bộ của nơi lưu — lõi nhận diện mục bằng đối tượng.</summary>
    public Guid Id { get; set; }

    public Guid MapId { get; set; }

    public required string Kind { get; set; }

    public Guid? DeviceId { get; set; }

    public int? ChannelIndex { get; set; }

    public Guid? CameraId { get; set; }

    public Guid? TargetMapId { get; set; }

    public Guid? SiteId { get; set; }

    /// <summary>Tâm, 0..1 theo ảnh nền.</summary>
    public double X { get; set; }

    public double Y { get; set; }

    /// <summary>Tên icon có sẵn; null = mặc định theo loại, hoặc dùng <see cref="IconId"/>.</summary>
    public string? BuiltinIcon { get; set; }

    public Guid? IconId { get; set; }

    public int IconSize { get; set; }

    public bool LabelHidden { get; set; }

    public double LabelFontSize { get; set; }

    public double? LabelDx { get; set; }

    public double? LabelDy { get; set; }

    /// <summary>Điểm hàng rào x1, y1, x2, y2…; null = không có hàng rào.</summary>
    public double[]? FencePoints { get; set; }

    public int? FenceWidth { get; set; }

    public double? FenceLabelDx { get; set; }

    public double? FenceLabelDy { get; set; }

    /// <summary>Hướng camera (độ, 0–359, MAP-07); NULL = không có nón góc nhìn — khi đó <see cref="ViewAngle"/> cũng NULL.</summary>
    public short? Direction { get; set; }

    /// <summary>Góc nhìn camera (độ, 10–180).</summary>
    public short? ViewAngle { get; set; }
}

/// <summary>Bảng <c>map_settings</c> (GIS-02): đúng một dòng <c>id = 1</c> — địa chỉ Map Server mặc định. Chưa có dòng = chưa cấu hình.</summary>
public sealed class MapSettingsEntity
{
    public const short SingleId = 1;

    public short Id { get; set; } = SingleId;

    public required string TileBaseUrl { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Bảng <c>map_icons</c>: icon PNG tự thêm, dùng chung mọi bản đồ. Không sửa, chỉ thêm và xoá.</summary>
public sealed class MapIconEntity
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required byte[] Data { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Mã lưu CSDL — tách khỏi tên enum để đổi tên trong mã không làm hỏng dữ liệu. Mã lạ (bản mới hơn ghi) ⇒ báo lỗi, không đoán: danh mục không nạp được.</summary>
public static class MapCodes
{
    public const string Camera = "CAM";
    public const string Map = "MAP";
    public const string Site = "SIT";

    public static string Code(MapObjectKind kind) => kind switch
    {
        MapObjectKind.Input => DeviceChannelEntity.DigitalInput,
        MapObjectKind.Output => DeviceChannelEntity.DigitalOutput,
        MapObjectKind.Camera => Camera,
        MapObjectKind.Map => Map,
        MapObjectKind.Site => Site,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Loại mục bản đồ chưa có mã lưu CSDL"),
    };

    public static string Code(MapImageFormat format) => format switch
    {
        MapImageFormat.Png => "png",
        MapImageFormat.Jpeg => "jpeg",
        MapImageFormat.Bmp => "bmp",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Định dạng ảnh chưa có mã lưu CSDL"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ.</exception>
    public static MapObjectKind ParseKind(string code) =>
        Parse<MapObjectKind>(code, Code) ?? throw Unsupported("loại mục bản đồ", code);

    /// <exception cref="InvalidOperationException">Mã lạ.</exception>
    public static MapImageFormat ParseFormat(string code) =>
        Parse<MapImageFormat>(code, Code) ?? throw Unsupported("định dạng ảnh nền", code);

    public static string Code(MapKind kind) => kind switch
    {
        MapKind.Floor => MapEntity.Floor,
        MapKind.Geo => MapEntity.Geo,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Loại bản đồ chưa có mã lưu CSDL"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ.</exception>
    public static MapKind ParseMapKind(string code) =>
        Parse<MapKind>(code, Code) ?? throw Unsupported("loại bản đồ", code);

    /// <summary>Mã nền GIS — cùng khoá với VMSPro (trừ Map Server) và với hợp đồng client <c>MapBasemaps</c>.</summary>
    public static string Code(GeoBasemap basemap) => basemap switch
    {
        GeoBasemap.GoogleMap => "google_map",
        GeoBasemap.GoogleSatellite => "google_satellite",
        GeoBasemap.GoogleHybrid => "google_hybrid",
        GeoBasemap.GoogleTerrain => "google_terrain",
        GeoBasemap.OpenStreetMap => "osm",
        GeoBasemap.MapServer => "map_server",
        _ => throw new ArgumentOutOfRangeException(nameof(basemap), basemap, "Nền GIS chưa có mã lưu CSDL"),
    };

    /// <exception cref="InvalidOperationException">Mã lạ.</exception>
    public static GeoBasemap ParseBasemap(string code) =>
        Parse<GeoBasemap>(code, Code) ?? throw Unsupported("nền bản đồ GIS", code);

    private static T? Parse<T>(string code, Func<T, string> codeOf)
        where T : struct, Enum
    {
        foreach (var value in Enum.GetValues<T>())
        {
            if (codeOf(value) == code)
            {
                return value;
            }
        }

        return null;
    }

    private static InvalidOperationException Unsupported(string what, string code) =>
        new($"CSDL có {what} '{code}' mà bản này không hỗ trợ — cần cập nhật chương trình");
}

internal sealed class MapEntityConfiguration : IEntityTypeConfiguration<MapEntity>
{
    /// <summary>CHECK <c>ck_maps_geo</c> từ VMC-2 (migration <c>GeoBasemaps</c> dùng lại chuỗi này): thêm <c>geo_basemap</c> theo loại bản đồ.</summary>
    internal const string GeoCheck =
        "(kind = 'floor' AND geo_lat IS NULL AND geo_lon IS NULL AND geo_zoom IS NULL AND geo_max_zoom IS NULL AND geo_basemap IS NULL)"
        + " OR (kind = 'geo' AND image_id IS NULL AND geo_lat IS NOT NULL AND geo_lon IS NOT NULL AND geo_zoom IS NOT NULL AND geo_max_zoom IS NOT NULL"
        + " AND geo_lat BETWEEN -85.0511287798066 AND 85.0511287798066 AND geo_lon BETWEEN -180 AND 180"
        + " AND geo_max_zoom BETWEEN 2 AND 20 AND geo_zoom BETWEEN 2 AND geo_max_zoom"
        + " AND geo_basemap IN ('google_map', 'google_satellite', 'google_hybrid', 'google_terrain', 'osm', 'map_server'))";

    public void Configure(EntityTypeBuilder<MapEntity> entity)
    {
        entity.ToTable("maps", t =>
        {
            t.HasCheckConstraint("ck_maps_kind", "kind IN ('floor', 'geo')");
            // Viết rõ IS NULL / IS NOT NULL: một cột NULL làm biểu thức ra NULL và CHECK cho qua. BETWEEN chặn cả NaN (PostgreSQL xếp NaN lớn hơn mọi số)
            t.HasCheckConstraint("ck_maps_geo",
                GeoCheck);
            t.HasCheckConstraint("ck_maps_parent", "parent_id IS NULL OR parent_id <> id");
            t.HasCheckConstraint("ck_maps_sort_order", "sort_order >= 0");
        });
        entity.HasKey(e => e.Id).HasName("pk_maps");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(10);
        entity.Property(e => e.SiteId).HasColumnName("site_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.SiteId).HasConstraintName(MapEntity.SiteForeignKey).OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.ParentId).HasColumnName("parent_id");
        entity.HasIndex(e => e.ParentId).HasDatabaseName("ix_maps_parent_id");
        entity.HasOne<MapEntity>().WithMany().HasForeignKey(e => e.ParentId).HasConstraintName(MapEntity.ParentForeignKey).OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(MapDraft.MaxNameLength);
        entity.Property(e => e.NameNormalized).HasColumnName("name_normalized").HasMaxLength(MapDraft.MaxNameLength);
        // NULLS NOT DISTINCT: bản đồ chung (site null) và bản đồ gốc (cha null) cũng không được trùng tên (PostgreSQL 15+)
        entity.HasIndex(e => new { e.SiteId, e.ParentId, e.NameNormalized }).IsUnique().AreNullsDistinct(false).HasDatabaseName(MapEntity.NameUniqueIndex);
        entity.Property(e => e.SortOrder).HasColumnName("sort_order");
        entity.Property(e => e.Note).HasColumnName("note").HasMaxLength(MapDraft.MaxNoteLength);
        entity.Property(e => e.ImageId).HasColumnName("image_id");
        entity.HasIndex(e => e.ImageId).IsUnique().HasDatabaseName(MapEntity.ImageUniqueIndex);
        entity.HasOne<MapImageEntity>().WithMany().HasForeignKey(e => e.ImageId).HasConstraintName("fk_maps_map_images").OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.GeoLat).HasColumnName("geo_lat");
        entity.Property(e => e.GeoLon).HasColumnName("geo_lon");
        entity.Property(e => e.GeoZoom).HasColumnName("geo_zoom");
        entity.Property(e => e.GeoMaxZoom).HasColumnName("geo_max_zoom");
        entity.Property(e => e.GeoBasemap).HasColumnName("geo_basemap").HasMaxLength(20);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class MapImageEntityConfiguration : IEntityTypeConfiguration<MapImageEntity>
{
    public void Configure(EntityTypeBuilder<MapImageEntity> entity)
    {
        entity.ToTable("map_images", t =>
        {
            t.HasCheckConstraint("ck_map_images_format", "format IN ('png', 'jpeg', 'bmp')");
            t.HasCheckConstraint("ck_map_images_size", "width > 0 AND height > 0 AND width::bigint * height <= 40000000");
            t.HasCheckConstraint("ck_map_images_length", "byte_length BETWEEN 1 AND 20971520 AND byte_length = octet_length(data)");
        });
        entity.HasKey(e => e.Id).HasName("pk_map_images");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Format).HasColumnName("format").HasMaxLength(10);
        entity.Property(e => e.Width).HasColumnName("width");
        entity.Property(e => e.Height).HasColumnName("height");
        entity.Property(e => e.ByteLength).HasColumnName("byte_length");
        entity.Property(e => e.Sha256).HasColumnName("sha256").HasMaxLength(64);
        entity.Property(e => e.Data).HasColumnName("data");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
    }
}

internal sealed class MapItemEntityConfiguration : IEntityTypeConfiguration<MapItemEntity>
{
    public void Configure(EntityTypeBuilder<MapItemEntity> entity)
    {
        entity.ToTable("map_items", t =>
        {
            t.HasCheckConstraint("ck_map_items_object",
                "(kind IN ('DI', 'DO') AND device_id IS NOT NULL AND channel_index IS NOT NULL AND camera_id IS NULL AND target_map_id IS NULL AND site_id IS NULL)"
                + " OR (kind = 'CAM' AND camera_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND target_map_id IS NULL AND site_id IS NULL)"
                + " OR (kind = 'MAP' AND target_map_id IS NOT NULL AND target_map_id <> map_id AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL"
                + " AND site_id IS NULL)"
                + " OR (kind = 'SIT' AND site_id IS NOT NULL AND device_id IS NULL AND channel_index IS NULL AND camera_id IS NULL AND target_map_id IS NULL)");
            t.HasCheckConstraint("ck_map_items_position", "x BETWEEN 0 AND 1 AND y BETWEEN 0 AND 1");
            t.HasCheckConstraint("ck_map_items_icon", "builtin_icon IS NULL OR icon_id IS NULL");
            t.HasCheckConstraint("ck_map_items_icon_size", "icon_size BETWEEN 12 AND 96");
            t.HasCheckConstraint("ck_map_items_label_font", "label_font_size BETWEEN 5 AND 24");
            t.HasCheckConstraint("ck_map_items_label_offset", OffsetCheck("label_dx", "label_dy"));
            // Phần tử NULL làm ALL(...) ra NULL và CHECK cho qua ⇒ kiểm riêng bằng array_position
            t.HasCheckConstraint("ck_map_items_fence",
                "(fence_points IS NULL AND fence_width IS NULL AND fence_label_dx IS NULL AND fence_label_dy IS NULL)"
                + " OR (kind = 'DI' AND fence_points IS NOT NULL AND fence_width IS NOT NULL AND fence_width BETWEEN 2 AND 12"
                + " AND cardinality(fence_points) BETWEEN 4 AND 400 AND cardinality(fence_points) % 2 = 0"
                + " AND array_position(fence_points, NULL) IS NULL AND 0 <= ALL (fence_points) AND 1 >= ALL (fence_points))");
            t.HasCheckConstraint("ck_map_items_fence_label", OffsetCheck("fence_label_dx", "fence_label_dy"));
            // NULL một cột làm BETWEEN ra NULL và CHECK cho qua ⇒ kiểm IS NOT NULL riêng
            t.HasCheckConstraint("ck_map_items_camera_view",
                "(direction IS NULL AND view_angle IS NULL)"
                + " OR (kind = 'CAM' AND direction IS NOT NULL AND view_angle IS NOT NULL AND direction BETWEEN 0 AND 359 AND view_angle BETWEEN 10 AND 180)");
        });
        entity.HasKey(e => e.Id).HasName("pk_map_items");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.MapId).HasColumnName("map_id");
        entity.HasOne<MapEntity>().WithMany().HasForeignKey(e => e.MapId).HasConstraintName(MapItemEntity.MapForeignKey).OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.Kind).HasColumnName("kind").HasMaxLength(3);
        entity.Property(e => e.DeviceId).HasColumnName("device_id");
        entity.Property(e => e.ChannelIndex).HasColumnName("channel_index");
        entity.HasIndex(e => new { e.DeviceId, e.Kind, e.ChannelIndex }).HasDatabaseName("ix_map_items_channel");
        // Mục không phải kênh: device_id, channel_index NULL ⇒ PostgreSQL không kiểm khoá ngoại này (MATCH SIMPLE)
        entity.HasOne<DeviceChannelEntity>().WithMany().HasForeignKey(e => new { e.DeviceId, e.Kind, e.ChannelIndex })
            .HasConstraintName(MapItemEntity.ChannelForeignKey).OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.CameraId).HasColumnName("camera_id");
        entity.HasIndex(e => e.CameraId).HasDatabaseName("ix_map_items_camera_id");
        entity.HasOne<CameraEntity>().WithMany().HasForeignKey(e => e.CameraId).HasConstraintName(MapItemEntity.CameraForeignKey).OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.TargetMapId).HasColumnName("target_map_id");
        entity.HasIndex(e => e.TargetMapId).HasDatabaseName("ix_map_items_target_map_id");
        entity.HasOne<MapEntity>().WithMany().HasForeignKey(e => e.TargetMapId).HasConstraintName(MapItemEntity.TargetForeignKey).OnDelete(DeleteBehavior.Cascade);
        entity.Property(e => e.SiteId).HasColumnName("site_id");
        entity.HasIndex(e => e.SiteId).HasDatabaseName("ix_map_items_site_id");
        entity.HasOne<SiteEntity>().WithMany().HasForeignKey(e => e.SiteId).HasConstraintName(MapItemEntity.SiteForeignKey).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(e => new { e.MapId, e.Kind, e.DeviceId, e.ChannelIndex, e.CameraId, e.TargetMapId, e.SiteId }).IsUnique().AreNullsDistinct(false)
            .HasDatabaseName(MapItemEntity.ObjectUniqueIndex);
        entity.Property(e => e.X).HasColumnName("x");
        entity.Property(e => e.Y).HasColumnName("y");
        entity.Property(e => e.BuiltinIcon).HasColumnName("builtin_icon").HasMaxLength(50);
        entity.Property(e => e.IconId).HasColumnName("icon_id");
        entity.HasIndex(e => e.IconId).HasDatabaseName("ix_map_items_icon_id");
        entity.HasOne<MapIconEntity>().WithMany().HasForeignKey(e => e.IconId).HasConstraintName(MapItemEntity.IconForeignKey).OnDelete(DeleteBehavior.Restrict);
        entity.Property(e => e.IconSize).HasColumnName("icon_size");
        entity.Property(e => e.LabelHidden).HasColumnName("label_hidden");
        entity.Property(e => e.LabelFontSize).HasColumnName("label_font_size");
        entity.Property(e => e.LabelDx).HasColumnName("label_dx");
        entity.Property(e => e.LabelDy).HasColumnName("label_dy");
        entity.Property(e => e.FencePoints).HasColumnName("fence_points");
        entity.Property(e => e.FenceWidth).HasColumnName("fence_width");
        entity.Property(e => e.FenceLabelDx).HasColumnName("fence_label_dx");
        entity.Property(e => e.FenceLabelDy).HasColumnName("fence_label_dy");
        entity.Property(e => e.Direction).HasColumnName("direction");
        entity.Property(e => e.ViewAngle).HasColumnName("view_angle");
    }

    // Hoặc không có cả hai, hoặc có cả hai trong −1…1 (viết rõ IS NOT NULL: một cột NULL làm biểu thức ra NULL và CHECK cho qua)
    private static string OffsetCheck(string dx, string dy) =>
        $"({dx} IS NULL AND {dy} IS NULL) OR ({dx} IS NOT NULL AND {dy} IS NOT NULL AND {dx} BETWEEN -1 AND 1 AND {dy} BETWEEN -1 AND 1)";
}

internal sealed class MapSettingsEntityConfiguration : IEntityTypeConfiguration<MapSettingsEntity>
{
    public void Configure(EntityTypeBuilder<MapSettingsEntity> entity)
    {
        entity.ToTable("map_settings", t =>
        {
            t.HasCheckConstraint("ck_map_settings_single", "id = 1");
            t.HasCheckConstraint("ck_map_settings_revision", "revision >= 1");
        });
        entity.HasKey(e => e.Id).HasName("pk_map_settings");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.TileBaseUrl).HasColumnName("tile_base_url").HasMaxLength(MapGeoSettings.MaxUrlLength);
        entity.Property(e => e.Revision).HasColumnName("revision");
        entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz");
    }
}

internal sealed class MapIconEntityConfiguration : IEntityTypeConfiguration<MapIconEntity>
{
    public void Configure(EntityTypeBuilder<MapIconEntity> entity)
    {
        entity.ToTable("map_icons", t => t.HasCheckConstraint("ck_map_icons_length", "octet_length(data) BETWEEN 1 AND 131072"));
        entity.HasKey(e => e.Id).HasName("pk_map_icons");
        entity.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        entity.Property(e => e.Name).HasColumnName("name").HasMaxLength(MapIconRow.MaxNameLength);
        entity.Property(e => e.Data).HasColumnName("data");
        entity.Property(e => e.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz");
    }
}
