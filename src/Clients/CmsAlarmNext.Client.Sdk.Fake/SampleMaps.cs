using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;
using Wall = CmsAlarmNext.Client.Sdk.Fake.FloorPlanImage.Wall;

namespace CmsAlarmNext.Client.Sdk.Fake;

/// <summary>
/// Bản đồ MẪU cho tab Bản đồ trực ban (TB-10), khớp site / thiết bị của <see cref="SampleWorld"/>. Đủ ca để soát: cây hai cấp, cùng đầu vào trên bản đồ cha và con
/// (nhảy tới bản đồ sâu nhất), liên kết có số, hàng rào, nón camera, icon tự thêm, đủ trạng thái (kể cả "?" do Server không gửi), ảnh nền lỗi mạng hai lần đầu.
/// </summary>
public static class SampleMaps
{
    public const long CatalogVersion = 1;

    public static readonly Guid Overview = Id(0x3a90, 1);
    public static readonly Guid Store1 = Id(0x3a90, 2);
    public static readonly Guid Store2 = Id(0x3a90, 3);
    public static readonly Guid Office = Id(0x3a90, 4);

    /// <summary>Bản đồ GIS "Toàn quốc" (GIS-05): mục Site các site mẫu — vài site Hà Nội sát nhau để thấy gom cụm.</summary>
    public static readonly Guid Nationwide = Id(0x3a90, 5);

    /// <summary>Đầu vào đặt thẳng trên GIS, sát site Thanh Xuân (chung cụm khi xa) — "Thử báo động" ⇒ tự chuyển sang GIS.</summary>
    public static readonly MapObjectRef TellerPanic = MapObjectRef.Input(SampleWorld.DeviceId(12), 1);

    /// <summary>Ghi công dữ liệu nền (OpenStreetMap) — Map Server dựng ô từ dữ liệu OSM.</summary>
    public const string Attribution = "© OpenStreetMap contributors";

    /// <summary>Vị trí (vĩ, kinh độ) của mục Site trên "Toàn quốc".</summary>
    public static IReadOnlyList<(SiteKey Site, double Latitude, double Longitude)> SitePlaces { get; } =
    [
        (SampleWorld.LongBien, 21.0450, 105.8750),
        (SampleWorld.CauGiay, 21.0075, 105.7990),
        (SampleWorld.HoaSen, 21.0465, 105.8010),
        (SampleWorld.DongDa, 21.0055, 105.8230),
        (SampleWorld.ThanhXuan, 20.9945, 105.8090),
        (SampleWorld.MyDinh, 21.0285, 105.7780),
        (SampleWorld.QuangMinh, 21.1950, 105.7700),
        (SampleWorld.BacNinh, 21.1430, 106.1560),
        (SampleWorld.HungYen, 20.9300, 106.0550),
        (SampleWorld.HaiPhong, 20.8440, 106.6880),
        (SampleWorld.DaNang, 16.0590, 108.2100),
    ];

    /// <summary>Ảnh nền của "Kho 2" — lỗi mạng ở <see cref="FlakyImageFailures"/> lần tải đầu.</summary>
    public static readonly Guid FlakyImage = Id(0x1a6e, 3);

    public const int FlakyImageFailures = 2;

    public static readonly Guid CustomIcon = Id(0x1c0e, 1);

    /// <summary>"Cửa cuốn 1 (DI1)" — có trên cả Tổng thể và Kho 1.</summary>
    public static readonly MapObjectRef RollerDoor1 = MapObjectRef.Input(SampleWorld.DeviceId(2), 0);

    public static readonly MapObjectRef BrokenGlass2 = MapObjectRef.Input(SampleWorld.DeviceId(3), 3);
    public static readonly MapObjectRef LobbyMotion = MapObjectRef.Input(SampleWorld.DeviceId(4), 2);

    private static readonly Guid Device2 = SampleWorld.DeviceId(2);
    private static readonly Guid Device3 = SampleWorld.DeviceId(3);
    private static readonly Guid Device4 = SampleWorld.DeviceId(4);

    /// <param name="tileBaseUrl">Địa chỉ Map Server mẫu (<c>Client:MapServerUrl</c>); null = chưa cấu hình (client không tải nền).</param>
    public static MapCatalogDto Catalog(string? tileBaseUrl = null)
    {
        var siteNames = SampleWorld.Create(DateTimeOffset.UnixEpoch).Sites.ToDictionary(s => s.Site, s => s.Name);
        return new(CatalogVersion,
    [
        new(Overview, null, "Kho Long Biên — Tổng thể", 0, MapKind.Floor, SampleWorld.LongBien.Value, Id(0x1a6e, 1), 1600, 1000,
        [
            Link(Store1, "Kho 1", 0.30, 0.42),
            Link(Store2, "Kho 2", 0.72, 0.42),
            Item(RollerDoor1, "Cửa cuốn 1 (DI1)", 0.30, 0.86),
            Item(MapObjectRef.Camera(Id(0xca3e, 1)), "Camera cổng", 0.50, 0.93) with { CameraView = new(0, 70) },
        ]),
        new(Store1, Overview, "Kho 1", 0, MapKind.Floor, SampleWorld.LongBien.Value, Id(0x1a6e, 2), 1600, 1000,
        [
            Item(RollerDoor1, "Cửa cuốn 1 (DI1)", 0.20, 0.90),
            Item(MapObjectRef.Input(Device2, 1), "Cửa cuốn 2 (DI2)", 0.62, 0.90),
            Item(MapObjectRef.Input(Device2, 2), "Hồng ngoại kho 1 (DI3)", 0.45, 0.45),
            Item(MapObjectRef.Input(Device2, 3), "Hàng rào sau (DI4)", 0.5, 0.08) with
            {
                Fence = new([new(0.08, 0.08), new(0.5, 0.08), new(0.92, 0.08)], 5, null),
            },
            Item(MapObjectRef.Output(Device2, 0), "Còi kho 1 (DO1)", 0.88, 0.55),
            Item(MapObjectRef.Camera(Id(0xca3e, 2)), "Camera kho 1", 0.10, 0.20) with { CameraView = new(135, 60) },
        ]),
        new(Store2, Overview, "Kho 2", 1, MapKind.Floor, SampleWorld.LongBien.Value, FlakyImage, 1200, 900,
        [
            Item(MapObjectRef.Input(Device3, 0), "Cửa kho 2 (DI1)", 0.50, 0.88),
            Item(MapObjectRef.Input(Device3, 1), "Hồng ngoại kho 2 (DI2)", 0.30, 0.40),
            Item(BrokenGlass2, "Kính vỡ kho 2 (DI4)", 0.78, 0.30),
            Item(MapObjectRef.Camera(Id(0xca3e, 3)), "Camera kho 2", 0.88, 0.85) with
            {
                IconKey = "custom:" + CustomIcon.ToString("N", CultureInfo.InvariantCulture),
                CameraView = new(300, 50),
            },
        ]),
        new(Office, null, "Văn phòng Cầu Giấy — Tầng 1", 1, MapKind.Floor, SampleWorld.CauGiay.Value, Id(0x1a6e, 4), 1600, 1000,
        [
            Item(MapObjectRef.Input(Device4, 0), "Cửa chính (DI1)", 0.50, 0.90),
            Item(MapObjectRef.Input(Device4, 1), "Cửa sau (DI2)", 0.90, 0.20),
            Item(LobbyMotion, "Hồng ngoại sảnh (DI3)", 0.40, 0.60),
            Item(MapObjectRef.Camera(Id(0xca3e, 4)), "Camera sảnh", 0.15, 0.80) with { CameraView = new(45, 90) },
        ]),
        new(Nationwide, null, "Toàn quốc", 2, MapKind.Geo, null, null, 0, 0,
        [
            .. SitePlaces.Select(p => Geo(MapObjectRef.Site(p.Site.Value), siteNames.GetValueOrDefault(p.Site, string.Empty), p.Latitude, p.Longitude) with { IconSize = 32 }),
            Geo(TellerPanic, "Nút khẩn quầy giao dịch (DI2)", 20.9949, 105.8097),
            Geo(MapObjectRef.Camera(Id(0xca3e, 5)), "Camera ngã tư Mỹ Đình", 21.0300, 105.7760) with { CameraView = new(200, 80) },
        ],
        new MapGeoViewDto(18.5, 106.5, 6, 18, MapBasemaps.GoogleMap)),
    ], tileBaseUrl is null ? null : new MapGeoSettingsDto(tileBaseUrl, Attribution));
    }

    /// <summary>Trạng thái nền (khi không báo động). Camera kho 2 cố ý vắng ⇒ client phải hiện "?".</summary>
    public static IReadOnlyDictionary<MapObjectRef, MapPointState> BaseStates() => new Dictionary<MapObjectRef, MapPointState>
    {
        [RollerDoor1] = MapPointState.Normal,
        [MapObjectRef.Input(Device2, 1)] = MapPointState.Active,
        [MapObjectRef.Input(Device2, 2)] = MapPointState.Normal,
        [MapObjectRef.Input(Device2, 3)] = MapPointState.Normal,
        [MapObjectRef.Output(Device2, 0)] = MapPointState.On,
        [MapObjectRef.Camera(Id(0xca3e, 1))] = MapPointState.Normal,
        [MapObjectRef.Camera(Id(0xca3e, 2))] = MapPointState.Normal,
        [MapObjectRef.Input(Device3, 0)] = MapPointState.Normal,
        [MapObjectRef.Input(Device3, 1)] = MapPointState.Bypassed,
        [BrokenGlass2] = MapPointState.Normal,
        [MapObjectRef.Input(Device4, 0)] = MapPointState.Normal,
        [MapObjectRef.Input(Device4, 1)] = MapPointState.Disabled,
        [LobbyMotion] = MapPointState.Normal,
        [MapObjectRef.Camera(Id(0xca3e, 4))] = MapPointState.Disconnected,
        [TellerPanic] = MapPointState.Normal,
        [MapObjectRef.Camera(Id(0xca3e, 5))] = MapPointState.Normal,
    };

    /// <summary>Báo động bản đồ có sẵn lúc mở (khớp các vụ của <see cref="SampleWorld"/>).</summary>
    public static IReadOnlyList<(MapObjectRef Input, int Priority)> InitialAlarms() =>
    [
        (RollerDoor1, 4),
        (BrokenGlass2, 2),
        (LobbyMotion, 3),
    ];

    /// <summary>Ảnh nền PNG của một bản đồ mẫu; null = không có ảnh này.</summary>
    public static byte[]? Image(Guid imageId)
    {
        var map = Catalog().Maps.FirstOrDefault(m => m.ImageId == imageId);
        return map is null ? null : FloorPlanImage.Create(map.ImageWidth, map.ImageHeight, Walls(map.Id));
    }

    /// <summary>Ảnh icon tự thêm (ô vuông có khung).</summary>
    public static byte[]? Icon(Guid iconId) => iconId == CustomIcon
        ? FloorPlanImage.Create(48, 48, [new(0, 0, 1, 0), new(0, 1, 1, 1), new(0, 0, 0, 1), new(1, 0, 1, 1), new(0.25, 0.5, 0.75, 0.5)], 6)
        : null;

    private static IEnumerable<Wall> Walls(Guid mapId)
    {
        // Khung ngoài
        IEnumerable<Wall> frame = [new(0.03, 0.04, 0.97, 0.04), new(0.03, 0.96, 0.97, 0.96), new(0.03, 0.04, 0.03, 0.96), new(0.97, 0.04, 0.97, 0.96)];
        IEnumerable<Wall> inner = mapId == Overview
            ? [new(0.50, 0.04, 0.50, 0.75), new(0.03, 0.75, 0.40, 0.75), new(0.60, 0.75, 0.97, 0.75)]
            : mapId == Office
                ? [new(0.30, 0.04, 0.30, 0.45), new(0.03, 0.45, 0.70, 0.45), new(0.70, 0.04, 0.70, 0.60), new(0.70, 0.75, 0.97, 0.75)]
                : [new(0.03, 0.30, 0.25, 0.30), new(0.75, 0.04, 0.75, 0.50), new(0.40, 0.65, 0.97, 0.65)];
        return frame.Concat(inner);
    }

    private static MapItemDto Item(MapObjectRef target, string name, double x, double y) =>
        new(target, new(x, y), name, string.Empty, 24, new MapLabelDto(false, 6.75, null));

    // Vị trí GIS: Web Mercator chuẩn hoá (cùng phép chiếu với lõi / GMap)
    private static MapItemDto Geo(MapObjectRef target, string name, double latitude, double longitude)
    {
        var lat = latitude * Math.PI / 180;
        var x = (longitude + 180) / 360;
        var y = (1 - (Math.Log(Math.Tan(lat) + (1 / Math.Cos(lat))) / Math.PI)) / 2;
        return Item(target, name, x, y);
    }

    private static MapItemDto Link(Guid mapId, string name, double x, double y) =>
        Item(MapObjectRef.Map(mapId), name, x, y) with { IconSize = 32 };

    private static Guid Id(int kind, int n) =>
        Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"{kind:x8}-0000-4000-8000-{n:x12}"));
}
