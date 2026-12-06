using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Maps;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Bản đồ mẫu cho <c>--no-db</c> (MAP-04), dựng trên thiết bị / camera mẫu: bản đồ tổng thể có liên kết, toà nhà hai tầng, kho chưa có ảnh. Có sẵn hàng rào, nhãn dời / ẩn, mục trỏ
/// camera đã tháo, để thấy đủ các cách hiện. Ảnh nền vẽ bằng mã, nằm trong bộ nhớ. Bản đồ GIS "Toàn quốc" (GIS-03): liên kết ở Hà Nội / Đà Nẵng, mục ở TP.HCM, vài mục sát
/// nhau để thấy gom cụm và xoè cụm; nền lấy từ Map Server của máy dev (<see cref="MapGeoSettings.SuggestedUrl"/>).
/// </summary>
internal static class DemoMaps
{
    // Vẽ một lần cho cả tiến trình
    private static readonly Lazy<MapImageContent> Campus = new(() => Draw(1800, 1100, DrawCampus));
    private static readonly Lazy<MapImageContent> Floor1 = new(() => Draw(1600, 1000, g => DrawFloor(g, "Tầng 1", ["Sảnh", "Văn phòng", "Phòng máy chủ", "Kho tạm"])));
    private static readonly Lazy<MapImageContent> Floor2 = new(() => Draw(1600, 1000, g => DrawFloor(g, "Tầng 2", ["Hành lang", "Phòng họp", "Giám đốc", "Kế toán"])));

    public static MapStores CreateStores(IDeviceCatalog devices, ICameraCatalog cameras)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(cameras);

        // Cùng cách chọn với luật mẫu: DI0 và DI4 của các thiết bị này có luật tích nhấp nháy bản đồ
        var usable = devices.GetDevices().Where(d => !d.Deleted && d.Settings.Enabled).Take(6).ToList();
        var cameraByName = cameras.GetCameras().GroupBy(c => c.Settings.Name).ToDictionary(g => g.Key, g => g.First().Id);
        var site = usable.Count > 0 ? usable[0].Settings.SiteId : null;
        var disabled = devices.GetDevices().FirstOrDefault(d => !d.Deleted && !d.Settings.Enabled)?.Id;
        var (campusId, buildingId, floor1Id, floor2Id, warehouseId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var nationId = Guid.NewGuid();
        // GIS-04: site đặt trên bản đồ GIS — site của "Toà A" trước (nhấp đúp mở mặt bằng), rồi các site khác
        var sites = devices.GetSites().OrderBy(s => s.Id != site).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Take(3).ToList();

        MapItem? Input(int device, int index, double x, double y, string icon = "", MapFence? fence = null) =>
            device < usable.Count ? Item(MapObject.Input(usable[device].Id, index), x, y, icon) with { Fence = fence } : null;
        MapItem? Output(int device, int index, double x, double y, string icon) =>
            device < usable.Count ? Item(MapObject.Output(usable[device].Id, index), x, y, icon) : null;
        // Hướng camera (MAP-07): độ, chiều kim đồng hồ, 0 = lên; null = không vẽ nón
        MapItem? Camera(string name, double x, double y, int? direction = null, int angle = MapCameraView.DefaultViewAngle) =>
            cameraByName.TryGetValue(name, out var id)
                ? Item(MapObject.Camera(id), x, y) with { CameraView = direction is { } d ? new MapCameraView(d, angle) : null }
                : null;
        MapItem Link(Guid map, double x, double y) => Item(MapObject.Map(map), x, y) with { IconSize = 36, Label = MapLabel.Default with { FontSize = 9 } };
        MapItem? At(MapItem? item, double latitude, double longitude) =>
            item is null ? null : item with { Position = WebMercator.ToPoint(latitude, longitude) };
        MapItem? Site(int index, double latitude, double longitude) =>
            index < sites.Count ? At(Item(MapObject.Site(sites[index].Id), 0, 0) with { IconSize = 32 }, latitude, longitude) : null;

        MapRow[] maps =
        [
            Map(campusId, "Tổng thể", null, null, 0, Campus.Value.Info,
            [
                Link(buildingId, 0.30, 0.42),
                Link(warehouseId, 0.72, 0.40),
                Camera("Cổng chính", 0.46, 0.90, 0, 70),
                Camera("Sân sau", 0.52, 0.12, 180),
                Camera("Bãi xe", 0.84, 0.78, 300, 90),
                // Hàng rào có luật tích nhấp nháy (DI0), hàng rào chưa có (DI2, nhãn đã dời)
                Input(0, 0, 0.10, 0.50, "beam", Fence(5, null, (0.06, 0.92), (0.06, 0.30), (0.10, 0.08), (0.30, 0.06))),
                Input(0, 2, 0.94, 0.50, "beam", Fence(MapFence.DefaultWidth, new MapOffset(-0.07, 0), (0.94, 0.92), (0.94, 0.45), (0.94, 0.08), (0.70, 0.06))),
                Input(3, 4, 0.40, 0.88, "panic"),
                Output(3, 0, 0.36, 0.80, "siren"),
            ]),
            Map(buildingId, "Toà A", site, null, 0, null, [Link(floor1Id, 0.3, 0.5), Link(floor2Id, 0.7, 0.5)]),
            Map(floor1Id, "Tầng 1", site, buildingId, 0, Floor1.Value.Info,
            [
                Input(1, 0, 0.50, 0.93, "door"),
                Input(1, 1, 0.08, 0.40, "door"),
                Input(1, 3, 0.25, 0.60, "pir"),
                Input(1, 4, 0.60, 0.75, "panic"),
                Input(1, 5, 0.80, 0.25, "magnetic"),
                Output(1, 0, 0.50, 0.50, "siren"),
                Output(1, 1, 0.54, 0.50, "strobe"),
                Camera("Trụ sở — tầng 1", 0.15, 0.15, 135),
                Camera("Trụ sở — tầng 5", 0.85, 0.15),
                Camera("Camera đã tháo", 0.85, 0.60),
            ]),
            Map(floor2Id, "Tầng 2", site, buildingId, 1, Floor2.Value.Info,
            [
                Input(2, 0, 0.50, 0.93, "door") is { } door ? door with { Label = new MapLabel(false, 8.25, new MapOffset(0.05, -0.04)) } : null,
                Input(2, 3, 0.30, 0.30, "pir") is { } hidden ? hidden with { Label = MapLabel.Default with { Hidden = true } } : null,
                Input(2, 4, 0.70, 0.75, "panic"),
                Output(2, 0, 0.48, 0.48, "siren"),
                Camera("Trụ sở — tầng 2", 0.15, 0.15),
                Camera("Bãi xe", 0.85, 0.15),
                disabled is { } off ? Item(MapObject.Input(off, 0), 0.85, 0.80, "smoke") : null,
            ]),
            Map(warehouseId, "Kho (chưa có ảnh)", null, null, 1, null, [Input(4, 0, 0.30, 0.40, "door"), Input(5, 0, 0.60, 0.40, "door"), Camera("Kho — cửa 1", 0.45, 0.65)]),
            new(nationId, 1, MapDraft.CreateGeo("Toàn quốc") with
            {
                SortOrder = 2,
                Items = MapRules.Sort(new[]
                {
                    At(Link(campusId, 0, 0), 21.0285, 105.8542),
                    At(Link(warehouseId, 0, 0), 16.0544, 108.2022),
                    // Hà Nội: hai mục cách nhau vài trăm mét (gom ở zoom thấp, tách khi phóng), hai mục cách nhau ~7 m (xoè)
                    At(Input(4, 1, 0, 0, "door"), 21.0368, 105.8342),
                    At(Input(5, 1, 0, 0, "pir"), 21.0335, 105.8380),
                    At(Input(4, 2, 0, 0, "magnetic"), 21.0245, 105.8412),
                    At(Input(5, 2, 0, 0, "panic"), 21.02455, 105.84125),
                    // TP.HCM
                    At(Input(3, 1, 0, 0, "smoke"), 10.7769, 106.7009),
                    At(Camera("Cổng chính", 0, 0, 45, 80), 10.7795, 106.6990),
                    At(Output(3, 1, 0, 0, "siren"), 10.7740, 106.7040),
                    // Site (GIS-04): Hải Phòng, Nha Trang, Cần Thơ
                    Site(0, 20.8449, 106.6881),
                    Site(1, 12.2388, 109.1967),
                    Site(2, 10.0452, 105.7469),
                }.OfType<MapItem>()),
            }),
        ];
        var geo = new MapGeoSettings(MapGeoSettings.SuggestedUrl, 1);
        var store = new MemoryMapStore(MapCatalogState.Create(maps, []) with { Geo = geo }, [Campus.Value, Floor1.Value, Floor2.Value]);
        return new MapStores(store, store);
    }

    private static MapRow Map(Guid id, string name, Guid? site, Guid? parent, int order, MapImageInfo? image, IEnumerable<MapItem?> items) =>
        new(id, 1, new MapDraft(name, site, parent, order, string.Empty, image, MapRules.Sort(items.OfType<MapItem>())));

    private static MapItem Item(MapObject item, double x, double y, string icon = "") =>
        MapItem.Create(item, new MapPoint(x, y)) with { IconKey = icon.Length == 0 ? string.Empty : MapIconKeys.BuiltinKey(icon) };

    private static MapFence Fence(int width, MapOffset? label, params (double X, double Y)[] points) => new([.. points.Select(p => new MapPoint(p.X, p.Y))], width, label);

    // ───────────── Ảnh nền mẫu

    private static MapImageContent Draw(int width, int height, Action<Graphics> draw)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.FromArgb(0xF3, 0xF1, 0xEA));
            draw(graphics);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        var data = stream.ToArray();
        return new MapImageContent(new MapImageInfo(Guid.NewGuid(), MapImageFormat.Png, width, height, data.Length, Convert.ToHexStringLower(SHA256.HashData(data))), data);
    }

    private static void DrawCampus(Graphics g)
    {
        using var grass = new SolidBrush(Color.FromArgb(0xDD, 0xE8, 0xD3));
        using var road = new SolidBrush(Color.FromArgb(0xC9, 0xC9, 0xC9));
        using var building = new SolidBrush(Color.FromArgb(0xFA, 0xFA, 0xF7));
        using var wall = new Pen(Color.FromArgb(70, 80, 90), 6);
        g.FillRectangle(grass, 108, 66, 1584, 946);
        g.FillRectangle(road, 780, 660, 120, 352);
        g.FillRectangle(road, 200, 660, 1400, 90);
        foreach (var (bounds, name) in new[] { (new Rectangle(330, 270, 430, 330), "Toà A"), (new Rectangle(1080, 250, 440, 380), "Kho"), (new Rectangle(1330, 790, 300, 180), "Bãi xe") })
        {
            g.FillRectangle(building, bounds);
            g.DrawRectangle(wall, bounds);
            Text(g, name, bounds.X + 14, bounds.Y + 12, 22);
        }

        Text(g, "Cổng", 800, 1020, 20);
    }

    private static void DrawFloor(Graphics g, string title, string[] rooms)
    {
        using var wall = new Pen(Color.FromArgb(70, 80, 90), 10);
        using var thin = new Pen(Color.FromArgb(0xDD, 0xDA, 0xD0), 1);
        for (var x = 0; x < 1600; x += 50)
        {
            g.DrawLine(thin, x, 0, x, 1000);
        }

        for (var y = 0; y < 1000; y += 50)
        {
            g.DrawLine(thin, 0, y, 1600, y);
        }

        g.DrawRectangle(wall, 80, 80, 1440, 840);
        g.DrawLine(wall, 640, 80, 640, 600);
        g.DrawLine(wall, 80, 500, 480, 500);
        g.DrawLine(wall, 960, 400, 1520, 400);
        g.DrawLine(wall, 960, 550, 960, 920);
        Text(g, title, 90, 24, 26);
        Point[] places = [new(700, 700), new(110, 110), new(1000, 110), new(1000, 600)];
        for (var i = 0; i < rooms.Length; i++)
        {
            Text(g, rooms[i], places[i].X, places[i].Y, 18);
        }
    }

    private static void Text(Graphics g, string text, float x, float y, float size)
    {
        using var font = new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.FromArgb(120, 125, 130));
        g.DrawString(text, font, brush, x, y);
    }
}
