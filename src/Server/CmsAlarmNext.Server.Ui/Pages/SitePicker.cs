using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Ô chọn Site dùng chung (GD-02f) cho hộp Thêm / Sửa thiết bị, Thêm hàng loạt, Sửa hàng loạt: danh sách cố định (không gõ tự do),
/// mục đầu "(Chưa có site)" = <c>null</c>. Site của thiết bị không còn trong danh mục (đã bị xoá ở nơi khác) vẫn giữ nguyên id với nhãn riêng —
/// không lặng lẽ bỏ site; lưu sẽ báo lỗi "site không còn".
/// </summary>
internal static class SitePicker
{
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
        combo.Items.Add(new Item(null, UiText.Get("Site_None")));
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

    /// <summary>Site đang chọn; null = "(Chưa có site)".</summary>
    public static Guid? Selected(ComboBox combo) => (combo?.SelectedItem as Item)?.Id;

    /// <summary>Nhãn của site theo id cho lưới / Excel: không có site ⇒ ""; id không còn trong danh mục ⇒ nhãn "site không còn".</summary>
    public static string NameOf(IReadOnlyDictionary<Guid, DeviceSite> sites, Guid? id) =>
        id is not { } siteId ? string.Empty : sites.TryGetValue(siteId, out var site) ? site.Name : UiText.Get("Site_Missing");
}
