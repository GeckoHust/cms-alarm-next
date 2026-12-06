using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Nhãn tên của một mục. <paramref name="Offset"/> null = vị trí mặc định (giữa, ngay dưới biểu tượng).</summary>
/// <param name="Hidden">Ẩn nhãn khi xem; rê chuột vẫn hiện tên, khi sửa hiện mờ.</param>
/// <param name="FontSize">Cỡ chữ (pt).</param>
public sealed record MapLabel(bool Hidden, double FontSize, MapOffset? Offset)
{
    public const double DefaultFontSize = 6.75;
    public const double MinFontSize = 5;
    public const double MaxFontSize = 24;

    public static MapLabel Default { get; } = new(false, DefaultFontSize, null);

    public bool IsValid => FontSize is >= MinFontSize and <= MaxFontSize && Offset is null or { IsValid: true };
}

/// <summary>
/// Hàng rào cảm biến: đường gấp khúc gắn một đầu vào. Mục có hàng rào thì vẽ hàng rào thay biểu tượng (như CMS cũ); bỏ hàng rào thì biểu tượng hiện lại ở vị trí của mục.
/// </summary>
/// <param name="LabelOffset">Lệch nhãn so với điểm giữa đường; null = mặc định.</param>
public sealed record MapFence(ValueList<MapPoint> Points, int Width, MapOffset? LabelOffset)
{
    public const int DefaultWidth = 4;
    public const int MinWidth = 2;
    public const int MaxWidth = 12;
    public const int MinPoints = 2;
    public const int MaxPoints = 200;
}

/// <summary>Hướng nhìn của camera trên bản đồ (MAP-07): vẽ thành nón góc nhìn.</summary>
/// <param name="Direction">Độ, theo chiều kim đồng hồ, 0 = hướng lên (phía bắc trên GIS); 0–359.</param>
/// <param name="ViewAngle">Góc nhìn (độ), 10–180.</param>
public sealed record MapCameraView(int Direction, int ViewAngle)
{
    public const int DefaultViewAngle = 60;
    public const int MinViewAngle = 10;
    public const int MaxViewAngle = 180;

    public bool IsValid => Direction is >= 0 and <= 359 && ViewAngle is >= MinViewAngle and <= MaxViewAngle;

    /// <summary>Hướng bất kỳ (kể cả âm / ≥ 360) về 0–359.</summary>
    public static int NormalizeDirection(double degrees)
    {
        var value = (int)Math.Round(degrees) % 360;
        return value < 0 ? value + 360 : value;
    }
}

/// <summary>Một mục trên bản đồ. Mỗi đối tượng tối đa một mục trên một bản đồ; được đặt trên nhiều bản đồ.</summary>
/// <param name="Position"><b>Tâm</b> biểu tượng (CMS cũ lưu góc trên trái).</param>
/// <param name="IconKey">Trống = icon mặc định theo loại; xem <see cref="MapIconKeys"/>.</param>
/// <param name="IconSize">Cạnh biểu tượng (px ở 96 DPI), không đổi khi phóng to.</param>
/// <param name="Fence">Chỉ đầu vào.</param>
public sealed record MapItem(MapObject Object, MapPoint Position, string IconKey, int IconSize, MapLabel Label, MapFence? Fence)
{
    public const int DefaultIconSize = 24;
    public const int MinIconSize = 12;
    public const int MaxIconSize = 96;

    public static MapItem Create(MapObject item, MapPoint position) => new(item, position, string.Empty, DefaultIconSize, MapLabel.Default, null);

    /// <summary>Chỉ camera; null = không vẽ nón góc nhìn (MAP-07).</summary>
    public MapCameraView? CameraView { get; init; }
}
