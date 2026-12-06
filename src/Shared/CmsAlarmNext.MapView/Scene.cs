using System.Collections.Immutable;
using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>Loại mục trên bản đồ.</summary>
public enum SceneItemKind
{
    Input,
    Output,
    Camera,

    /// <summary>Liên kết sang bản đồ khác.</summary>
    Link,

    /// <summary>Site trên bản đồ GIS (GIS-04).</summary>
    Site,
}

/// <summary>Huy hiệu ARM ở góc dưới trái biểu tượng (mục Site). Chưa rõ hiện "?", không bao giờ hiện như DISARM.</summary>
public enum SceneArm
{
    /// <summary>Không có huy hiệu.</summary>
    None,
    Unknown,
    Armed,
    Disarmed,
}

/// <summary>Khoá một mục trên bản đồ (đầu vào / đầu ra: thiết bị + số kênh; camera, liên kết: id, số 0). Bộ vẽ không hiểu nghĩa của khoá.</summary>
public readonly record struct SceneKey(SceneItemKind Kind, Guid Id, int Index);

/// <summary>Vị trí (hoặc độ lệch) chuẩn hoá theo kích thước ảnh nền: (0, 0) góc trên trái, (1, 1) góc dưới phải.</summary>
public readonly record struct MapVec(double X, double Y)
{
    public static MapVec operator +(MapVec a, MapVec b) => new(a.X + b.X, a.Y + b.Y);

    public static MapVec operator -(MapVec a, MapVec b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>Kẹp vào trong ảnh.</summary>
    public MapVec Inside() => new(Math.Clamp(X, 0, 1), Math.Clamp(Y, 0, 1));
}

/// <summary>Cách hiện một mục. Chưa rõ, mất kết nối, đã tắt, bình thường là bốn thứ khác nhau.</summary>
public enum SceneState
{
    Unknown,
    Normal,
    Active,
    Alarm,
    Disconnected,
    Disabled,
    Bypassed,
    On,
    Off,

    /// <summary>Liên kết tới bản đồ chưa có mục nào.</summary>
    Empty,

    /// <summary>Đối tượng không còn — chỉ hiện khi sửa.</summary>
    Deleted,
}

/// <summary>Nhãn tên. <paramref name="Offset"/> null = vị trí mặc định (giữa dưới biểu tượng, hoặc dưới điểm giữa hàng rào).</summary>
/// <param name="FontSize">Cỡ chữ (pt), không đổi khi phóng.</param>
public sealed record SceneLabel(string Text, bool Hidden, double FontSize, MapVec? Offset);

/// <summary>Hàng rào: đường gấp khúc vẽ thay biểu tượng.</summary>
/// <param name="Width">Độ dày (px ở 96 DPI), không đổi khi phóng.</param>
/// <param name="LabelOffset">Lệch tâm nhãn so với điểm giữa đường; null = mặc định.</param>
public sealed record SceneFence(ImmutableArray<MapVec> Points, int Width, MapVec? LabelOffset);

/// <summary>Nón góc nhìn của camera (MAP-07).</summary>
/// <param name="Direction">Độ, chiều kim đồng hồ, 0 = hướng lên (phía bắc trên GIS); 0–359.</param>
/// <param name="ViewAngle">Góc nhìn (độ), <see cref="MapLimits.MinViewAngle"/>–<see cref="MapLimits.MaxViewAngle"/>.</param>
public readonly record struct SceneCone(int Direction, int ViewAngle)
{
    /// <summary>Hướng bất kỳ về 0–359.</summary>
    public static int Normalize(double degrees)
    {
        var value = (int)Math.Round(degrees) % 360;
        return value < 0 ? value + 360 : value;
    }
}

/// <param name="Position">Tâm biểu tượng.</param>
/// <param name="Icon">Tên icon có sẵn (<see cref="IconShapes"/>) hoặc khoá icon tự thêm (<see cref="IconShapes.CustomPrefix"/>).</param>
/// <param name="IconSize">Cạnh biểu tượng (px ở 96 DPI), không đổi khi phóng.</param>
/// <param name="Badge">Số đếm hiện cạnh biểu tượng (liên kết: số mục bất thường); 0 = không hiện.</param>
/// <param name="Cone">Nón góc nhìn — chỉ camera; null = không vẽ.</param>
/// <param name="Arm">Huy hiệu ARM (mục Site).</param>
public sealed record SceneItem(
    SceneKey Key, MapVec Position, SceneLabel Label, SceneState State, string Icon, int IconSize, SceneFence? Fence = null, int Badge = 0, SceneCone? Cone = null,
    SceneArm Arm = SceneArm.None);

/// <summary>Mọi thứ cần vẽ của một bản đồ (bất biến). Mục sau nằm trên mục trước.</summary>
public sealed class MapScene
{
    /// <summary>Kích thước nền khi bản đồ chưa có ảnh.</summary>
    public static readonly SizeF DefaultImageSize = new(1600, 1000);

    public static readonly MapScene Empty = new(SizeF.Empty, []);

    public MapScene(SizeF imageSize, ImmutableArray<SceneItem> items)
    {
        HasImage = imageSize is { Width: > 0, Height: > 0 };
        ImageSize = HasImage ? imageSize : DefaultImageSize;
        Items = items.IsDefault ? [] : items;
    }

    public bool HasImage { get; }

    /// <summary>Kích thước ảnh nền (px), luôn &gt; 0.</summary>
    public SizeF ImageSize { get; }

    public ImmutableArray<SceneItem> Items { get; }
}

/// <summary>Giới hạn của một mục — phải khớp luật của lõi (test ở <c>Server.Ui.Tests</c>).</summary>
public static class MapLimits
{
    public const int MinIconSize = 12;
    public const int MaxIconSize = 96;
    public const int DefaultIconSize = 24;
    public const double MinFontSize = 5;
    public const double MaxFontSize = 24;
    public const double DefaultFontSize = 6.75;
    public const int MinFencePoints = 2;
    public const int MaxFencePoints = 200;
    public const int MinFenceWidth = 2;
    public const int MaxFenceWidth = 12;
    public const int DefaultFenceWidth = 4;
    public const int MaxItems = 2000;
    public const int MinViewAngle = 10;
    public const int MaxViewAngle = 180;
    public const int DefaultViewAngle = 60;

    /// <summary>Bán kính nón góc nhìn so với cạnh biểu tượng (px màn hình, không đổi khi phóng).</summary>
    public const float ConeRadiusRatio = 3.5f;
}
