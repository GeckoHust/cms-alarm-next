using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Pages;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-02e: cặp ô Chủng loại → Mã hiệu (chủng loại suy ra từ mã hiệu, lọc danh sách mã hiệu như hộp Line của CMS cũ).</summary>
public sealed class ProfilePickerTests
{
    private static readonly DeviceProfile A1 = new("A1", "A1", "CAT-A", 502, 6, 6);
    private static readonly DeviceProfile A2 = new("A2", "A2", "CAT-A", 503, 4, 4);
    private static readonly DeviceProfile B1 = new("B1", "B1", "CAT-B", 502, 8, 0);
    private static readonly DeviceProfile[] Profiles = [A1, A2, B1];

    [Fact]
    public void Category_filters_models_and_select_does_not_raise_change()
    {
        Sta.Run(() =>
        {
            var picker = new ProfilePicker(Profiles);
            var changes = new List<(DeviceProfile? Old, DeviceProfile? New)>();
            picker.ProfileChanged += (old, current) => changes.Add((old, current));

            Assert.Equal(["CAT-A", "CAT-B"], picker.CategoryBox.Items.Cast<string>());
            Assert.Equal(["A1", "A2"], picker.ModelBox.Items.Cast<string>());
            Assert.Same(A1, picker.Selected);

            picker.Select("b1");   // không phân biệt hoa / thường
            Assert.Equal(1, picker.CategoryBox.SelectedIndex);
            Assert.Equal(["B1"], picker.ModelBox.Items.Cast<string>());
            Assert.Same(B1, picker.Selected);

            picker.Select("không có");   // mã hiệu lạ ⇒ mã hiệu đầu
            Assert.Same(A1, picker.Selected);
            Assert.Empty(changes);
        });
    }

    [Fact]
    public void User_changing_category_or_model_raises_old_and_new_profile()
    {
        Sta.Run(() =>
        {
            var picker = new ProfilePicker(Profiles);
            var changes = new List<(DeviceProfile? Old, DeviceProfile? New)>();
            picker.ProfileChanged += (old, current) => changes.Add((old, current));

            picker.CategoryBox.SelectedIndex = 1;   // CAT-B ⇒ mã hiệu đầu của nó
            picker.CategoryBox.SelectedIndex = 0;
            picker.ModelBox.SelectedIndex = 1;

            Assert.Equal([(A1, B1), (B1, A1), (A1, A2)], changes.Select(c => (c.Old, c.New)));
            Assert.Same(A2, picker.Selected);
        });
    }

    [Fact]
    public void Editor_has_no_code_field_and_port_follows_model_default()
    {
        Sta.Run(() =>
        {
            using var panel = new DeviceEditorPanel(Profiles);
            panel.BeginAdd(null);
            var picker = panel.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<ComboBox>().ToList();
            var models = picker.Single(c => c.Items.Contains("A2"));

            models.SelectedIndex = 1;   // A1 (502) ⇒ A2 (503): cổng đang là mặc định ⇒ đổi theo

            var draft = panel.Read();
            Assert.Equal(("A2", 503), (draft.ProfileId, draft.Port));
        });
    }
}
