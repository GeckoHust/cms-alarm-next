using ClosedXML.Excel;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Cameras;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>CAM-07: tệp Excel camera (không mật khẩu, VI / EN) và hộp xem trước nhập.</summary>
public sealed class CameraWorkbookTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin") { Permissions = PermissionSet.Administrator };

    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;
    private readonly RecordingErrorReporter _errors = new();

    public CameraWorkbookTests() => _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);

    private ICameraCatalog Cameras => _demo.Services.Cameras;

    private IReadOnlyList<DeviceSite> Sites => _demo.Services.Devices.GetSites();

    public void Dispose()
    {
        UiText.SetCulture(UiText.Vietnamese);
        _demo.Dispose();
        _temp.Dispose();
        Assert.Empty(_errors.Reports);
    }

    [Theory]
    [InlineData("vi-VN")]
    [InlineData("en-US")]
    public async Task Export_then_import_changes_nothing(string language)
    {
        // Có site, tắt, ghi chú để mọi cột đều có giá trị
        var some = Cameras.GetCameras().First(c => !c.Deleted && c.Settings.Type == CameraType.Hikvision);
        await Cameras.UpdateCamerasAsync([some.Id], new CameraPatch(new CameraSiteChange(Sites[0].Id), false), Admin, default);

        var read = CameraWorkbook.Read(Export(language), Sites);
        var plan = Cameras.PreviewImport(read.Rows);

        Assert.True(read.Succeeded);
        Assert.Equal(Cameras.GetCameras().Count(c => !c.Deleted), read.Rows.Count);
        Assert.All(plan.Rows, r => Assert.True(r.Action == CameraImportAction.Unchanged, $"{r.Key}: {r.Action} {string.Join(',', r.Problems)} {string.Join(',', r.ChangedFields)}"));
        var version = Cameras.ConfigurationVersion;
        Assert.True((await Cameras.ApplyImportAsync(read.Rows, Admin, default)).Succeeded);
        Assert.Equal(version, Cameras.ConfigurationVersion);
    }

    [Fact]
    public void File_has_no_password_and_no_account_inside_links()
    {
        // Dữ liệu cũ lỡ có tài khoản trong link: vẫn không ra tệp
        var leaked = new Camera(Guid.NewGuid(), 1,
            new CameraDraft("Link cũ", CameraType.CustomRtsp, new CustomRtspConnection("rtsp://u:bimat@10.0.0.1/a", "rtsp://u:bimat@10.0.0.1/user=u&password=bimat"), "admin", null, true, ""),
            true, false);
        using var stream = new MemoryStream();
        CameraWorkbook.Write(stream, [.. Cameras.GetCameras(), leaked], Servers(), Sites, UiText.Vietnamese);
        stream.Position = 0;
        using var workbook = new XLWorkbook(stream);
        var texts = workbook.Worksheets.SelectMany(s => s.CellsUsed()).Select(c => c.GetString()).ToList();

        Assert.DoesNotContain(texts, t => t.Contains("bimat", StringComparison.OrdinalIgnoreCase) || t.Contains("ENC1", StringComparison.Ordinal));
        Assert.DoesNotContain(UiText.GetFor("XlsxCam_Password", UiText.Vietnamese), texts);
        Assert.Contains("rtsp://10.0.0.1/a", texts);
    }

    [Fact]
    public void Deleted_cameras_are_not_exported()
    {
        var names = CameraWorkbook.Read(Export("vi-VN"), Sites).Rows.Select(r => r.Name).ToList();

        Assert.DoesNotContain("Camera đã tháo", names);
        Assert.Contains("Cổng chính", names);
    }

    [Fact]
    public void Names_that_look_like_formulas_stay_text()
    {
        var camera = new Camera(Guid.NewGuid(), 1, new CameraDraft("=1+1", CameraType.Dahua, new VendorConnection("10.0.0.1", 554, 1), "", null, true, "@SUM(A1)"), false, false);
        using var stream = new MemoryStream();
        CameraWorkbook.Write(stream, [camera], Servers(), Sites, UiText.Vietnamese);
        stream.Position = 0;
        using (var workbook = new XLWorkbook(stream))
        {
            Assert.All(workbook.Worksheet(1).CellsUsed(), c => Assert.False(c.HasFormula));
        }

        stream.Position = 0;
        var row = Assert.Single(CameraWorkbook.Read(stream, Sites).Rows);
        Assert.Equal(("=1+1", "@SUM(A1)"), (row.Name, row.Note));
    }

    [Fact]
    public void Headers_of_both_languages_and_type_codes_are_accepted_and_extra_columns_ignored()
    {
        var read = ReadSheet(
            ["Camera type", "Địa chỉ", "Cột lạ", "RTSP port", "In use"],
            ["Hikvision", "10.0.0.1", "bỏ qua", 8554, "No"],
            ["UniviewNvr", "10.0.0.2", "", "", "1"],
            ["", "", "", "", ""],
            ["custom rtsp", "", "", "", ""]);

        Assert.Equal([CameraType.Hikvision, CameraType.UniviewNvr, CameraType.CustomRtsp], read.Rows.Select(r => r.Type!.Value));
        Assert.Equal([2, 3, 5], read.Rows.Select(r => r.Row));   // dòng trống bỏ qua, số dòng giữ như trong tệp
        Assert.Equal((8554, false), (read.Rows[0].Port, read.Rows[0].Enabled));
        Assert.Equal((null, true), (read.Rows[1].Port, read.Rows[1].Enabled));
        Assert.Null(read.Rows[0].Name);   // không có cột
        Assert.Null(read.Rows[0].Site);
        Assert.Null(read.Rows[0].Note);
    }

    [Fact]
    public void Unreadable_values_are_reported_per_field()
    {
        var read = ReadSheet(
            ["Loại camera", "Cổng RTSP", "Kênh số", "Sử dụng", "Site", "Id kênh VMS"],
            ["không có loại này", "abc", "1.5", "có lẽ", "Site không có", "không phải id"],
            ["VMS Pro", "", "", "", "", "không phải id"]);

        Assert.Equal(
            [CameraField.Type, CameraField.Enabled, CameraField.Site, CameraField.Port, CameraField.Channel],
            read.Rows[0].Problems.Select(p => p.Field!.Value));
        Assert.Equal(CameraIssue.SiteNotFound, read.Rows[0].Problems.Single(p => p.Field == CameraField.Site).Issue);
        Assert.Equal([new CameraProblem(CameraIssue.ValueInvalid, CameraField.VmsChannel)], read.Rows[1].Problems);
        Assert.All(Cameras.PreviewImport(read.Rows).Rows, r => Assert.Equal(CameraImportAction.Error, r.Action));
    }

    [Fact]
    public void Site_is_matched_by_name_and_blank_means_no_site()
    {
        var read = ReadSheet(["Loại camera", "Địa chỉ", "Site"], ["Dahua", "10.0.0.1", Sites[0].Name.ToUpperInvariant()], ["Dahua", "10.0.0.2", ""]);

        Assert.Equal(new CameraSiteChange(Sites[0].Id), read.Rows[0].Site);
        Assert.Equal(new CameraSiteChange(null), read.Rows[1].Site);
    }

    [Fact]
    public void Site_named_local_means_the_local_site()
    {
        // GD-05f: ô Site ghi "Local" (có / không ★, không phân biệt hoa / thường) = site Local, như ô trống — không báo "site không có"
        var read = ReadSheet(["Loại camera", "Địa chỉ", "Site"], ["Dahua", "10.0.0.1", "Local"], ["Dahua", "10.0.0.2", "local ★"]);

        Assert.All(read.Rows, r => Assert.Equal(new CameraSiteChange(null), r.Site));
        Assert.All(read.Rows, r => Assert.DoesNotContain(r.Problems, p => p.Field == CameraField.Site));
    }

    [Theory]
    [InlineData("Mật khẩu")]
    [InlineData("password")]
    public void A_password_column_is_refused(string header)
    {
        var read = ReadSheet(["Loại camera", "Địa chỉ", header], ["Dahua", "10.0.0.1", "bimat"]);

        Assert.Empty(read.Rows);
        Assert.Equal(CameraWorkbookIssue.PasswordColumn, Assert.Single(read.Problems).Issue);
    }

    [Fact]
    public void Wrong_files_are_refused()
    {
        Assert.Equal(CameraWorkbookIssue.ColumnMissing, Assert.Single(ReadSheet(["Tên camera", "Địa chỉ"], ["A", "10.0.0.1"]).Problems).Issue);
        Assert.Equal(CameraWorkbookIssue.ColumnMissing, Assert.Single(ReadSheet([]).Problems).Issue);

        var rows = Enumerable.Range(0, CameraWorkbook.MaxRows + 1).Select(i => new object[] { "Dahua", "10.0.0." + i }).ToArray();
        Assert.Equal(CameraWorkbookIssue.TooManyRows, Assert.Single(ReadSheet(["Loại camera", "Địa chỉ"], rows).Problems).Issue);
    }

    [Fact]
    public void Every_workbook_issue_and_column_has_text_in_both_languages()
    {
        var keys = UiText.AllKeys();
        Assert.All(Enum.GetNames<CameraWorkbookIssue>(), n => Assert.Contains("XlsxCam_Issue_" + n, keys));
        Assert.All(Enum.GetNames<CameraImportAction>(), n => Assert.Contains("Import_" + n, keys));
        Assert.All(Enum.GetValues<CameraField>(), f => Assert.Contains("XlsxCam_" + f, keys));
    }

    // ───────────── Hộp xem trước

    [Fact]
    public void Preview_blocks_errors_and_shows_them_first()
    {
        Sta.Run(() =>
        {
            var plan = new CameraImportPlan(
            [
                new CameraImportPlanRow(2, "A", CameraImportAction.Create, [], []),
                new CameraImportPlanRow(3, "B", CameraImportAction.Error, [], [new CameraProblem(CameraIssue.HostInvalid, CameraField.Host)]),
            ]);
            using var dialog = new CameraImportDialog("a.xlsx", plan, () => throw new InvalidOperationException(), _errors);

            Assert.False(dialog.CanApply);
            Assert.Equal(1, dialog.GridRowCount);
        });
    }

    [Fact]
    public void Preview_with_nothing_to_save_cannot_be_applied()
    {
        Sta.Run(() =>
        {
            using var dialog = new CameraImportDialog("a.xlsx", new CameraImportPlan([new CameraImportPlanRow(2, "A", CameraImportAction.Unchanged, [], [])]), () => null, _errors);

            Assert.False(dialog.CanApply);
            Assert.Equal(1, dialog.GridRowCount);
        });
    }

    [Fact]
    public void Apply_errors_name_the_row_in_the_file_and_success_closes()
    {
        Sta.Run(() =>
        {
            var plan = new CameraImportPlan(
                [new CameraImportPlanRow(2, "A", CameraImportAction.Create, [], []), new CameraImportPlanRow(7, "B", CameraImportAction.Update, [CameraField.Name], [])]);
            var answer = CameraWriteResult.Failure([(1, new CameraProblem(CameraIssue.DuplicateStream, CameraField.Host))]);
            using var dialog = new CameraImportDialog("a.xlsx", plan, () => Task.FromResult(answer), _errors);
            Assert.True(dialog.CanApply);

            dialog.ApplyAsync().GetAwaiter().GetResult();
            Assert.Equal("Dòng 7: Địa chỉ: đã có camera khác cùng luồng", dialog.ProblemText);
            Assert.Equal(DialogResult.None, dialog.DialogResult);

            answer = CameraWriteResult.Success([Guid.NewGuid()]);
            dialog.ApplyAsync().GetAwaiter().GetResult();
            Assert.Equal(DialogResult.OK, dialog.DialogResult);
        });
    }

    [Fact]
    public void Preview_dialog_is_translated()
    {
        Sta.Run(() =>
        {
            UiText.ResetMissingKeys();
            foreach (var culture in new[] { UiText.Vietnamese, UiText.English })
            {
                UiText.SetCulture(culture);
                var rows = Enum.GetValues<CameraField>().Select((f, i) => new CameraImportPlanRow(i + 2, "A", CameraImportAction.Update, [f], [])).ToList();
                using var dialog = new CameraImportDialog("a.xlsx", new CameraImportPlan(rows), () => null, _errors);
                var grid = Descendants(dialog).OfType<DataGridView>().Single();
                Assert.All(grid.Rows.Cast<DataGridViewRow>(), r => Assert.NotEqual(string.Empty, r.Cells["detail"].Value));
            }

            Assert.Empty(UiText.MissingKeys);
        });
    }

    private Dictionary<Guid, VmsServer> Servers() => Cameras.GetVmsServers().ToDictionary(s => s.Id);

    private MemoryStream Export(string language)
    {
        var stream = new MemoryStream();
        CameraWorkbook.Write(stream, Cameras.GetCameras(), Servers(), Sites, System.Globalization.CultureInfo.GetCultureInfo(language));
        stream.Position = 0;
        return stream;
    }

    private CameraWorkbookResult ReadSheet(string[] headers, params object[][] rows)
    {
        using var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add("Camera");
            for (var c = 0; c < headers.Length; c++)
            {
                sheet.Cell(1, c + 1).Value = headers[c];
            }

            for (var r = 0; r < rows.Length; r++)
            {
                for (var c = 0; c < rows[r].Length; c++)
                {
                    sheet.Cell(r + 2, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
                }
            }

            workbook.SaveAs(stream);
        }

        stream.Position = 0;
        return CameraWorkbook.Read(stream, Sites);
    }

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
