using ClosedXML.Excel;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DeviceWorkbookTests
{
    [Theory]
    [InlineData("vi-VN")]
    [InlineData("en-US")]
    public void Export_then_import_round_trips_every_field(string language)
    {
        using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 30, simulate: false);
        var devices = catalog.GetDevices();
        using var stream = new MemoryStream();

        var sites = catalog.GetSites().ToDictionary(s => s.Id, s => s.Name);
        DeviceWorkbook.Write(stream, devices, catalog.GetChannels(), catalog.GetSites(), System.Globalization.CultureInfo.GetCultureInfo(language));
        stream.Position = 0;
        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        var active = devices.Where(d => !d.Deleted).ToList();
        Assert.Equal(active.Count, result.Set.Devices.Count);
        Assert.Equal(active.Count * 12, result.Set.Channels.Count);
        foreach (var (device, row) in active.Zip(result.Set.Devices))
        {
            var s = device.Settings;
            Assert.Empty(row.Problems);
            // GD-02f: cột Site ghi tên site; thiết bị chưa có site ⇒ ô trống
            var siteName = s.SiteId is { } siteId ? sites[siteId] : string.Empty;
            Assert.Equal((s.Name, s.ProfileId, s.Host, s.Port, s.UnitId, siteName, s.Enabled, s.PollIntervalMs, s.Note),
                (row.Name, row.ProfileId, row.Host, row.Port!.Value, row.UnitId!.Value, row.SiteName, row.Enabled!.Value,
                    row.PollIntervalMs!.Value, row.Note));
        }

        // GD-02e: kênh ghi thiết bị bằng IP + cổng + unit (không còn mã)
        var addresses = active.Select(d => DeviceAddress.Of(d.Settings)).ToHashSet();
        Assert.All(result.Set.Channels, c =>
        {
            Assert.Empty(c.Problems);
            Assert.Contains(new DeviceAddress(c.DeviceHost, c.DevicePort!.Value, c.DeviceUnitId!.Value), addresses);
        });

        // Nhập lại đúng tệp vừa xuất: mọi dòng "không đổi"
        var preview = catalog.PreviewImport(result.Set);
        Assert.All(preview.Rows, r => Assert.Equal(ImportAction.Unchanged, r.Action));
    }

    [Fact]
    public void Site_named_local_means_the_local_site_and_creates_no_site()
    {
        // GD-05f: "Local" = site Local (ô trống), không tạo site mới tên "Local"; tên site khác giữ nguyên
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "IP";
            sheet.Cell(1, 2).Value = "Site";
            sheet.Cell(2, 1).Value = "10.0.0.1";
            sheet.Cell(2, 2).Value = "LOCAL ★";
            sheet.Cell(3, 1).Value = "10.0.0.2";
            sheet.Cell(3, 2).Value = "Kho mới";
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.Equal([string.Empty, "Kho mới"], result.Set.Devices.Select(r => r.SiteName));
    }

    [Fact]
    public void English_headers_blank_rows_and_missing_optional_columns()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "IP";
            sheet.Cell(1, 2).Value = "port";
            sheet.Cell(1, 3).Value = "Enabled";
            sheet.Cell(2, 1).Value = "10.0.0.1";
            sheet.Cell(2, 2).Value = 503;
            sheet.Cell(2, 3).Value = "Có";
            // dòng 3 trống
            sheet.Cell(4, 2).Value = "abc";
            sheet.Cell(4, 3).Value = "maybe";
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        Assert.Equal([2, 4], result.Set.Devices.Select(r => r.Row));
        var first = result.Set.Devices[0];
        Assert.Equal(("10.0.0.1", 503, true), (first.Host, first.Port!.Value, first.Enabled!.Value));
        Assert.Null(first.Name);   // không có cột ⇒ giữ nguyên khi cập nhật
        Assert.Null(first.SiteName);
        Assert.Empty(first.Problems);
        var second = result.Set.Devices[1];
        Assert.Equal(string.Empty, second.Host);   // có cột, ô trống
        Assert.Contains(second.Problems, p => p.Issue == DeviceIssue.ValueInvalid && p.Field == DeviceField.Port);
        Assert.Contains(second.Problems, p => p.Issue == DeviceIssue.ValueInvalid && p.Field == DeviceField.Enabled);
        Assert.Empty(result.Set.Channels);
    }

    [Fact]
    public void Missing_ip_column_is_a_file_problem()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "Tên";
            sheet.Cell(2, 1).Value = "Kho";
        });

        var result = DeviceWorkbook.Read(stream);

        var problem = Assert.Single(result.Problems);
        Assert.Equal(WorkbookIssue.ColumnMissing, problem.Issue);
        Assert.Empty(result.Set.Devices);
    }

    [Fact]
    public void Channel_sheet_values_are_parsed_and_checked()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "IP";
            sheet.Cell(2, 1).Value = "10.0.0.1";
        }, channels =>
        {
            channels.Cell(1, 1).Value = "IP";
            channels.Cell(1, 2).Value = "Cổng";
            channels.Cell(1, 3).Value = "Loại kênh";
            channels.Cell(1, 4).Value = "Số kênh";
            channels.Cell(1, 5).Value = "NO / NC";
            channels.Cell(2, 1).Value = "10.0.0.1";
            channels.Cell(2, 2).Value = 503;
            channels.Cell(2, 3).Value = "do";
            channels.Cell(2, 4).Value = 2;
            channels.Cell(2, 5).Value = "nc";
            channels.Cell(3, 1).Value = "10.0.0.1";
            channels.Cell(3, 3).Value = "AI";
            channels.Cell(3, 4).Value = "x";
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        var ok = result.Set.Channels[0];
        Assert.Equal(("10.0.0.1", 503, ChannelKind.DigitalOutput, 2, ContactType.NormallyClosed),
            (ok.DeviceHost, ok.DevicePort!.Value, ok.Kind, ok.Index, ok.Contact!.Value));
        Assert.Null(ok.DeviceUnitId);   // không có cột Unit ⇒ danh mục lấy mặc định
        var bad = result.Set.Channels[1];
        Assert.Contains(bad.Problems, p => p.Field == DeviceField.ChannelKind);
        Assert.Contains(bad.Problems, p => p.Field == DeviceField.ChannelIndex);
    }

    [Fact]
    public void Old_channel_sheet_with_device_code_instead_of_ip_is_reported()
    {
        // Tệp xuất trước GD-02e: sheet Kênh có cột "Mã thiết bị", không có IP ⇒ báo thiếu cột (xuất lại tệp)
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "IP";
            sheet.Cell(2, 1).Value = "10.0.0.1";
        }, channels =>
        {
            channels.Cell(1, 1).Value = "Mã thiết bị";
            channels.Cell(1, 2).Value = "Loại kênh";
            channels.Cell(1, 3).Value = "Số kênh";
            channels.Cell(2, 1).Value = "D001";
            channels.Cell(2, 2).Value = "DI";
            channels.Cell(2, 3).Value = 0;
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.Equal(WorkbookIssue.ColumnMissing, Assert.Single(result.Problems).Issue);
    }

    [Fact]
    public void Too_many_rows_are_rejected()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "IP";
            for (var r = 2; r <= DeviceWorkbook.MaxRows + 2; r++)
            {
                sheet.Cell(r, 1).Value = "10.0.0." + (r % 250 + 1);
            }
        });

        Assert.Equal(WorkbookIssue.TooManyRows, Assert.Single(DeviceWorkbook.Read(stream).Problems).Issue);
    }

    [Fact]
    public void Old_channel_zone_column_is_ignored_and_export_has_no_zone_column()
    {
        // GD-02g: kênh không còn vùng — tệp cũ có cột "Vùng" vẫn nhập được (cột bị bỏ qua); tệp xuất không còn cột này
        using var stream = Build(
            devices => devices.Cell(1, 1).Value = "IP",
            channels =>
            {
                string[] header = ["IP", "Loại kênh", "Số kênh", "Tên kênh", "Vùng"];
                for (var c = 0; c < header.Length; c++)
                {
                    channels.Cell(1, c + 1).Value = header[c];
                }

                channels.Cell(2, 1).Value = "10.0.0.1";
                channels.Cell(2, 2).Value = "DI";
                channels.Cell(2, 3).Value = 0;
                channels.Cell(2, 4).Value = "Cửa";
                channels.Cell(2, 5).Value = "Vùng A";
            });

        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        var row = Assert.Single(result.Set.Channels);
        Assert.Equal(("Cửa", 0), (row.Name, row.Index));
        Assert.Empty(row.Problems);

        using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 2, simulate: false);
        using var output = new MemoryStream();
        DeviceWorkbook.Write(output, catalog.GetDevices(), catalog.GetChannels(), catalog.GetSites(), UiText.Vietnamese);
        output.Position = 0;
        using var workbook = new XLWorkbook(output);
        var headers = workbook.Worksheet(2).Row(1).CellsUsed().Select(c => c.GetString()).ToList();
        Assert.DoesNotContain("Vùng", headers);
        Assert.Contains("Tên kênh", headers);
    }

    private static MemoryStream Build(Action<IXLWorksheet> devices, Action<IXLWorksheet>? channels = null)
    {
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            devices(workbook.Worksheets.Add(UiText.GetFor("Xlsx_SheetDevices", UiText.English)));
            if (channels is not null)
            {
                channels(workbook.Worksheets.Add(UiText.GetFor("Xlsx_SheetChannels", UiText.Vietnamese)));
            }

            workbook.SaveAs(stream);
        }

        stream.Position = 0;
        return stream;
    }
}
