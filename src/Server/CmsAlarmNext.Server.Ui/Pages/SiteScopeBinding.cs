using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Nối ô lọc site của một trang với site đang làm việc của cửa sổ chính (GD-05e). Chọn một site / "Chưa có site" ở thanh trên ⇒ ô lọc của trang chọn đúng mục đó
/// và bị khoá (trang chỉ hiện dữ liệu của site; thêm mới mặc định site đó vì trang lấy site mặc định từ ô lọc). "Tất cả site" ⇒ mở khoá, về "Tất cả" — trang lọc
/// tự do như trước. Một chiều: đổi ô lọc trong trang không đổi site đang làm việc.
/// </summary>
internal sealed class SiteScopeBinding : IDisposable
{
    private readonly SiteScope _scope;
    private readonly Func<object?, SiteSelection?> _selectionOf;
    private readonly ComboBox[] _combos;
    private bool _wasLocked;

    /// <param name="selectionOf">Lựa chọn site của một mục trong ô lọc; null = mục không phải site (vd "Tất cả" dùng <see cref="SiteSelection.All"/>).</param>
    public SiteScopeBinding(SiteScope scope, Func<object?, SiteSelection?> selectionOf, params ComboBox[] combos)
    {
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _selectionOf = selectionOf ?? throw new ArgumentNullException(nameof(selectionOf));
        _combos = combos;
        _scope.Changed += Scope_Changed;
    }

    /// <summary>Đang theo một site (hoặc "Chưa có site") ⇒ ô lọc khoá.</summary>
    public bool Locked => _scope.Current.Kind != SiteScopeKind.All;

    public SiteSelection Current => _scope.Current;

    /// <summary>Áp site đang làm việc lên các ô lọc. Gọi lại sau mỗi lần trang điền lại danh sách ô lọc.</summary>
    public void Apply()
    {
        var locked = Locked;
        foreach (var combo in _combos)
        {
            if (locked)
            {
                var index = IndexOf(combo, _scope.Current);
                // Danh sách chưa có site này (trang chưa nạp danh mục): giữ khoá, lần điền sau chọn lại
                if (index >= 0 && combo.SelectedIndex != index)
                {
                    combo.SelectedIndex = index;
                }
            }
            else if (_wasLocked)
            {
                // Vừa về "Tất cả site": bỏ lọc site của trang
                var all = IndexOf(combo, SiteSelection.All);
                if (all >= 0 && combo.SelectedIndex != all)
                {
                    combo.SelectedIndex = all;
                }
            }

            combo.Enabled = !locked;
        }

        _wasLocked = locked;
    }

    /// <summary>
    /// "Bỏ lọc" của trang (vd Xem kênh, Đến thiết bị): không khoá ⇒ về mục đầu ("Tất cả"); đang khoá ⇒ giữ site đang làm việc (đối tượng đang xem đã thuộc site này).
    /// </summary>
    public void Reset(ComboBox combo)
    {
        if (Locked)
        {
            Apply();
        }
        else if (combo.Items.Count > 0 && combo.SelectedIndex != 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    public void Dispose() => _scope.Changed -= Scope_Changed;

    private int IndexOf(ComboBox combo, SiteSelection selection)
    {
        for (var i = 0; i < combo.Items.Count; i++)
        {
            if (_selectionOf(combo.Items[i]) == selection)
            {
                return i;
            }
        }

        return -1;
    }

    private void Scope_Changed(object? sender, EventArgs e) => Apply();
}
