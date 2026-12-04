using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Sites;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-05k: ô số theo mẫu VMS Pro — màu số, số ngay dưới nhãn và cách đáy ô, các số trong hàng thẳng hàng. Chỉ dựng control trong bộ nhớ.</summary>
public sealed class StatTileTests
{
    private static readonly string[] OverviewCaptions = ["Tile_Sites", "Tile_DevicesOnline", "Tile_DevicesLost", "Tile_CamerasOnline", "Tile_Alarms", "Tile_Troubles"];
    private static readonly string[] DashboardCaptions = ["Tile_DevicesOnline", "Tile_DevicesLost", "Tile_DevicesUnknown", "Tile_CamerasOnline", "Tile_Alarms"];

    [Fact]
    public void Count_is_white_when_zero_or_unknown_and_colored_when_positive() => Sta.Run(() =>
    {
        using var tile = new StatTile("tile", "Tile_Alarms");

        tile.ShowCount(null, UiTheme.MetricAlarm);
        Assert.Equal("—", tile.Value.Text);
        Assert.Equal(UiTheme.TextPrimary, tile.Value.ForeColor);

        tile.ShowCount(0, UiTheme.MetricAlarm);
        Assert.Equal(UiFormat.Number(0), tile.Value.Text);
        Assert.Equal(UiTheme.TextPrimary, tile.Value.ForeColor);

        tile.ShowCount(1234, UiTheme.MetricTrouble);
        Assert.Equal(UiFormat.Number(1234), tile.Value.Text);
        Assert.Equal(UiTheme.MetricTrouble, tile.Value.ForeColor);
    });

    [Fact]
    public void Ratio_is_green_when_all_active_connected_and_cyan_when_some_are_not() => Sta.Run(() =>
    {
        using var tile = new StatTile("tile", "Tile_DevicesOnline");

        tile.ShowRatio(null);
        Assert.Equal("—", tile.Value.Text);
        Assert.Equal(UiTheme.TextPrimary, tile.Value.ForeColor);

        // Không có đối tượng nào đang bật (chưa có / tắt hết) ⇒ trắng
        tile.ShowRatio(ConnectionCounts.Empty);
        Assert.Equal(UiText.Format("SiteCard_Ratio", UiFormat.Number(0), UiFormat.Number(0)), tile.Value.Text);
        Assert.Equal(UiTheme.TextPrimary, tile.Value.ForeColor);
        tile.ShowRatio(new ConnectionCounts(Total: 3, Connected: 0, Disconnected: 0, Disabled: 3, Unknown: 0));
        Assert.Equal(UiTheme.TextPrimary, tile.Value.ForeColor);

        // Đủ: thiết bị tắt không tính
        tile.ShowRatio(new ConnectionCounts(Total: 5, Connected: 4, Disconnected: 0, Disabled: 1, Unknown: 0));
        Assert.Equal(UiText.Format("SiteCard_Ratio", UiFormat.Number(4), UiFormat.Number(4)), tile.Value.Text);
        Assert.Equal(UiTheme.MetricOk, tile.Value.ForeColor);

        // Thiếu (mất kết nối hoặc chưa rõ) ⇒ xanh lơ; màu đỏ / vàng thuộc ô riêng
        tile.ShowRatio(new ConnectionCounts(Total: 116, Connected: 0, Disconnected: 0, Disabled: 0, Unknown: 116));
        Assert.Equal(UiText.Format("SiteCard_Ratio", UiFormat.Number(0), UiFormat.Number(116)), tile.Value.Text);
        Assert.Equal(UiTheme.MetricInfo, tile.Value.ForeColor);
    });

    /// <summary>Bề ngang hàng ô số ở cửa sổ 1024 px (~770 px) và 1280 px (~1030 px); trang tối thiểu 740 px.</summary>
    [Theory]
    [InlineData(740, "vi", false)]
    [InlineData(770, "vi", false)]
    [InlineData(1030, "vi", false)]
    [InlineData(740, "en", false)]
    [InlineData(1030, "en", false)]
    [InlineData(740, "vi", true)]
    [InlineData(1030, "vi", true)]
    [InlineData(740, "en", true)]
    [InlineData(1030, "en", true)]
    public void Numbers_sit_right_under_captions_clear_of_the_bottom_and_aligned(int width, string language, bool dashboard) => Sta.Run(() =>
    {
        UiText.SetCulture(UiText.FromLanguageCode(language));
        using var form = new Form
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, Font = UiTheme.BodyFont,
            ClientSize = new Size(width, 300),
        };
        try
        {
            var row = new StatTileRow { Dock = DockStyle.Top };
            var tiles = (dashboard ? DashboardCaptions : OverviewCaptions).Select((key, i) => new StatTile("tile" + i, key)).ToArray();
            foreach (var tile in tiles)
            {
                row.Add(tile);
            }

            form.Controls.Add(row);
            form.Show();
            foreach (var tile in tiles)
            {
                tile.Localize();
                // Tỉ lệ 3 chữ số như CSDL thử (116 thiết bị)
                tile.ShowRatio(new ConnectionCounts(Total: 116, Connected: 116, Disconnected: 0, Disabled: 0, Unknown: 0));
            }

            row.PerformLayout();
            var valueTop = tiles[0].Top + tiles[0].Value.Top;
            for (var i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                var caption = Assert.Single(tile.Controls.OfType<Label>(), c => c.Name == tile.Name + "Caption");
                Assert.True(row.ClientRectangle.Contains(tile.Bounds), $"Ô '{caption.Text}' tràn hàng: {tile.Bounds}.");
                if (i > 0)
                {
                    Assert.True(tiles[i - 1].Right < tile.Left, $"Ô '{caption.Text}' chồng ô trước.");
                }

                var neededCaption = TextRenderer.MeasureText(caption.Text, caption.Font, new Size(caption.Width, int.MaxValue), TextFormatFlags.WordBreak);
                Assert.True(neededCaption.Height <= caption.Height && neededCaption.Width <= caption.Width, $"Nhãn bị cắt: '{caption.Text}' ({caption.Size}, cần {neededCaption}).");
                var neededValue = TextRenderer.MeasureText(tile.Value.Text, tile.Value.Font);
                Assert.True(neededValue.Width <= tile.Value.Width && neededValue.Height <= tile.Value.Height, $"Số bị cắt: '{tile.Value.Text}' ({tile.Value.Size}, cần {neededValue}).");

                // Số ngay dưới nhãn, cách đáy ô; mọi số cùng hàng thẳng nhau
                Assert.InRange(tile.Value.Top - caption.Bottom, 0, tile.LogicalToDeviceUnits(8));
                Assert.True(tile.Height - tile.Value.Bottom >= tile.LogicalToDeviceUnits(8), $"Số '{caption.Text}' sát đáy ô: còn {tile.Height - tile.Value.Bottom} px.");
                Assert.Equal(valueTop, tile.Top + tile.Value.Top);
            }

            Assert.Equal(tiles[0].Bottom + row.LogicalToDeviceUnits(6), row.Height);
        }
        finally
        {
            form.Close();
            UiText.SetCulture(UiText.Vietnamese);
        }
    });

    [Fact]
    public void Wide_row_keeps_captions_on_one_line_so_tiles_stay_short() => Sta.Run(() =>
    {
        using var form = new Form
        {
            StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, Font = UiTheme.BodyFont,
            ClientSize = new Size(1030, 300),
        };
        try
        {
            var row = new StatTileRow { Dock = DockStyle.Top };
            var tiles = OverviewCaptions.Select((key, i) => new StatTile("tile" + i, key)).ToArray();
            foreach (var tile in tiles)
            {
                row.Add(tile);
            }

            form.Controls.Add(row);
            form.Show();
            foreach (var tile in tiles)
            {
                tile.Localize();
                tile.ShowRatio(new ConnectionCounts(Total: 116, Connected: 116, Disconnected: 0, Disabled: 0, Unknown: 0));
            }

            row.PerformLayout();
            var oneLine = TextRenderer.MeasureText("Ag", form.Font).Height;
            Assert.Equal(oneLine, tiles[0].CaptionHeight);
            // Đủ chỗ ⇒ số giữ cỡ lớn nhất
            Assert.All(tiles, t => Assert.Equal(16F, t.Value.Font.SizeInPoints));

            // Hẹp lại tới mức nhãn dài xuống dòng (dưới mức tối thiểu 740 px của trang) ⇒ mọi ô cùng cao hơn, số vẫn thẳng hàng, số thu nhỏ;
            // số vừa ô ở bề ngang tối thiểu được kiểm ở Numbers_sit_right_under_captions...
            form.ClientSize = new Size(560, 300);
            row.PerformLayout();
            Assert.True(tiles[0].CaptionHeight > oneLine);
            Assert.All(tiles, t => Assert.Equal(tiles[0].CaptionHeight, t.CaptionHeight));
            Assert.All(tiles, t => Assert.Equal(tiles[0].Height, t.Height));
            Assert.All(tiles, t => Assert.True(t.Value.Font.SizeInPoints < 16F));
        }
        finally
        {
            form.Close();
        }
    });
}
