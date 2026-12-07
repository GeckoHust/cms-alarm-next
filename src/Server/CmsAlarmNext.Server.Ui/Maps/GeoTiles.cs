using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Net;
using CmsAlarmNext.MapView;
using GMap.NET;
using GMap.NET.CacheProviders;
using GMap.NET.MapProviders;
using GMap.NET.Projections;
using GeoBasemap = CmsAlarmNext.Core.Maps.Model.GeoBasemap;
using GeoView = CmsAlarmNext.Core.Maps.Model.GeoView;
using Viewport = CmsAlarmNext.MapView.Viewport;

namespace CmsAlarmNext.Server.Ui.Maps;

/// <summary>Kiểu nền của Map Server (đường dẫn <c>/raster/&lt;kiểu&gt;/…</c>).</summary>
internal enum GeoTileStyle
{
    Dark,
    Bright,
}

/// <summary>Một lần tải ô (luồng nền). <see cref="NotFound"/>: máy chủ trả lời nhưng không có ô này (ngoài vùng phủ) — không phải lỗi nền.</summary>
internal sealed class GeoTileRequest(string baseUrl, GeoTileStyle style, int zoom, long x, long y, TileHealth health, GeoBasemap basemap = GeoBasemap.MapServer)
{
    /// <summary>Nguồn ô (VMC-2): Map Server dùng <see cref="BaseUrl"/> + <see cref="Style"/>; Google / OSM bỏ qua hai giá trị đó.</summary>
    public GeoBasemap Basemap { get; } = basemap;

    public string BaseUrl { get; } = baseUrl;

    public GeoTileStyle Style { get; } = style;

    public int Zoom { get; } = zoom;

    public long X { get; } = x;

    public long Y { get; } = y;

    public TileHealth Health { get; } = health;

    public bool NotFound { get; set; }
}

/// <summary>Tải một ô nền. Chạy trên luồng nền; không ném lỗi ra ngoài — lỗi trả null và tự báo <see cref="GeoTileRequest.Health"/>.</summary>
internal interface IGeoTileLoader
{
    /// <returns>Ảnh ô (thuộc nơi gọi), hoặc null khi lỗi / không có ô.</returns>
    Bitmap? Load(GeoTileRequest request);
}

/// <summary>
/// Nền ô của bản đồ GIS (GIS-03, phương án B): vẽ ô vào khung nhìn GIS của <see cref="MapCanvas"/>, tải ô thiếu ở luồng nền (tối đa <see cref="MaxParallel"/> ô cùng lúc, ô ra khỏi khung
/// thì bỏ), giữ một số ô đã giải mã. Thiếu ô thì vẽ tạm phần của ô cha đã có. Không có địa chỉ ⇒ không tải gì; không tự chuyển nguồn khác (kế hoạch GIS 4.3).
/// Mọi trạng thái nằm sau một khoá: luồng giao diện vẽ, luồng nền thêm ô; ô chỉ bị giải phóng trong khoá nên không giải phóng ô đang vẽ.
/// </summary>
internal sealed class GeoTiles : IDisposable
{
    internal const int MaxParallel = 4;
    internal const int MaxDecoded = 320;
    private const int MaxAncestorLevels = 5;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(15);

    private readonly IGeoTileLoader _loader;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<TileKey, (Bitmap? Image, long Used)> _decoded = [];
    private readonly Dictionary<TileKey, long> _failedAt = [];
    private readonly HashSet<TileKey> _pending = [];
    private readonly HashSet<TileKey> _wanted = [];
    private readonly List<TileKey> _queue = [];
    private readonly ImageAttributes _edges = new();
    private GeoBasemap _basemap = GeoBasemap.MapServer;
    private string _baseUrl = string.Empty;
    private GeoTileStyle _style;
    private long _generation;
    private long _clock;
    private int _running;
    private bool _disposed;

    public GeoTiles(TileHealth health, IGeoTileLoader? loader = null, TimeProvider? time = null)
    {
        Health = health ?? throw new ArgumentNullException(nameof(health));
        _loader = loader ?? DefaultLoader;
        _time = time ?? TimeProvider.System;
        // Phóng lẻ: không để mép ô mờ dần (lộ đường nối giữa hai ô)
        _edges.SetWrapMode(WrapMode.TileFlipXY);
    }

    /// <summary>Bộ tải khi nơi tạo không chỉ định (test đặt bộ tải không mạng cho cả assembly test — không gọi Map Server thật).</summary>
    internal static IGeoTileLoader DefaultLoader { get; set; } = GmapTileLoader.Instance;

    /// <summary>Một ô vừa về (luồng nền) — khung vẽ tự chuyển sang luồng giao diện rồi vẽ lại.</summary>
    public event EventHandler? TileArrived;

    public TileHealth Health { get; }

    /// <summary>Địa chỉ Map Server đang dùng; rỗng = chưa cấu hình (không tải).</summary>
    public string BaseUrl
    {
        get
        {
            lock (_gate)
            {
                return _baseUrl;
            }
        }
    }

    /// <summary>Nguồn ô đang dùng (VMC-2).</summary>
    public GeoBasemap Basemap
    {
        get
        {
            lock (_gate)
            {
                return _basemap;
            }
        }
    }

    /// <summary>Có tải ô không: Google / OSM luôn có; Map Server cần địa chỉ.</summary>
    public bool HasSource
    {
        get
        {
            lock (_gate)
            {
                return HasSourceLocked;
            }
        }
    }

    private bool HasSourceLocked => _basemap != GeoBasemap.MapServer || _baseUrl.Length > 0;

    /// <summary>Số ô đang tải (test).</summary>
    internal int Running
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    internal int DecodedCount
    {
        get
        {
            lock (_gate)
            {
                return _decoded.Count;
            }
        }
    }

    /// <summary>Đổi nguồn sang Map Server: bỏ mọi ô đã giữ, đếm lỗi lại từ đầu. Địa chỉ trống ⇒ không tải.</summary>
    public void SetSource(string baseUrl, GeoTileStyle style) => SetSource(GeoBasemap.MapServer, baseUrl, style);

    /// <summary>Đổi nguồn (VMC-2): bỏ mọi ô đã giữ, đếm lỗi lại từ đầu. Google / OSM bỏ qua địa chỉ và kiểu (giữ lại cho lần về Map Server).</summary>
    public void SetSource(GeoBasemap basemap, string baseUrl, GeoTileStyle style)
    {
        ArgumentNullException.ThrowIfNull(baseUrl);
        lock (_gate)
        {
            if (basemap == _basemap && baseUrl == _baseUrl && style == _style)
            {
                return;
            }

            (_basemap, _baseUrl, _style) = (basemap, baseUrl, style);
            _generation++;
            ClearLocked();
        }

        Health.Reset();
    }

    /// <summary>Vẽ ô nền dưới khung nhìn GIS và xếp hàng tải ô thiếu. Chỉ vẽ các ô giao vùng <paramref name="clip"/>.</summary>
    /// <param name="maxZoom">Mức ô cao nhất (zoom tối đa của bản đồ).</param>
    public void Draw(Graphics graphics, Viewport viewport, IReadOnlyList<RectangleF> clip, int maxZoom)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(viewport);
        ArgumentNullException.ThrowIfNull(clip);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _wanted.Clear();
            _queue.Clear();
            if (!HasSourceLocked || !viewport.IsGeo)
            {
                return;
            }

            var z = Math.Clamp((int)Math.Round(viewport.Zoom), 0, Math.Clamp(maxZoom, 0, GeoView.MaxZoomLimit));
            var count = 1L << z;
            var size = Viewport.TileSize * viewport.Scale / count;
            var view = viewport.View;
            var x0 = Math.Max(0, (long)Math.Floor(-viewport.OffsetX / size));
            var x1 = Math.Min(count - 1, (long)Math.Floor((view.Width - viewport.OffsetX) / size));
            var y0 = Math.Max(0, (long)Math.Floor(-viewport.OffsetY / size));
            var y1 = Math.Min(count - 1, (long)Math.Floor((view.Height - viewport.OffsetY) / size));
            var crisp = Math.Abs(size - Viewport.TileSize) < 0.01;
            var (interpolation, pixelOffset) = (graphics.InterpolationMode, graphics.PixelOffsetMode);
            graphics.InterpolationMode = crisp ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            try
            {
                var now = ++_clock;
                for (var y = y0; y <= y1; y++)
                {
                    for (var x = x0; x <= x1; x++)
                    {
                        var key = new TileKey(_basemap, _style, z, x, y);
                        _wanted.Add(key);
                        var dest = Dest(viewport, size, x, y);
                        var visible = Intersects(dest, clip);
                        if (_decoded.TryGetValue(key, out var tile))
                        {
                            _decoded[key] = tile with { Used = now };
                            if (visible && tile.Image is { } image)
                            {
                                graphics.DrawImage(image, Rectangle.Round(dest), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, _edges);
                            }

                            continue;
                        }

                        if (visible)
                        {
                            DrawAncestor(graphics, key, dest, now);
                        }

                        if (!_pending.Contains(key) && !RecentlyFailed(key))
                        {
                            _queue.Add(key);
                        }
                    }
                }
            }
            finally
            {
                (graphics.InterpolationMode, graphics.PixelOffsetMode) = (interpolation, pixelOffset);
            }

            // Ô giữa khung tải trước
            var center = viewport.Center;
            var cx = center.X * count;
            var cy = center.Y * count;
            _queue.Sort((a, b) => Distance(a, cx, cy).CompareTo(Distance(b, cx, cy)));
            PumpLocked();
        }
    }

    /// <summary>Bỏ mọi ô đã giữ (xoá bộ đệm RAM) — ô sẽ tải lại khi vẽ.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _generation++;
            ClearLocked();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _generation++;
            ClearLocked();
        }

        _edges.Dispose();
        if (ReferenceEquals(_loader, GmapTileLoader.Instance))
        {
            GmapTileLoader.CancelCaching();
        }
    }

    private static RectangleF Dest(Viewport viewport, double size, long x, long y)
    {
        // Mép nguyên: hai ô kề nhau chung đúng một mép, không hở / chồng
        var left = Math.Round(viewport.OffsetX + (x * size));
        var top = Math.Round(viewport.OffsetY + (y * size));
        var right = Math.Round(viewport.OffsetX + ((x + 1) * size));
        var bottom = Math.Round(viewport.OffsetY + ((y + 1) * size));
        return new RectangleF((float)left, (float)top, (float)(right - left), (float)(bottom - top));
    }

    private static bool Intersects(RectangleF dest, IReadOnlyList<RectangleF> clip)
    {
        foreach (var rectangle in clip)
        {
            if (rectangle.IntersectsWith(dest))
            {
                return true;
            }
        }

        return false;
    }

    private static double Distance(TileKey key, double cx, double cy) => Math.Abs(key.X + 0.5 - cx) + Math.Abs(key.Y + 0.5 - cy);

    // Phần ô cha (đã giữ) phủ đúng chỗ ô này, phóng to — đỡ trống khi vừa phóng
    private void DrawAncestor(Graphics graphics, TileKey key, RectangleF dest, long now)
    {
        for (var level = 1; level <= Math.Min(MaxAncestorLevels, key.Zoom); level++)
        {
            var parent = new TileKey(key.Basemap, key.Style, key.Zoom - level, key.X >> level, key.Y >> level);
            if (_decoded.TryGetValue(parent, out var tile) && tile.Image is { } image)
            {
                _decoded[parent] = tile with { Used = now };
                var part = (float)image.Width / (1 << level);
                var mask = (1L << level) - 1;
                graphics.DrawImage(image, Rectangle.Round(dest), (key.X & mask) * part, (key.Y & mask) * part, part, part, GraphicsUnit.Pixel, _edges);
                return;
            }
        }
    }

    private bool RecentlyFailed(TileKey key) =>
        _failedAt.TryGetValue(key, out var at) && _time.GetElapsedTime(at) < RetryAfter;

    private void PumpLocked()
    {
        while (_running < MaxParallel && _queue.Count > 0)
        {
            var key = _queue[0];
            _queue.RemoveAt(0);
            _pending.Add(key);
            _running++;
            var request = new GeoTileRequest(_baseUrl, key.Style, key.Zoom, key.X, key.Y, Health, _basemap);
            var generation = _generation;
            _ = Task.Run(() => Fetch(key, request, generation));
        }
    }

    private void Fetch(TileKey key, GeoTileRequest request, long generation)
    {
        Bitmap? image = null;
        try
        {
            image = _loader.Load(request);
        }
        catch (Exception)
        {
            // Bộ tải đã hứa không ném; lỡ ném thì vẫn tính là ô lỗi để dòng báo nền hiện đúng
            request.Health.ReportFailure();
        }

        var arrived = false;
        lock (_gate)
        {
            _running--;
            _pending.Remove(key);
            if (_disposed || generation != _generation)
            {
                image?.Dispose();
                return;
            }

            if (image is not null || request.NotFound)
            {
                // Không có ô (ngoài vùng phủ): nhớ "trống" để khỏi hỏi lại
                _decoded[key] = (image, ++_clock);
                _failedAt.Remove(key);
                EvictLocked();
                arrived = image is not null;
            }
            else
            {
                _failedAt[key] = _time.GetTimestamp();
            }

            _queue.RemoveAll(k => !_wanted.Contains(k));
            PumpLocked();
        }

        if (arrived)
        {
            TileArrived?.Invoke(this, EventArgs.Empty);
        }
    }

    // Đẩy ô dùng lâu nhất mà không nằm trong khung đang xem
    private void EvictLocked()
    {
        while (_decoded.Count > MaxDecoded)
        {
            TileKey? oldest = null;
            var used = long.MaxValue;
            foreach (var (key, tile) in _decoded)
            {
                if (tile.Used < used && !_wanted.Contains(key))
                {
                    (oldest, used) = (key, tile.Used);
                }
            }

            if (oldest is not { } victim)
            {
                return;   // cả khung đang cần: giữ quá hạn mức một chút còn hơn vẽ thiếu
            }

            _decoded.Remove(victim, out var evicted);
            evicted.Image?.Dispose();
        }
    }

    private void ClearLocked()
    {
        foreach (var tile in _decoded.Values)
        {
            tile.Image?.Dispose();
        }

        _decoded.Clear();
        _failedAt.Clear();
        _queue.Clear();
        _wanted.Clear();
    }

    private readonly record struct TileKey(GeoBasemap Basemap, GeoTileStyle Style, int Zoom, long X, long Y);
}

/// <summary>
/// Tải ô qua GMap.NET.Core: bộ đệm RAM + SQLite ở <c>%LocalAppData%\CMSAlarmNext\MapCache</c> (không dùng thư mục <c>GMap.NET</c> chung với VMSPro), <c>ServerAndCache</c>.
/// <c>GMaps.Instance</c> dùng chung cả tiến trình ⇒ đặt một lần.
/// </summary>
internal sealed class GmapTileLoader : IGeoTileLoader
{
    public static readonly GmapTileLoader Instance = new();

    private static readonly Lock InitGate = new();
    private static bool _initialized;

    private GmapTileLoader()
    {
    }

    /// <summary>Thư mục bộ đệm ô trên đĩa.</summary>
    public static string CacheFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "MapCache");

    public Bitmap? Load(GeoTileRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        try
        {
            EnsureInitialized();
            GMapProvider provider = request.Basemap == GeoBasemap.MapServer ? VmsTileProvider.Of(request.Style) : InternetTileProvider.Of(request.Basemap);
            VmsTileProvider.Current = request;
            try
            {
                using var image = GMaps.Instance.GetImageFrom(provider, new GPoint(request.X, request.Y), request.Zoom, out _);
                return image?.Data is { } data ? Decode(data, request) : null;
            }
            finally
            {
                VmsTileProvider.Current = null;
            }
        }
        catch (Exception)
        {
            // Bộ đệm / giải mã hỏng: tính là ô lỗi (dòng báo nền), không làm sập luồng nền
            request.Health.ReportFailure();
            return null;
        }
    }

    /// <summary>
    /// Xoá bộ đệm ô (RAM + tệp SQLite của CMS, hộp "Cài đặt nền GIS"). Đặt bộ đệm của CMS trước khi xoá — không bao giờ xoá bộ đệm <c>GMap.NET</c> chung với VMSPro.
    /// </summary>
    /// <returns>Số ô đã xoá trên đĩa.</returns>
    public static int ClearCache()
    {
        EnsureInitialized();
        GMaps.Instance.MemoryCache.Clear();
        return GMaps.Instance.PrimaryCache.DeleteOlderThan(DateTime.Now.AddDays(1), null);
    }

    /// <summary>Dừng ghi bộ đệm đĩa (luồng ghi của GMap) khi đóng trang.</summary>
    public static void CancelCaching()
    {
        lock (InitGate)
        {
            if (_initialized)
            {
                GMaps.Instance.CancelTileCaching();
            }
        }
    }

    /// <summary>Giải mã ô thành bitmap 32 bpp PArgb (vẽ nhanh nhất trên GDI+). Gói Core của GMap chỉ giữ byte ảnh, không giải mã.</summary>
    internal static Bitmap? Decode(Stream data, GeoTileRequest request)
    {
        try
        {
            data.Position = 0;
            using var decoded = Image.FromStream(data, useEmbeddedColorManagement: false, validateImageData: true);
            var bitmap = new Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.DrawImage(decoded, 0, 0, decoded.Width, decoded.Height);
            }

            return bitmap;
        }
        catch (ArgumentException)
        {
            // Không phải ảnh (trang lỗi HTML…): tính là ô lỗi
            request.Health.ReportFailure();
            return null;
        }
    }

    private static void EnsureInitialized()
    {
        lock (InitGate)
        {
            if (_initialized)
            {
                return;
            }

            Directory.CreateDirectory(CacheFolder);
            GMaps.Instance.PrimaryCache = new SQLitePureImageCache { CacheLocation = CacheFolder };
            GMaps.Instance.Mode = AccessMode.ServerAndCache;
            _initialized = true;
        }
    }
}

/// <summary>
/// Provider ô của Map Server CMS / VMSPro. <c>Id</c> phải là thuộc tính hằng: constructor của <c>GMapProvider</c> đọc <c>Id</c> và tự đăng ký (trùng ⇒ lỗi), lúc đó trường của lớp con chưa gán.
/// Chạy trên luồng nền: không ném lỗi; địa chỉ và nơi báo lỗi đi theo từng lần tải (<see cref="Current"/>).
/// </summary>
internal abstract class VmsTileProvider : GMapProvider
{
    /// <summary>Ghi công bắt buộc theo giấy phép ODbL — giống nhau ở mọi ngôn ngữ.</summary>
    public const string Attribution = "© OpenStreetMap contributors";

    [ThreadStatic]
    private static GeoTileRequest? _current;

    private GMapProvider[]? _overlays;

    protected VmsTileProvider()
    {
        Copyright = Attribution;
        MaxZoom = GeoView.MaxZoomLimit;
    }

    /// <summary>Lần tải đang chạy trên luồng này.</summary>
    internal static GeoTileRequest? Current
    {
        get => _current;
        set => _current = value;
    }

    public override PureProjection Projection => MercatorProjection.Instance;

    public override GMapProvider[] Overlays => _overlays ??= [this];

    /// <summary>Tên kiểu trong đường dẫn ô.</summary>
    protected abstract string StyleName { get; }

    public static VmsTileProvider Of(GeoTileStyle style) => style == GeoTileStyle.Bright ? BrightTileProvider.Instance : DarkTileProvider.Instance;

    /// <summary>Đường dẫn một ô.</summary>
    public static string TileUrl(string baseUrl, GeoTileStyle style, int zoom, long x, long y) =>
        string.Create(CultureInfo.InvariantCulture, $"{baseUrl}/raster/{(style == GeoTileStyle.Bright ? "vms-bright" : "vms-dark")}/{zoom}/{x}/{y}.png");

    public override PureImage? GetTileImage(GPoint pos, int zoom)
    {
        if (Current is not { BaseUrl.Length: > 0 } request)
        {
            return null;
        }

        try
        {
            var image = GetTileImageUsingHttp(TileUrl(request.BaseUrl, request.Style, zoom, pos.X, pos.Y));
            if (image is null)
            {
                request.Health.ReportFailure();
            }
            else
            {
                request.Health.ReportSuccess();
            }

            return image;
        }
        catch (WebException ex) when (ex.Response is HttpWebResponse { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.NoContent })
        {
            // Máy chủ vẫn trả lời, chỉ là ô ngoài vùng phủ
            request.NotFound = true;
            request.Health.ReportSuccess();
            return null;
        }
        catch (Exception)
        {
            // Không tới được máy chủ, hết giờ, lỗi 5xx…: đếm để báo "Nền bản đồ lỗi" (5 ô liên tiếp)
            request.Health.ReportFailure();
            return null;
        }
    }

    private sealed class DarkTileProvider : VmsTileProvider
    {
        public static readonly DarkTileProvider Instance = new();

        public override Guid Id => new("C4E8F2A1-9B37-4D6E-8F1C-2A5B7D93E064");

        public override string Name => "vms-dark";

        protected override string StyleName => "vms-dark";
    }

    private sealed class BrightTileProvider : VmsTileProvider
    {
        public static readonly BrightTileProvider Instance = new();

        public override Guid Id => new("A7F841B2-5421-4E65-B4E9-91C7924AE71A");

        public override string Name => "vms-bright";

        protected override string StyleName => "vms-bright";
    }
}

/// <summary>
/// Nền Google / OpenStreetMap (VMC-2, như VMSPro.Client): bọc provider có sẵn của GMap để đếm ô lỗi cho dòng báo nền (<see cref="VmsTileProvider.Current"/>).
/// <c>Id</c> hằng riêng (bộ đệm riêng với provider gốc). Google: ngôn ngữ tiếng Việt (nhãn, biên giới theo Việt Nam — như VMSPro).
/// </summary>
internal abstract class InternetTileProvider : GMapProvider
{
    private GMapProvider[]? _overlays;

    static InternetTileProvider()
    {
        GMapProvider.Language = LanguageType.Vietnamese;
    }

    protected InternetTileProvider()
    {
        MaxZoom = GeoView.MaxZoomLimit;
    }

    public override PureProjection Projection => MercatorProjection.Instance;

    public override GMapProvider[] Overlays => _overlays ??= [this];

    /// <summary>Provider gốc của GMap tải ô (trường tĩnh — dùng được cả lúc constructor lớp cha chạy).</summary>
    protected abstract GMapProvider Inner { get; }

    public static InternetTileProvider Of(GeoBasemap basemap) => basemap switch
    {
        GeoBasemap.GoogleSatellite => GoogleSatelliteTiles.Instance,
        GeoBasemap.GoogleHybrid => GoogleHybridTiles.Instance,
        GeoBasemap.GoogleTerrain => GoogleTerrainTiles.Instance,
        GeoBasemap.OpenStreetMap => OsmTiles.Instance,
        _ => GoogleMapTiles.Instance,
    };

    /// <summary>Ghi công theo nguồn — vẽ ở góc bản đồ.</summary>
    public static string AttributionOf(GeoBasemap basemap) => basemap switch
    {
        GeoBasemap.OpenStreetMap or GeoBasemap.MapServer => VmsTileProvider.Attribution,
        _ => "© Google",
    };

    public override PureImage? GetTileImage(GPoint pos, int zoom)
    {
        var request = VmsTileProvider.Current;
        try
        {
            var image = Inner.GetTileImage(pos, zoom);
            if (image is null)
            {
                request?.Health.ReportFailure();
            }
            else
            {
                request?.Health.ReportSuccess();
            }

            return image;
        }
        catch (WebException ex) when (ex.Response is HttpWebResponse { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.NoContent })
        {
            if (request is not null)
            {
                request.NotFound = true;
                request.Health.ReportSuccess();
            }

            return null;
        }
        catch (Exception)
        {
            // Không có Internet, bị chặn, hết giờ…: đếm để báo "Nền bản đồ lỗi"
            request?.Health.ReportFailure();
            return null;
        }
    }

    // Id hằng (constructor GMapProvider tính DbId bộ đệm từ Id): mỗi nguồn một lớp
    private sealed class GoogleMapTiles : InternetTileProvider
    {
        public static readonly GoogleMapTiles Instance = new();

        public override Guid Id => new("3F1D7C52-6A0E-4B8B-9E54-1C2A7D5B0E11");

        public override string Name => "cms-google-map";

        protected override GMapProvider Inner => GMapProviders.GoogleMap;
    }

    private sealed class GoogleSatelliteTiles : InternetTileProvider
    {
        public static readonly GoogleSatelliteTiles Instance = new();

        public override Guid Id => new("3F1D7C52-6A0E-4B8B-9E54-1C2A7D5B0E12");

        public override string Name => "cms-google-satellite";

        protected override GMapProvider Inner => GMapProviders.GoogleSatelliteMap;
    }

    private sealed class GoogleHybridTiles : InternetTileProvider
    {
        public static readonly GoogleHybridTiles Instance = new();

        public override Guid Id => new("3F1D7C52-6A0E-4B8B-9E54-1C2A7D5B0E13");

        public override string Name => "cms-google-hybrid";

        protected override GMapProvider Inner => GMapProviders.GoogleHybridMap;
    }

    private sealed class GoogleTerrainTiles : InternetTileProvider
    {
        public static readonly GoogleTerrainTiles Instance = new();

        public override Guid Id => new("3F1D7C52-6A0E-4B8B-9E54-1C2A7D5B0E14");

        public override string Name => "cms-google-terrain";

        protected override GMapProvider Inner => GMapProviders.GoogleTerrainMap;
    }

    private sealed class OsmTiles : InternetTileProvider
    {
        public static readonly OsmTiles Instance = new();

        public override Guid Id => new("3F1D7C52-6A0E-4B8B-9E54-1C2A7D5B0E15");

        public override string Name => "cms-osm";

        protected override GMapProvider Inner => GMapProviders.OpenStreetMap;
    }
}
