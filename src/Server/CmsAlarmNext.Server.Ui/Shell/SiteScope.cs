namespace CmsAlarmNext.Server.Ui.Shell;

public enum SiteScopeKind
{
    /// <summary>Mọi site (và đối tượng chưa có site).</summary>
    All,

    /// <summary>
    /// Site Local của server này (GD-05f): thiết bị / camera không gắn site nào khác (<c>SiteId</c> null). Bản đồ không gắn site là bản đồ chung, hiện ở mọi site.
    /// </summary>
    Local,

    /// <summary>Một site cụ thể.</summary>
    Site,
}

/// <summary>Lựa chọn site đang làm việc (GD-05a): Tất cả / Local (GD-05f) / một site.</summary>
public readonly record struct SiteSelection(SiteScopeKind Kind, Guid? SiteId)
{
    private const string AllKey = "all";
    private const string LocalKey = "local";

    /// <summary>Khoá cũ (GD-05a, trước khi có Local) — vẫn đọc được.</summary>
    private const string LegacyNoSiteKey = "none";

    public static SiteSelection All { get; } = new(SiteScopeKind.All, null);

    public static SiteSelection Local { get; } = new(SiteScopeKind.Local, null);

    public static SiteSelection Of(Guid siteId) => new(SiteScopeKind.Site, siteId);

    /// <summary>Đối tượng có site <paramref name="siteId"/> (null = chưa có site) có thuộc lựa chọn này không.</summary>
    public bool Includes(Guid? siteId) => Kind switch
    {
        SiteScopeKind.All => true,
        SiteScopeKind.Local => siteId is null,
        _ => siteId == SiteId,
    };

    /// <summary>Khoá lưu vào sở thích: "all", "local" hoặc Guid.</summary>
    public string ToKey() => Kind switch
    {
        SiteScopeKind.All => AllKey,
        SiteScopeKind.Local => LocalKey,
        _ => SiteId!.Value.ToString("D"),
    };

    /// <summary>Đọc khoá đã lưu; khoá trống / lạ ⇒ Tất cả.</summary>
    public static SiteSelection FromKey(string? key) =>
        key is LocalKey or LegacyNoSiteKey ? Local
        : Guid.TryParse(key, out var id) && id != Guid.Empty ? Of(id)
        : All;
}

/// <summary>
/// Site đang làm việc của cửa sổ chính (kiểu ô chọn server của web admin VMS Pro). Các trang đọc <see cref="Current"/> và nghe <see cref="Changed"/>;
/// chỉ thanh trên và trang Tổng quan / Site đổi lựa chọn. Dùng trên luồng giao diện.
/// </summary>
public sealed class SiteScope
{
    public SiteSelection Current { get; private set; } = SiteSelection.All;

    /// <summary>Chỉ phát khi lựa chọn đổi thật.</summary>
    public event EventHandler? Changed;

    public void Select(SiteSelection selection)
    {
        if (selection.Kind == SiteScopeKind.Site && selection.SiteId is null)
        {
            throw new ArgumentException("Chọn một site thì phải có id site.", nameof(selection));
        }

        if (selection == Current)
        {
            return;
        }

        Current = selection;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Đối chiếu với danh mục site vừa đọc được: site đang chọn không còn ⇒ về Tất cả. Chỉ gọi khi danh mục <b>đã nạp</b> — danh mục chưa nạp
    /// (không rõ) không được coi là "site không còn".
    /// </summary>
    /// <returns>true nếu lựa chọn bị đổi.</returns>
    public bool Reconcile(IEnumerable<Guid> existingSiteIds)
    {
        ArgumentNullException.ThrowIfNull(existingSiteIds);
        if (Current.Kind != SiteScopeKind.Site || existingSiteIds.Contains(Current.SiteId!.Value))
        {
            return false;
        }

        Select(SiteSelection.All);
        return true;
    }
}
