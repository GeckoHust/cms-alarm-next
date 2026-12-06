using System.Drawing;

namespace CmsAlarmNext.MapView;

/// <summary>
/// Icon có sẵn vẽ bằng đường (cùng bộ với CMS cũ <c>MapIconLibrary</c>, thêm <c>map</c> cho liên kết) — sắc nét ở mọi cỡ. Toạ độ trong khung 100 × 100, đĩa tròn tâm 50, 50 bán kính 46.
/// </summary>
public static class IconShapes
{
    /// <summary>Đầu khoá icon PNG tự thêm — mặt vẽ giữ ảnh.</summary>
    public const string CustomPrefix = "custom:";

    /// <summary>Hình của dấu cụm (GIS-03).</summary>
    public const string ClusterIcon = "cluster";

    private static readonly Dictionary<string, Action<Pen>> Shapes = new(StringComparer.Ordinal)
    {
        ["sensor"] = Sensor,
        ["pir"] = Pir,
        ["beam"] = Beam,
        ["door"] = Door,
        ["magnetic"] = Magnetic,
        ["smoke"] = Smoke,
        ["heat"] = Heat,
        ["vibration"] = Vibration,
        ["glass"] = Glass,
        ["panic"] = Panic,
        ["siren"] = Siren,
        ["strobe"] = Strobe,
        ["relay"] = Relay,
        ["camera"] = Camera,
        ["map"] = Map,

        // Mục Site (GIS-04) — icon mặc định theo loại, không có trong danh sách chọn của lõi
        ["site"] = Site,

        // Dấu cụm trên bản đồ GIS (GIS-03) — không phải icon người dùng chọn được (danh sách chọn lấy từ lõi)
        [ClusterIcon] = Cluster,
    };

    public static IReadOnlyCollection<string> Names => Shapes.Keys;

    public static bool IsCustom(string icon)
    {
        ArgumentNullException.ThrowIfNull(icon);
        return icon.StartsWith(CustomPrefix, StringComparison.Ordinal);
    }

    /// <summary>Icon mặc định theo loại mục.</summary>
    public static string DefaultOf(SceneItemKind kind) => kind switch
    {
        SceneItemKind.Output => "relay",
        SceneItemKind.Camera => "camera",
        SceneItemKind.Link => "map",
        SceneItemKind.Site => "site",
        _ => "sensor",
    };

    /// <summary>Vẽ hình trong đĩa. Tên lạ ⇒ false, không vẽ gì.</summary>
    /// <param name="bounds">Khung vuông của biểu tượng.</param>
    /// <param name="color">Màu nét.</param>
    /// <param name="back">Màu đĩa (vài icon khoét nền).</param>
    public static bool Draw(IMapCanvas canvas, string icon, RectangleF bounds, Color color, Color back)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(icon);
        if (!Shapes.TryGetValue(icon, out var shape))
        {
            return false;
        }

        shape(new Pen(canvas, bounds, color, back));
        return true;
    }

    private static void Sensor(Pen p)
    {
        p.FillEllipse(40, 40, 20, 20);
        p.Arc(26, 26, 48, 48, -45, 90);
        p.Arc(26, 26, 48, 48, 135, 90);
    }

    private static void Pir(Pen p)
    {
        p.FillEllipse(20, 40, 20, 20);
        p.Arc(30, 30, 30, 40, -60, 120);
        p.Arc(30, 20, 46, 60, -55, 110);
        p.Arc(30, 12, 60, 76, -50, 100);
    }

    private static void Beam(Pen p)
    {
        p.FillRectangle(18, 30, 12, 40);
        p.FillRectangle(70, 30, 12, 40);
        p.Line(5, true, (34, 42), (66, 42));
        p.Line(5, true, (34, 58), (66, 58));
    }

    private static void Door(Pen p)
    {
        p.Rectangle(30, 22, 30, 56, 6);
        p.FillEllipse(50, 47, 7, 7);
        p.FillRectangle(66, 38, 8, 24);
    }

    private static void Magnetic(Pen p)
    {
        p.FillRectangle(22, 34, 24, 26);
        p.FillRectangle(54, 34, 24, 26);
        p.Line(5, false, (28, 60), (28, 74));
        p.Line(5, false, (40, 60), (40, 74));
        p.EraseRectangle(54, 45, 24, 4);
        p.EraseRectangle(26, 45, 16, 4);
    }

    private static void Smoke(Pen p)
    {
        p.FillEllipse(22, 44, 26, 24);
        p.FillEllipse(36, 32, 30, 30);
        p.FillEllipse(54, 44, 26, 24);
        p.FillRectangle(35, 52, 32, 16);
    }

    private static void Heat(Pen p)
    {
        p.Line(6, false, (50, 34), (50, 58));
        p.Arc(42, 18, 16, 16, 180, 180, 6);
        p.Line(6, false, (42, 26), (42, 54));
        p.Line(6, false, (58, 26), (58, 54));
        p.Arc(36, 52, 28, 28, -55, 290, 6);
        p.FillEllipse(41, 57, 18, 18);
    }

    private static void Vibration(Pen p) => p.Line(7, false, (18, 50), (28, 50), (35, 30), (45, 70), (55, 30), (65, 70), (72, 50), (82, 50));

    private static void Glass(Pen p)
    {
        p.Rectangle(26, 26, 48, 48, 6);
        p.Line(4, false, (50, 26), (46, 44), (56, 52), (50, 74));
        p.Line(4, false, (46, 44), (26, 48));
        p.Line(4, false, (56, 52), (74, 46));
    }

    private static void Panic(Pen p)
    {
        p.Line(11, false, (50, 26), (50, 56));
        p.FillEllipse(43, 64, 14, 14);
    }

    private static void Siren(Pen p)
    {
        p.FillPolygon((22, 42), (34, 42), (50, 28), (50, 72), (34, 58), (22, 58));
        p.Arc(46, 38, 16, 24, -60, 120);
        p.Arc(46, 28, 30, 44, -55, 110);
    }

    private static void Strobe(Pen p)
    {
        p.FillPie(32, 36, 36, 36, 180, 180);
        p.FillRectangle(30, 54, 40, 10);
        p.Line(5, false, (50, 16), (50, 26));
        p.Line(5, false, (26, 26), (32, 34));
        p.Line(5, false, (74, 26), (68, 34));
        p.Line(5, false, (16, 46), (25, 48));
        p.Line(5, false, (84, 46), (75, 48));
    }

    private static void Relay(Pen p)
    {
        p.Arc(27, 29, 46, 46, -55, 290);
        p.Line(7, false, (50, 22), (50, 50));
    }

    private static void Camera(Pen p)
    {
        p.FillRectangle(18, 36, 44, 30);
        p.FillPolygon((62, 44), (82, 34), (82, 68), (62, 58));
        p.EraseEllipse(31, 42, 18, 18);
    }

    private static void Map(Pen p)
    {
        p.Line(6, false, (24, 34), (41, 26), (59, 34), (76, 26), (76, 66), (59, 74), (41, 66), (24, 74), (24, 34));
        p.Line(5, false, (41, 26), (41, 66));
        p.Line(5, false, (59, 34), (59, 74));
    }

    // Toà nhà: mái tam giác, thân, cửa
    private static void Site(Pen p)
    {
        p.FillPolygon((18, 50), (50, 22), (82, 50));
        p.FillRectangle(28, 48, 44, 30);
        p.EraseRectangle(44, 60, 12, 18);
    }

    private static void Cluster(Pen p)
    {
        p.FillEllipse(22, 24, 24, 24);
        p.FillEllipse(54, 24, 24, 24);
        p.FillEllipse(38, 52, 24, 24);
    }

    /// <summary>Bút vẽ trong khung 100 × 100, co về khung thật.</summary>
    private readonly struct Pen(IMapCanvas canvas, RectangleF bounds, Color color, Color back)
    {
        private readonly float _scale = bounds.Width / 100f;

        public void Line(float width, bool dashed, params ReadOnlySpan<(float X, float Y)> points) => canvas.DrawLines(Points(points), color, width * _scale, dashed);

        public void FillPolygon(params ReadOnlySpan<(float X, float Y)> points) => canvas.FillPolygon(Points(points), color);

        public void Arc(float x, float y, float w, float h, float start, float sweep, float width = 7) => canvas.DrawArc(Rect(x, y, w, h), start, sweep, color, width * _scale);

        public void FillPie(float x, float y, float w, float h, float start, float sweep) => canvas.FillPie(Rect(x, y, w, h), start, sweep, color);

        public void Rectangle(float x, float y, float w, float h, float width) => canvas.DrawRectangle(Rect(x, y, w, h), color, width * _scale, false);

        public void FillRectangle(float x, float y, float w, float h) => canvas.FillRectangle(Rect(x, y, w, h), color);

        public void EraseRectangle(float x, float y, float w, float h) => canvas.FillRectangle(Rect(x, y, w, h), back);

        public void FillEllipse(float x, float y, float w, float h) => canvas.FillEllipse(Rect(x, y, w, h), color);

        public void EraseEllipse(float x, float y, float w, float h) => canvas.FillEllipse(Rect(x, y, w, h), back);

        private RectangleF Rect(float x, float y, float w, float h) => new(bounds.X + (x * _scale), bounds.Y + (y * _scale), w * _scale, h * _scale);

        private PointF[] Points(ReadOnlySpan<(float X, float Y)> points)
        {
            var result = new PointF[points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                result[i] = new PointF(bounds.X + (points[i].X * _scale), bounds.Y + (points[i].Y * _scale));
            }

            return result;
        }
    }
}
