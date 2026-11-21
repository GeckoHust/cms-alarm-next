using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-02d — icon Font Awesome cho nút / menu trang Thiết bị và hộp thoại (phiếu <c>docs/tasks/GD-02d-icon-nut-thiet-bi.md</c>).</summary>
public sealed class UiIconsTests
{
    [Fact]
    public void Button_gets_icon_sized_by_font_and_redrawn_on_color_change()
    {
        Sta.Run(() =>
        {
            using var button = new Button { Font = new Font("Segoe UI", 9.75F) };
            UiIcons.Set(button, IconChar.Plus);
            var first = button.Image!;

            Assert.Equal(IconChar.Plus, UiIcons.IconOf(button));
            Assert.Equal(UiIcons.ButtonIconSize(button), first.Height);
            Assert.Equal(TextImageRelation.ImageBeforeText, button.TextImageRelation);

            button.ForeColor = Color.Red;

            Assert.NotSame(first, button.Image);
            AssertDisposed(first);
        });
    }

    [Fact]
    public void Setting_another_icon_replaces_image_without_duplicate_handlers()
    {
        Sta.Run(() =>
        {
            using var button = new Button();
            UiIcons.Set(button, IconChar.ChevronUp);
            UiIcons.Set(button, IconChar.ChevronDown);
            var image = button.Image!;

            Assert.Equal(IconChar.ChevronDown, UiIcons.IconOf(button));

            // Một lần đổi màu chỉ tạo đúng một ảnh mới (nếu đăng ký lặp, ảnh vừa tạo bị thay tiếp và giải phóng)
            button.ForeColor = Color.Red;
            var after = button.Image!;
            Assert.NotSame(image, after);
            Assert.True(after.Width > 0);
        });
    }

    [Fact]
    public void Disposing_button_or_menu_item_releases_icon_image()
    {
        Sta.Run(() =>
        {
            var button = new Button();
            UiIcons.Set(button, IconChar.TrashCan);
            var image = button.Image!;
            button.Dispose();
            AssertDisposed(image);

            var item = new ToolStripMenuItem();
            UiIcons.Set(item, IconChar.TrashCan);
            var itemImage = item.Image!;
            item.Dispose();
            AssertDisposed(itemImage);
        });
    }

    [Fact]
    public void Menu_item_icon_follows_owner_image_scaling_size()
    {
        Sta.Run(() =>
        {
            using var menu = new ContextMenuStrip { ImageScalingSize = new Size(24, 24) };
            var item = new ToolStripMenuItem("x");
            UiIcons.Set(item, IconChar.Clone);

            menu.Items.Add(item);

            Assert.Equal(24, item.Image!.Height);
        });
    }

    [Fact]
    public void Devices_page_command_buttons_have_icons_and_no_hand_made_plus()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
            using var page = new DevicesPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
            page.Localize();

            var buttons = Descendants(page).OfType<Button>().ToList();
            foreach (var (key, icon) in new[]
            {
                ("Dev_AddDevice", IconChar.Plus), ("Dev_Clone", IconChar.Clone), ("Dev_AddChannel", IconChar.Plus),
            })
            {
                var button = Assert.Single(buttons, b => b.Text == UiText.Get(key));
                Assert.Equal(icon, UiIcons.IconOf(button));
                Assert.NotNull(button.Image);
            }

            // Sửa / Xoá có ở cả hai tab
            Assert.All(buttons.Where(b => b.Text == UiText.Get("Dev_Edit")), b => Assert.Equal(IconChar.PenToSquare, UiIcons.IconOf(b)));
            Assert.All(buttons.Where(b => b.Text == UiText.Get("Dev_Delete")), b => Assert.Equal(IconChar.TrashCan, UiIcons.IconOf(b)));
            Assert.Equal(2, buttons.Count(b => b.Text == UiText.Get("Dev_Delete")));
            Assert.DoesNotContain(buttons, b => b.Text.StartsWith('+'));

            // Nút thu / mở khung kênh nằm trong ô AutoSize của bảng: không bị cụt chữ (đã gặp "Ẩn kên")
            var toggle = Assert.Single(buttons, b => b.Text == UiText.Get("Dev_DetailHide") || b.Text == UiText.Get("Dev_DetailShow"));
            Assert.NotNull(UiIcons.IconOf(toggle));
            Assert.True(toggle.Width >= toggle.GetPreferredSize(Size.Empty).Width, $"nút {toggle.Text} rộng {toggle.Width} < cần {toggle.GetPreferredSize(Size.Empty).Width}");
        });
    }

    [Fact]
    public void Delete_dialog_buttons_have_icons_and_disabled_ok_icon_follows_secondary_style()
    {
        Sta.Run(() =>
        {
            using var dialog = new DeleteDevicesDialog(new DeleteImpact(2, 0, 0, 0), ["A", "B"], new RecordingErrorReporter());
            var buttons = Descendants(dialog).OfType<Button>().ToList();
            var ok = Assert.Single(buttons, b => b.Text == UiText.Format("Delete_Confirm", 2));
            var cancel = Assert.Single(buttons, b => b.Text == UiText.Get("Common_Cancel"));
            var disable = Assert.Single(buttons, b => b.Text == UiText.Get("Delete_DisableInstead"));

            Assert.Equal(IconChar.TrashCan, UiIcons.IconOf(ok));
            Assert.Equal(IconChar.Xmark, UiIcons.IconOf(cancel));
            Assert.Equal(IconChar.Ban, UiIcons.IconOf(disable));

            // Nút xoá nền đỏ chữ trắng ⇒ icon trắng; tắt ⇒ kiểu nút phụ (chữ sáng) ⇒ icon vẽ lại theo màu mới
            var filled = ok.Image!;
            ok.Enabled = false;
            Assert.NotSame(filled, ok.Image);
        });
    }

    private static void AssertDisposed(Image image) => Assert.ThrowsAny<ArgumentException>(() => _ = image.Width);

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}
