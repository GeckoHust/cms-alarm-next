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

        DeviceWorkbook.Write(stream, devices, catalog.GetChannels(), System.Globalization.CultureInfo.GetCultureInfo(language));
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
            Assert.Equal((s.Code, s.Name, s.ProfileId, s.Host, s.Port, s.UnitId, s.Site, s.Area, s.Enabled, s.PollIntervalMs, s.Note),
                (row.Code, row.Name, row.ProfileId, row.Host, row.Port!.Value, row.UnitId!.Value, row.Site, row.Area, row.Enabled!.Value,
                    row.PollIntervalMs!.Value, row.Note));
        }

        // Nhập lại đúng tệp vừa xuất: mọi dòng "không đổi"
        var preview = catalog.PreviewImport(result.Set);
        Assert.All(preview.Rows, r => Assert.Equal(ImportAction.Unchanged, r.Action));
    }

    [Fact]
    public void English_headers_blank_rows_and_missing_optional_columns()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "Code";
            sheet.Cell(1, 2).Value = "IP";
            sheet.Cell(1, 3).Value = "port";
            sheet.Cell(1, 4).Value = "Enabled";
            sheet.Cell(2, 1).Value = "A-1";
            sheet.Cell(2, 2).Value = "10.0.0.1";
            sheet.Cell(2, 3).Value = 503;
            sheet.Cell(2, 4).Value = "Có";
            // dòng 3 trống
            sheet.Cell(4, 1).Value = "A-2";
            sheet.Cell(4, 3).Value = "abc";
            sheet.Cell(4, 4).Value = "maybe";
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        Assert.Equal([2, 4], result.Set.Devices.Select(r => r.Row));
        var first = result.Set.Devices[0];
        Assert.Equal(("A-1", "10.0.0.1", 503, true), (first.Code, first.Host, first.Port!.Value, first.Enabled!.Value));
        Assert.Null(first.Name);   // không có cột ⇒ giữ nguyên khi cập nhật
        Assert.Null(first.Site);
        Assert.Empty(first.Problems);
        var second = result.Set.Devices[1];
        Assert.Equal(string.Empty, second.Host);   // có cột, ô trống
        Assert.Contains(second.Problems, p => p.Issue == DeviceIssue.ValueInvalid && p.Field == DeviceField.Port);
        Assert.Contains(second.Problems, p => p.Issue == DeviceIssue.ValueInvalid && p.Field == DeviceField.Enabled);
        Assert.Empty(result.Set.Channels);
    }

    [Fact]
    public void Missing_code_column_is_a_file_problem()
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
            sheet.Cell(1, 1).Value = "Mã";
            sheet.Cell(2, 1).Value = "A-1";
        }, channels =>
        {
            channels.Cell(1, 1).Value = "Device code";
            channels.Cell(1, 2).Value = "Loại kênh";
            channels.Cell(1, 3).Value = "Số kênh";
            channels.Cell(1, 4).Value = "NO / NC";
            channels.Cell(2, 1).Value = "A-1";
            channels.Cell(2, 2).Value = "do";
            channels.Cell(2, 3).Value = 2;
            channels.Cell(2, 4).Value = "nc";
            channels.Cell(3, 1).Value = "A-1";
            channels.Cell(3, 2).Value = "AI";
            channels.Cell(3, 3).Value = "x";
        });

        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        var ok = result.Set.Channels[0];
        Assert.Equal((ChannelKind.DigitalOutput, 2, ContactType.NormallyClosed), (ok.Kind, ok.Index, ok.Contact!.Value));
        Assert.Null(ok.Zone);
        var bad = result.Set.Channels[1];
        Assert.Contains(bad.Problems, p => p.Field == DeviceField.ChannelKind);
        Assert.Contains(bad.Problems, p => p.Field == DeviceField.ChannelIndex);
    }

    [Fact]
    public void Too_many_rows_are_rejected()
    {
        using var stream = Build(sheet =>
        {
            sheet.Cell(1, 1).Value = "Code";
            for (var r = 2; r <= DeviceWorkbook.MaxRows + 2; r++)
            {
                sheet.Cell(r, 1).Value = "D" + r;
            }
        });

        Assert.Equal(WorkbookIssue.TooManyRows, Assert.Single(DeviceWorkbook.Read(stream).Problems).Issue);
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
