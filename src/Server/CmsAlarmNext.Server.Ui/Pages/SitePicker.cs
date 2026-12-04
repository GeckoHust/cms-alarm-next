using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Ô chọn Site dùng chung (GD-02f) cho hộp Thêm / Sửa thiết bị, Thêm hàng loạt, Sửa hàng loạt: danh sách cố định (không gõ tự do),
/// mục đầu là site Local (<c>null</c>, GD-05f). Site của thiết bị không còn trong danh mục (đã bị xoá ở nơi khác) vẫn giữ nguyên id với nhãn riêng —
/// không lặng lẽ bỏ site; lưu sẽ báo lỗi "site không còn".
/// </summary>
internal static class SitePicker
{
    // Site Local đọc gần nhất (GD-05g). Chỉ dùng trên luồng giao diện; trang cập nhật qua LocalTextOf mỗi khi đọc danh mục site
    private static DeviceSite _local = DeviceSite.DefaultLocal;

    /// <summary>Chữ hiển thị của site Local: "&lt;tên&gt; ★" (tên đổi được — GD-05g).</summary>
    public static string LocalText => _local.Name + " ★";

    /// <summary>Site Local đọc gần nhất.</summary>
    public static DeviceSite Local => _local;

    /// <summary>Ghi nhớ site Local (test đặt lại về mặc định sau khi đổi tên).</summary>
    internal static void Remember(DeviceSite local) => _local = local ?? throw new ArgumentNullException(nameof(local));

    /// <summary>Đọc tên site Local hiện tại từ danh mục (ghi nhớ cho các hộp thoại chỉ nhận danh sách site) và trả chữ hiển thị.</summary>
    public static string LocalTextOf(IDeviceCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _local = catalog.LocalSite;
        return LocalText;
    }

    internal sealed record Item(Guid? Id, string Text)
    {
        public override string ToString() => Text;
    }

    /// <summary>Điền danh sách và chọn <paramref name="selected"/>.</summary>
    public static void Fill(ComboBox combo, IReadOnlyList<DeviceSite> sites, Guid? selected)
    {
        ArgumentNullException.ThrowIfNull(combo);
        ArgumentNullException.ThrowIfNull(sites);
        combo.BeginUpdate();
        combo.Items.Clear();
        combo.Items.Add(new Item(null, LocalText));
        foreach (var site in sites)
        {
            combo.Items.Add(new Item(site.Id, site.Name));
        }

        if (selected is { } id && !sites.Any(s => s.Id == id))
        {
            combo.Items.Add(new Item(id, UiText.Get("Site_Missing")));
        }

        combo.EndUpdate();
        Select(combo, selected);
    }

    public static void Select(ComboBox combo, Guid? id)
    {
        ArgumentNullException.ThrowIfNull(combo);
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is Item item && item.Id == id)
            {
                combo.SelectedIndex = i;
                return;
            }
        }

        combo.SelectedIndex = combo.Items.Count > 0 ? 0 : -1;
    }

    /// <summary>
    /// Chữ trong ô Site của tệp Excel là site Local (GD-05f / GD-05g): "Local" hoặc tên hiện tại của Local (<paramref name="localName"/>), không phân biệt hoa / thường,
    /// có / không dấu ★.
    /// </summary>
    public static bool IsLocalName(string? text, string? localName = null)
    {
        if (text is null)
        {
            return false;
        }

        var name = text.Replace("★", string.Empty, StringComparison.Ordinal).Trim();
        return DeviceSite.SameName(name, DeviceSite.ReservedLocalName) || (localName is not null && DeviceSite.SameName(name, localName));
    }

    /// <summary>Site đang chọn; null = Local.</summary>
    public static Guid? Selected(ComboBox combo) => (combo?.SelectedItem as Item)?.Id;

    /// <summary>Nhãn của site theo id cho lưới / Excel: không có site ⇒ ""; id không còn trong danh mục ⇒ nhãn "site không còn".</summary>
    public static string NameOf(IReadOnlyDictionary<Guid, DeviceSite> sites, Guid? id) =>
        id is not { } siteId ? LocalText : sites.TryGetValue(siteId, out var site) ? site.Name : UiText.Get("Site_Missing");
}
