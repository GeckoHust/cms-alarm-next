using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Cặp ô chọn Chủng loại → Mã hiệu (GD-02e), dùng chung cho khung Thêm / sửa thiết bị và hộp Thêm hàng loạt. Như CMS cũ: chọn "Loại thiết bị"
/// của Line rồi mới chọn mã hiệu trong danh sách của loại đó. Chủng loại suy ra từ mã hiệu (<see cref="DeviceProfile.Category"/>), không lưu riêng.
/// Chỉ thao tác chọn — không có luật nghiệp vụ.
/// </summary>
internal sealed class ProfilePicker
{
    private readonly IReadOnlyList<DeviceProfile> _profiles;
    private readonly List<string> _categories;
    private List<DeviceProfile> _shown = [];
    private DeviceProfile? _current;
    private bool _updating;

    public ProfilePicker(IReadOnlyList<DeviceProfile> profiles, int width = 200)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _categories = [.. profiles.Select(p => p.Category).Distinct(StringComparer.OrdinalIgnoreCase)];
        CategoryBox = UiGrid.Combo(width);
        ModelBox = UiGrid.Combo(width);
        CategoryBox.Items.AddRange([.. _categories]);
        CategoryBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating)
            {
                ShowCategory(null);
                RaiseIfChanged();
            }
        };
        ModelBox.SelectedIndexChanged += (_, _) =>
        {
            if (!_updating)
            {
                RaiseIfChanged();
            }
        };
        Select(null);
    }

    public ComboBox CategoryBox { get; }

    public ComboBox ModelBox { get; }

    /// <summary>Mã hiệu đang chọn (null nếu danh mục không có mã hiệu nào).</summary>
    public DeviceProfile? Selected => _current;

    /// <summary>Người dùng đổi mã hiệu (trực tiếp hoặc qua đổi chủng loại): (mã hiệu cũ, mã hiệu mới). Không phát khi gọi <see cref="Select"/>.</summary>
    public event Action<DeviceProfile?, DeviceProfile?>? ProfileChanged;

    /// <summary>Chọn theo mã hiệu (không phân biệt hoa / thường); không có ⇒ mã hiệu đầu tiên. Không phát <see cref="ProfileChanged"/>.</summary>
    public void Select(string? profileId)
    {
        var profile = _profiles.FirstOrDefault(p => string.Equals(p.Id, profileId?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? (_profiles.Count > 0 ? _profiles[0] : null);
        _updating = true;
        try
        {
            CategoryBox.SelectedIndex = profile is null ? -1 : _categories.FindIndex(c => string.Equals(c, profile.Category, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            _updating = false;
        }

        ShowCategory(profile);
        _current = Current();
    }

    /// <summary>Dựng lại danh sách mã hiệu theo chủng loại đang chọn; chọn <paramref name="select"/> nếu có, không thì mã hiệu đầu.</summary>
    private void ShowCategory(DeviceProfile? select)
    {
        var category = CategoryBox.SelectedIndex >= 0 ? _categories[CategoryBox.SelectedIndex] : null;
        _shown = [.. _profiles.Where(p => string.Equals(p.Category, category, StringComparison.OrdinalIgnoreCase))];
        _updating = true;
        try
        {
            ModelBox.BeginUpdate();
            ModelBox.Items.Clear();
            ModelBox.Items.AddRange([.. _shown.Select(p => p.DisplayName)]);
            ModelBox.SelectedIndex = _shown.Count == 0 ? -1 : Math.Max(0, select is null ? 0 : _shown.IndexOf(select));
            ModelBox.EndUpdate();
        }
        finally
        {
            _updating = false;
        }
    }

    private DeviceProfile? Current() =>
        ModelBox.SelectedIndex >= 0 && ModelBox.SelectedIndex < _shown.Count ? _shown[ModelBox.SelectedIndex] : null;

    private void RaiseIfChanged()
    {
        var old = _current;
        _current = Current();
        if (!ReferenceEquals(old, _current))
        {
            ProfileChanged?.Invoke(old, _current);
        }
    }
}
