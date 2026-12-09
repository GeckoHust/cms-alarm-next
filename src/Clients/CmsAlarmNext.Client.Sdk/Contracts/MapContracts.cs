namespace CmsAlarmNext.Client.Sdk.Contracts;

// Hợp đồng TẠM bản đồ trực ban (kế hoạch bản đồ GIS mục 4.6, TB-10). Toạ độ chuẩn hoá theo ảnh nền (0…1); thời gian UTC; enum gửi dạng chuỗi.
// Client chỉ xem: Server gửi kèm tên đối tượng và trạng thái ĐÃ TÍNH (client không tính luật trạng thái, không tra thiết bị).

public enum MapKind
{
    /// <summary>Mặt bằng: ảnh nền + mục đặt theo toạ độ chuẩn hoá.</summary>
    Floor,

    /// <summary>Bản đồ GIS: nền ô từ Map Server (GIS-05).</summary>
    Geo,
}

public enum MapObjectKind
{
    Input,
    Output,
    Camera,

    /// <summary>Liên kết sang bản đồ khác.</summary>
    Map,

    /// <summary>Site — chỉ trên bản đồ GIS.</summary>
    Site,
}

/// <summary>Khoá đối tượng trên bản đồ: đầu vào / đầu ra = thiết bị + số kênh (từ 0); còn lại số 0. Tra theo khoá, không theo tên.</summary>
public readonly record struct MapObjectRef(MapObjectKind Kind, Guid Id, int Index)
{
    public static MapObjectRef Input(Guid deviceId, int index) => new(MapObjectKind.Input, deviceId, index);

    public static MapObjectRef Output(Guid deviceId, int index) => new(MapObjectKind.Output, deviceId, index);

    public static MapObjectRef Camera(Guid cameraId) => new(MapObjectKind.Camera, cameraId, 0);

    public static MapObjectRef Map(Guid mapId) => new(MapObjectKind.Map, mapId, 0);

    public static MapObjectRef Site(Guid siteId) => new(MapObjectKind.Site, siteId, 0);
}

/// <summary>Vị trí / độ lệch chuẩn hoá theo ảnh nền.</summary>
public readonly record struct MapPointDto(double X, double Y);

/// <param name="Offset">null = vị trí mặc định (giữa, dưới biểu tượng).</param>
/// <param name="FontSize">Cỡ chữ (pt).</param>
public sealed record MapLabelDto(bool Hidden, double FontSize, MapPointDto? Offset);

/// <summary>Hàng rào (chỉ đầu vào): vẽ đường gấp khúc thay biểu tượng.</summary>
public sealed record MapFenceDto(IReadOnlyList<MapPointDto> Points, int Width, MapPointDto? LabelOffset);

/// <summary>Hướng camera: độ theo chiều kim đồng hồ, 0 = hướng lên; góc nhìn (độ).</summary>
public sealed record MapCameraViewDto(int Direction, int ViewAngle);

/// <param name="Position">Tâm biểu tượng.</param>
/// <param name="Name">Tên hiển thị Server đã tra (kênh, camera, bản đồ con…); trống = client ghi tên mặc định.</param>
/// <param name="IconKey">Trống = mặc định theo loại; <c>builtin:&lt;tên&gt;</c>; <c>custom:&lt;id N&gt;</c> (ảnh lấy qua <see cref="IMapApi.GetIconAsync"/>).</param>
/// <param name="IconSize">Cạnh biểu tượng (px ở 96 DPI).</param>
public sealed record MapItemDto(
    MapObjectRef Object,
    MapPointDto Position,
    string Name,
    string IconKey,
    int IconSize,
    MapLabelDto Label,
    MapFenceDto? Fence = null,
    MapCameraViewDto? CameraView = null);

/// <param name="ParentId">Bản đồ cha; null = gốc.</param>
/// <param name="SiteId">Site của bản đồ; null = bản đồ chung.</param>
/// <param name="ImageId">Ảnh nền (<see cref="IMapApi.GetImageAsync"/>); null = không có ảnh.</param>
/// <param name="ImageWidth">Kích thước ảnh <b>đã xoay theo EXIF</b> (px) — dựng cảnh được khi ảnh chưa tải xong; 0 = không rõ.</param>
/// <param name="Geo">Khung nhìn mặc định của bản đồ GIS; null với mặt bằng. Vị trí mục GIS là toạ độ Web Mercator chuẩn hoá (0…1, cùng lõi).</param>
/// <param name="Revision">Phiên bản của bản đồ (Server tăng mỗi lần sửa) — gửi kèm khi lưu để không ghi đè chồng (VMC-3); 0 = không rõ.</param>
public sealed record MapDto(
    Guid Id,
    Guid? ParentId,
    string Name,
    int SortOrder,
    MapKind Kind,
    Guid? SiteId,
    Guid? ImageId,
    int ImageWidth,
    int ImageHeight,
    IReadOnlyList<MapItemDto> Items,
    MapGeoViewDto? Geo = null,
    long Revision = 0);

/// <summary>Khung nhìn mặc định của bản đồ GIS: tâm (độ), mức zoom lúc mở (lẻ được — "lưu khung đang xem", VMC-3), mức zoom tối đa cho phép.</summary>
/// <param name="Basemap">Nền của bản đồ (<see cref="MapBasemaps"/>, VMC-2); null / khoá lạ ⇒ Google.</param>
public sealed record MapGeoViewDto(double Latitude, double Longitude, double Zoom, int MaxZoom, string? Basemap = null)
{
    /// <summary>Mức zoom nhỏ nhất của khung mặc định (cùng Core <c>GeoView.MinZoom</c>).</summary>
    public const int MinZoom = 2;
}

/// <summary>
/// Khoá nền GIS (VMC-2, cùng mã cột <c>maps.geo_basemap</c> của Server). Chỉ nguồn vẽ đúng chủ quyền Hoàng Sa, Trường Sa (như VMSPro).
/// Mặc định Google; Map Server chỉ dùng khi bản đồ / máy chọn rõ.
/// </summary>
public static class MapBasemaps
{
    public const string GoogleMap = "google_map";
    public const string GoogleSatellite = "google_satellite";
    public const string GoogleHybrid = "google_hybrid";
    public const string GoogleTerrain = "google_terrain";
    public const string OpenStreetMap = "osm";
    public const string MapServer = "map_server";

    /// <summary>Thứ tự hiển thị (Google trước — như VMSPro).</summary>
    public static IReadOnlyList<string> All { get; } = [GoogleMap, GoogleSatellite, GoogleHybrid, GoogleTerrain, OpenStreetMap, MapServer];

    /// <summary>Khoá đã biết, hoặc Google khi null / lạ (Server mới hơn client).</summary>
    public static string Normalize(string? key) => key is not null && All.Contains(key) ? key : GoogleMap;

    public static bool IsGoogle(string key) => key is GoogleMap or GoogleSatellite or GoogleHybrid or GoogleTerrain;
}

/// <summary>Nguồn nền GIS (GIS-05): Map Server cấp ô <c>&lt;TileBaseUrl&gt;/raster/&lt;kiểu&gt;/{z}/{x}/{y}.png</c>.</summary>
/// <param name="TileBaseUrl">Địa chỉ mặc định Server lưu; trống = chưa cấu hình (máy trạm ghi đè được — GIS-05b).</param>
/// <param name="Attribution">Ghi công nguồn dữ liệu nền, vẽ ở góc bản đồ.</param>
public sealed record MapGeoSettingsDto(string? TileBaseUrl, string Attribution);

/// <param name="Version">Tăng khi danh mục đổi (Server sửa bản đồ) — client nạp lại.</param>
/// <param name="Geo">Nguồn nền GIS; null = Server chưa cấu hình.</param>
public sealed record MapCatalogDto(long Version, IReadOnlyList<MapDto> Maps, MapGeoSettingsDto? Geo = null);

/// <summary>Trạng thái hiển thị của một điểm, Server đã tính. Giá trị client không biết ⇒ "?" (không bao giờ "bình thường").</summary>
public enum MapPointState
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
}

/// <summary>ARM của site (mục Site trên GIS). Giá trị client không biết ⇒ "?" (không bao giờ coi là DISARM).</summary>
public enum MapArmState
{
    Unknown,
    Armed,
    Disarmed,
}

/// <param name="Badge">Mục Site: số đầu vào đang báo động của site (huy hiệu số); mục khác 0.</param>
/// <param name="Arm">Mục Site: ARM của site; mục khác bỏ qua.</param>
public sealed record MapPointStatusDto(MapObjectRef Object, MapPointState State, int Badge = 0, MapArmState Arm = MapArmState.Unknown);

/// <summary>Số mục bất thường của một bản đồ (kể cả bản đồ con) — số trên biểu tượng liên kết.</summary>
public sealed record MapSummaryDto(Guid MapId, int Abnormal);

/// <summary>Báo động bản đồ của một đầu vào (luật có tích "Nhấp nháy và nhảy tới bản đồ"), gộp mọi luật đang giữ.</summary>
/// <param name="Priority">0–4, cao nhất trong các luật đang giữ.</param>
/// <param name="ArmUnknown">Mọi luật đang giữ đều chạy lúc chưa rõ ARM.</param>
/// <param name="At">Lần báo gần nhất.</param>
public sealed record MapAlarmDto(MapObjectRef Input, int Priority, bool ArmUnknown, DateTimeOffset At);

/// <summary>Trạng thái sống của mọi bản đồ tại một thời điểm. Điểm không có trong <see cref="Points"/> ⇒ "?".</summary>
/// <param name="CatalogVersion">Phiên bản danh mục Server đang dùng — khác bản client đang giữ ⇒ nạp lại danh mục.</param>
public sealed record MapLiveDto(
    long CatalogVersion,
    IReadOnlyList<MapPointStatusDto> Points,
    IReadOnlyList<MapSummaryDto> Summaries,
    IReadOnlyList<MapAlarmDto> Alarms);
