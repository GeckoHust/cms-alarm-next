using ClosedXML.Excel;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GD-02f: danh mục Site một cấp (thay Địa điểm / Khu vực) trên danh mục mẫu — luật dùng chung cho bản lưu CSDL (DB-02).
/// </summary>
public sealed class SiteCatalogTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin");
    private readonly DemoDeviceCatalog _catalog = new(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 40, simulate: false);

    private readonly Dictionary<Guid, int> _cameraCounts = [];

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task Site_used_by_a_camera_cannot_be_deleted()
    {
        // CAM-02: camera (kể cả đã xoá mềm) giữ site như thiết bị — hàm do danh mục camera cung cấp
        var site = (await _catalog.CreateSiteAsync("Chỉ có camera", string.Empty, Admin, default)).Ids[0];
        var used = true;
        _catalog.SiteInUseElsewhere = id => used && id == site;

        var blocked = await _catalog.DeleteSiteAsync(site, Admin, default);
        used = false;
        var allowed = await _catalog.DeleteSiteAsync(site, Admin, default);

        Assert.Equal(DeviceIssue.SiteNotEmpty, Assert.Single(blocked.Problems).Problem.Issue);
        Assert.True(allowed.Succeeded);
    }

    [Fact]
    public void Demo_has_sites_sorted_by_name_and_some_devices_without_site()
    {
        var sites = _catalog.GetSites();

        Assert.NotEmpty(sites);
        Assert.Equal(sites.Select(s => s.Name).Order(StringComparer.CurrentCultureIgnoreCase), sites.Select(s => s.Name));
        var ids = sites.Select(s => s.Id).ToHashSet();
        Assert.All(_catalog.GetDevices(), d => Assert.True(d.Settings.SiteId is null || ids.Contains(d.Settings.SiteId.Value)));
        Assert.Contains(_catalog.GetDevices(), d => d.Settings.SiteId is null);
    }

    [Fact]
    public async Task Site_name_is_required_unique_ignoring_case_and_limited_in_length()
    {
        var existing = _catalog.GetSites()[0];

        var created = await _catalog.CreateSiteAsync("  Kho mới  ", "Tầng 2", Admin, default);
        var duplicate = await _catalog.CreateSiteAsync(existing.Name.ToUpperInvariant(), string.Empty, Admin, default);
        var blank = await _catalog.CreateSiteAsync("   ", string.Empty, Admin, default);
        var tooLong = await _catalog.CreateSiteAsync(new string('x', DeviceSite.MaxNameLength + 1), string.Empty, Admin, default);

        Assert.True(created.Succeeded);
        var site = _catalog.GetSites().Single(s => s.Id == created.Ids[0]);
        Assert.Equal(("Kho mới", "Tầng 2", 1L), (site.Name, site.Description, site.Revision));
        Assert.Equal(DeviceIssue.SiteNameDuplicate, Assert.Single(duplicate.Problems).Problem.Issue);
        Assert.Equal(DeviceIssue.SiteNameRequired, Assert.Single(blank.Problems).Problem.Issue);
        Assert.Equal(DeviceIssue.SiteTextTooLong, Assert.Single(tooLong.Problems).Problem.Issue);
    }

    [Fact]
    public async Task Rename_checks_revision_and_duplicates_and_keeps_devices_attached()
    {
        var sites = _catalog.GetSites();
        var site = sites[0];
        var devicesBefore = _catalog.GetDevices().Count(d => d.Settings.SiteId == site.Id);

        var clash = await _catalog.UpdateSiteAsync(site.Id, site.Revision, sites[1].Name, string.Empty, Admin, default);
        var renamed = await _catalog.UpdateSiteAsync(site.Id, site.Revision, "Kho đổi tên", "ghi chú", Admin, default);
        var stale = await _catalog.UpdateSiteAsync(site.Id, site.Revision, "Lần hai", string.Empty, Admin, default);
        var sameNameOtherCase = await _catalog.UpdateSiteAsync(site.Id, site.Revision + 1, "KHO ĐỔI TÊN", string.Empty, Admin, default);

        Assert.Equal(DeviceIssue.SiteNameDuplicate, Assert.Single(clash.Problems).Problem.Issue);
        Assert.True(renamed.Succeeded);
        Assert.Equal(DeviceIssue.ModifiedElsewhere, Assert.Single(stale.Problems).Problem.Issue);
        Assert.True(sameNameOtherCase.Succeeded);   // đổi hoa / thường tên của chính nó: không phải trùng
        Assert.Equal(devicesBefore, _catalog.GetDevices().Count(d => d.Settings.SiteId == site.Id));
    }

    [Fact]
    public async Task Site_with_devices_even_deleted_ones_cannot_be_deleted()
    {
        var created = await _catalog.CreateSiteAsync("Kho tạm", string.Empty, Admin, default);
        var siteId = created.Ids[0];
        var device = await _catalog.SaveAsync(null, 0, Draft("10.50.0.1", siteId), Admin, default);
        await _catalog.DeleteAsync([device.Ids[0]], Admin, default);   // xoá mềm — vẫn khôi phục được nên vẫn giữ site

        var blocked = await _catalog.DeleteSiteAsync(siteId, Admin, default);
        var empty = await _catalog.CreateSiteAsync("Kho trống", string.Empty, Admin, default);
        var deleted = await _catalog.DeleteSiteAsync(empty.Ids[0], Admin, default);
        var again = await _catalog.DeleteSiteAsync(empty.Ids[0], Admin, default);

        Assert.Equal(DeviceIssue.SiteNotEmpty, Assert.Single(blocked.Problems).Problem.Issue);
        Assert.True(deleted.Succeeded);
        Assert.DoesNotContain(_catalog.GetSites(), s => s.Id == empty.Ids[0]);
        Assert.Equal(DeviceIssue.SiteNotFound, Assert.Single(again.Problems).Problem.Issue);
    }

    [Fact]
    public async Task Device_must_point_to_an_existing_site()
    {
        var unknown = await _catalog.SaveAsync(null, 0, Draft("10.50.0.2", Guid.NewGuid()), Admin, default);
        var noSite = await _catalog.SaveAsync(null, 0, Draft("10.50.0.3", null), Admin, default);

        Assert.Contains(unknown.Problems, p => p.Problem == new DeviceProblem(DeviceIssue.SiteNotFound, DeviceField.Site));
        Assert.True(noSite.Succeeded);
    }

    [Fact]
    public async Task Bulk_edit_sets_or_clears_the_site()
    {
        var site = _catalog.GetSites()[1];
        var ids = _catalog.GetDevices().Where(d => !d.Deleted).Take(3).Select(d => d.Id).ToList();

        var set = await _catalog.UpdateManyAsync(ids, new DevicePatch(Site: new SiteChange(site.Id)), Admin, default);
        Assert.True(set.Succeeded);
        Assert.All(ids, id => Assert.Equal(site.Id, Device(id).Settings.SiteId));

        var keep = await _catalog.UpdateManyAsync(ids, new DevicePatch(PollIntervalMs: 1000), Admin, default);
        Assert.True(keep.Succeeded);
        Assert.All(ids, id => Assert.Equal(site.Id, Device(id).Settings.SiteId));   // không tick Site ⇒ giữ

        var clear = await _catalog.UpdateManyAsync(ids, new DevicePatch(Site: new SiteChange(null)), Admin, default);
        Assert.True(clear.Succeeded);
        Assert.All(ids, id => Assert.Null(Device(id).Settings.SiteId));

        var unknown = await _catalog.UpdateManyAsync(ids, new DevicePatch(Site: new SiteChange(Guid.NewGuid())), Admin, default);
        Assert.Equal(DeviceIssue.SiteNotFound, Assert.Single(unknown.Problems).Problem.Issue);
        Assert.All(ids, id => Assert.Null(Device(id).Settings.SiteId));
    }

    [Fact]
    public async Task Import_matches_site_names_ignoring_case_and_creates_missing_sites_atomically()
    {
        var existingSite = _catalog.GetSites()[0];
        var existingDevice = _catalog.GetDevices().First(d => !d.Deleted && d.Settings.SiteId is not null);
        var sitesBefore = _catalog.GetSites().Count;
        var set = new DeviceImportSet(
        [
            Row(2, "10.60.0.1", existingSite.Name.ToUpperInvariant()),
            Row(3, "10.60.0.2", "Kho Hải Phòng"),
            Row(4, "10.60.0.3", "kho hải phòng"),
            Row(5, existingDevice.Settings.Host, string.Empty) with
            {
                Name = null,
                ProfileId = null,
                Port = existingDevice.Settings.Port,
                UnitId = existingDevice.Settings.UnitId,
            },
        ], []);

        var preview = _catalog.PreviewImport(set);

        Assert.True(preview.CanApply);
        Assert.Equal(["Kho Hải Phòng"], preview.SitesToCreate);   // hai cách viết hoa / thường ⇒ một site
        Assert.Equal(sitesBefore, _catalog.GetSites().Count);       // xem trước không ghi gì
        var clearRow = preview.Rows.Single(r => r.Row == 5);
        Assert.Equal((ImportAction.Update, DeviceField.Site), (clearRow.Action, Assert.Single(clearRow.ChangedFields)));

        var applied = await _catalog.ApplyImportAsync(set, Admin, default);

        Assert.True(applied.Succeeded);
        var newSite = Assert.Single(_catalog.GetSites(), s => s.Name == "Kho Hải Phòng");
        var devices = _catalog.GetDevices().Where(d => !d.Deleted).ToDictionary(d => d.Settings.Host);
        Assert.Equal(existingSite.Id, devices["10.60.0.1"].Settings.SiteId);
        Assert.Equal(newSite.Id, devices["10.60.0.2"].Settings.SiteId);
        Assert.Equal(newSite.Id, devices["10.60.0.3"].Settings.SiteId);
        Assert.Null(Device(existingDevice.Id).Settings.SiteId);    // ô Site trống ⇒ bỏ site
    }

    [Fact]
    public async Task Import_with_an_error_row_creates_no_site()
    {
        var sitesBefore = _catalog.GetSites().Count;
        var set = new DeviceImportSet([Row(2, "10.61.0.1", "Kho lỗi"), Row(3, "không-phải-ip", "Kho lỗi 2")], []);

        var applied = await _catalog.ApplyImportAsync(set, Admin, default);

        Assert.False(applied.Succeeded);
        Assert.Equal(sitesBefore, _catalog.GetSites().Count);
        Assert.DoesNotContain(_catalog.GetDevices(), d => d.Settings.Host == "10.61.0.1");
    }

    [Fact]
    public async Task Import_without_site_column_keeps_the_site_of_existing_devices()
    {
        var device = _catalog.GetDevices().First(d => !d.Deleted && d.Settings.SiteId is not null);
        var row = Row(2, device.Settings.Host, null) with { Port = device.Settings.Port, UnitId = device.Settings.UnitId, Note = "mới" };

        var applied = await _catalog.ApplyImportAsync(new DeviceImportSet([row], []), Admin, default);

        Assert.True(applied.Succeeded);
        Assert.Equal(device.Settings.SiteId, Device(device.Id).Settings.SiteId);
    }

    [Fact]
    public void Old_workbook_location_column_is_read_as_site_and_area_column_is_ignored()
    {
        UiText.SetCulture(UiText.Vietnamese);
        var stream = new MemoryStream();
        using (var workbook = new XLWorkbook())
        {
            var sheet = workbook.Worksheets.Add(UiText.GetFor("Xlsx_SheetDevices", UiText.Vietnamese));
            sheet.Cell(1, 1).Value = "IP";
            sheet.Cell(1, 2).Value = "Địa điểm";
            sheet.Cell(1, 3).Value = "Khu vực";
            sheet.Cell(2, 1).Value = "10.0.0.1";
            sheet.Cell(2, 2).Value = "Kho Hà Nội";
            sheet.Cell(2, 3).Value = "Kho chính";
            workbook.SaveAs(stream);
        }

        stream.Position = 0;
        var result = DeviceWorkbook.Read(stream);

        Assert.True(result.Succeeded);
        Assert.Equal("Kho Hà Nội", Assert.Single(result.Set.Devices).SiteName);
    }

    [Fact]
    public void Site_picker_keeps_a_removed_site_instead_of_silently_clearing_it()
    {
        Sta.Run(() =>
        {
            UiText.SetCulture(UiText.Vietnamese);
            using var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            var site = new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1);
            var removed = Guid.NewGuid();

            SitePicker.Fill(combo, [site], null);
            Assert.Null(SitePicker.Selected(combo));
            Assert.Equal(UiText.Get("Site_None"), combo.Text);

            SitePicker.Fill(combo, [site], site.Id);
            Assert.Equal(site.Id, SitePicker.Selected(combo));

            SitePicker.Fill(combo, [site], removed);
            Assert.Equal(removed, SitePicker.Selected(combo));
            Assert.Equal(UiText.Get("Site_Missing"), combo.Text);
        });
    }

    [Fact]
    public void Manager_blocks_deleting_a_site_that_still_has_devices()
    {
        Sta.Run(() =>
        {
            UiText.SetCulture(UiText.Vietnamese);
            var site = _catalog.GetSites().First(s => _catalog.GetDevices().Any(d => d.Settings.SiteId == s.Id));
            using var dialog = NewManager();

            var deleted = dialog.DeleteAsync(site).GetAwaiter().GetResult();

            Assert.False(deleted);
            Assert.Contains(UiText.Get("DevIssue_SiteNotEmpty"), dialog.ProblemText, StringComparison.Ordinal);
            Assert.Contains(_catalog.GetSites(), s => s.Id == site.Id);
        });
    }

    [Fact]
    public void Manager_adds_a_site_and_lists_it()
    {
        Sta.Run(() =>
        {
            using var dialog = NewManager();
            var before = dialog.SiteCount;

            Assert.True(dialog.CreateAsync("Kho Cần Thơ", string.Empty).GetAwaiter().GetResult());
            Assert.False(dialog.CreateAsync("KHO CẦN THƠ", string.Empty).GetAwaiter().GetResult());

            Assert.Equal(before + 1, dialog.SiteCount);
            Assert.Contains(UiText.Get("DevIssue_SiteNameDuplicate"), dialog.ProblemText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Import_preview_lists_every_row_when_the_file_has_no_errors()
    {
        // Lỗi có từ trước GD-02f: tệp không có dòng lỗi ⇒ lưới xem trước trống (chỉ dựng khi ô "Chỉ hiện dòng lỗi" đổi trạng thái)
        Sta.Run(() =>
        {
            var valid = _catalog.PreviewImport(new DeviceImportSet([Row(2, "10.80.0.1", null), Row(3, "10.80.0.2", null)], []));
            var withError = _catalog.PreviewImport(new DeviceImportSet([Row(2, "10.80.0.1", null), Row(3, "không-phải-ip", null)], []));

            using var validDialog = new ImportPreviewDialog("a.xlsx", valid, () => null, new RecordingErrorReporter());
            using var errorDialog = new ImportPreviewDialog("b.xlsx", withError, () => null, new RecordingErrorReporter());

            Assert.True(valid.CanApply);
            Assert.Equal(2, validDialog.GridRowCount);
            Assert.Equal(1, errorDialog.GridRowCount);   // có lỗi ⇒ mặc định chỉ hiện dòng lỗi (như trước)
        });
    }

    [Fact]
    public void Site_manager_shows_the_number_of_cameras()
    {
        Sta.Run(() =>
        {
            var site = _catalog.GetSites()[0];
            _cameraCounts[site.Id] = 4;
            using var dialog = NewManager();
            var grid = Assert.Single(dialog.Controls.Cast<Control>().SelectMany(c => c.Controls.Cast<Control>()).OfType<DataGridView>());

            Assert.Equal("4", grid.Rows[0].Cells["cameras"].Value);
            Assert.Equal("0", grid.Rows[1].Cells["cameras"].Value);
        });
    }

    private SiteManagerDialog NewManager() => new(
        _catalog.GetSites,
        () => _catalog.GetDevices().Where(d => d.Settings.SiteId is not null).GroupBy(d => d.Settings.SiteId!.Value).ToDictionary(g => g.Key, g => g.Count()),
        () => _cameraCounts,
        (name, description) => _catalog.CreateSiteAsync(name, description, Admin, default),
        (site, name, description) => _catalog.UpdateSiteAsync(site.Id, site.Revision, name, description, Admin, default),
        site => _catalog.DeleteSiteAsync(site.Id, Admin, default),
        new RecordingErrorReporter());

    private DeviceRecord Device(Guid id) => _catalog.GetDevices().Single(d => d.Id == id);

    private static DeviceDraft Draft(string host, Guid? siteId) =>
        new("Thiết bị " + host, "ADAM-6060", host, 502, 1, siteId, true, 500, string.Empty);

    private static DeviceImportRow Row(int row, string host, string? siteName) =>
        new(row, "Thiết bị " + host, "ADAM-6060", host, null, null, siteName, null, null, null, []);
}
