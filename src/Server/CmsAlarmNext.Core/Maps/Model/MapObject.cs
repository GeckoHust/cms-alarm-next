using System.Globalization;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Loại đối tượng đặt được lên bản đồ.</summary>
public enum MapObjectKind
{
    Input,
    Output,
    Camera,

    /// <summary>Liên kết sang bản đồ khác (toà nhà → tầng).</summary>
    Map,

    /// <summary>Site — chỉ trên bản đồ GIS (GIS-04): trạng thái gộp từ thiết bị và báo động của site.</summary>
    Site,
}

/// <summary>
/// Khoá một đối tượng trên bản đồ. Đầu vào / đầu ra: <paramref name="Id"/> = thiết bị, <paramref name="Index"/> = số kênh đếm từ 0. Camera, liên kết: <paramref name="Index"/>
/// luôn 0. Tra theo khoá này, không theo tên (CMS cũ tra theo tên thiết bị + tên kênh nên trùng tên là nhầm).
/// </summary>
public readonly record struct MapObject(MapObjectKind Kind, Guid Id, int Index)
{
    public bool IsChannel => Kind is MapObjectKind.Input or MapObjectKind.Output;

    public bool IsValid => Id != Guid.Empty && Kind switch
    {
        MapObjectKind.Input or MapObjectKind.Output => Index >= 0,
        MapObjectKind.Camera or MapObjectKind.Map or MapObjectKind.Site => Index == 0,
        _ => false,
    };

    public static MapObject Input(Guid deviceId, int index) => new(MapObjectKind.Input, deviceId, index);

    public static MapObject Output(Guid deviceId, int index) => new(MapObjectKind.Output, deviceId, index);

    public static MapObject Camera(Guid cameraId) => new(MapObjectKind.Camera, cameraId, 0);

    public static MapObject Map(Guid mapId) => new(MapObjectKind.Map, mapId, 0);

    public static MapObject Site(Guid siteId) => new(MapObjectKind.Site, siteId, 0);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Kind} {Id:N}/{Index}");
}

/// <summary>Vị trí chuẩn hoá theo kích thước ảnh nền: (0, 0) góc trên trái, (1, 1) góc dưới phải.</summary>
public readonly record struct MapPoint(double X, double Y)
{
    public bool IsInside => X is >= 0 and <= 1 && Y is >= 0 and <= 1;   // NaN so sánh luôn sai

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{X:0.####};{Y:0.####}");
}

/// <summary>Độ lệch nhãn so với vị trí mặc định, chuẩn hoá theo kích thước ảnh nền (−1…1). Lưu độ lệch để dời mục thì nhãn đi theo.</summary>
public readonly record struct MapOffset(double Dx, double Dy)
{
    public bool IsValid => Dx is >= -1 and <= 1 && Dy is >= -1 and <= 1;
}
