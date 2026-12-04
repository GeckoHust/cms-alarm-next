using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Devices;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GD-05g: đổi tên / mô tả site Local; site thường không được trùng tên Local và không được tên "Local". Danh mục mẫu trong bộ nhớ, không CSDL.
/// </summary>
public sealed class LocalSiteTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin");
    private readonly DemoAuditFeed _audit = new(TimeProvider.System);
    private readonly DemoDeviceCatalog _catalog;

    public LocalSiteTests() => _catalog = new DemoDeviceCatalog(TimeProvider.System, _audit, deviceCount: 20, simulate: false);

    public void Dispose()
    {
        _catalog.Dispose();
        // Hộp thoại đọc tên Local ghi nhớ trong SitePicker: trả về mặc định cho test khác
        SitePicker.Remember(DeviceSite.DefaultLocal);
    }

    [Fact]
    public async Task Local_can_be_renamed_with_revision_and_audit()
    {
        Assert.Equal(DeviceSite.DefaultLocal, _catalog.LocalSite);
        Assert.True(_catalog.LocalSite.IsLocal);
        var version = _catalog.ConfigurationVersion;

        var renamed = await _catalog.UpdateLocalSiteAsync(0, "  Trụ sở  ", "Tầng 3", Admin, default);

        Assert.True(renamed.Succeeded);
        Assert.Equal(new DeviceSite(Guid.Empty, "Trụ sở", "Tầng 3", 1), _catalog.LocalSite);
        Assert.True(_catalog.ConfigurationVersion > version);
        Assert.Contains(_audit.GetSince(0), e => e.Action == "Sửa site Local" && e.Detail == "Local → Trụ sở");

        // Bản cũ (revision 0) ⇒ nơi khác đã sửa, không ghi đè
        var stale = await _catalog.UpdateLocalSiteAsync(0, "Khác", string.Empty, Admin, default);
        Assert.Equal(DeviceIssue.ModifiedElsewhere, Assert.Single(stale.Problems).Problem.Issue);
        Assert.Equal("Trụ sở", _catalog.LocalSite.Name);

        // Local được mang lại tên "Local"
        Assert.True((await _catalog.UpdateLocalSiteAsync(1, "local", string.Empty, Admin, default)).Succeeded);
        Assert.Equal("local", _catalog.LocalSite.Name);
    }

    [Fact]
    public async Task Local_name_follows_the_site_rules()
    {
        var site = _catalog.GetSites()[0];

        Assert.Equal(DeviceIssue.SiteNameRequired, Problem(await _catalog.UpdateLocalSiteAsync(0, "  ", string.Empty, Admin, default)));
        Assert.Equal(DeviceIssue.SiteTextTooLong, Problem(await _catalog.UpdateLocalSiteAsync(0, new string('a', DeviceSite.MaxNameLength + 1), string.Empty, Admin, default)));
        Assert.Equal(DeviceIssue.SiteNameDuplicate, Problem(await _catalog.UpdateLocalSiteAsync(0, site.Name.ToUpperInvariant(), string.Empty, Admin, default)));
        Assert.Equal(DeviceSite.DefaultLocal, _catalog.LocalSite);
    }

    [Theory]
    [InlineData("Local")]
    [InlineData(" LOCAL ")]
    public async Task Other_sites_cannot_take_the_reserved_name(string name)
    {
        var site = _catalog.GetSites()[0];

        Assert.Equal(DeviceIssue.SiteNameReserved, Problem(await _catalog.CreateSiteAsync(name, string.Empty, Admin, default)));
        Assert.Equal(DeviceIssue.SiteNameReserved, Problem(await _catalog.UpdateSiteAsync(site.Id, site.Revision, name, string.Empty, Admin, default)));
        Assert.DoesNotContain(_catalog.GetSites(), s => DeviceSite.SameName(s.Name, "Local"));
        Assert.Contains("Local", DeviceFormat.Problem(new DeviceProblem(DeviceIssue.SiteNameReserved)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Other_sites_cannot_take_the_current_local_name()
    {
        Assert.True((await _catalog.UpdateLocalSiteAsync(0, "Trụ sở", string.Empty, Admin, default)).Succeeded);
        var site = _catalog.GetSites()[0];

        Assert.Equal(DeviceIssue.SiteNameDuplicate, Problem(await _catalog.CreateSiteAsync("trụ sở", string.Empty, Admin, default)));
        Assert.Equal(DeviceIssue.SiteNameDuplicate, Problem(await _catalog.UpdateSiteAsync(site.Id, site.Revision, "TRỤ SỞ", string.Empty, Admin, default)));
        // Tên cũ "Local" vẫn dành riêng sau khi đổi tên Local
        Assert.Equal(DeviceIssue.SiteNameReserved, Problem(await _catalog.CreateSiteAsync("Local", string.Empty, Admin, default)));
    }

    [Fact]
    public async Task Import_maps_local_names_to_the_local_site_and_creates_no_site()
    {
        Assert.True((await _catalog.UpdateLocalSiteAsync(0, "Trụ sở", string.Empty, Admin, default)).Succeeded);
        var sitesBefore = _catalog.GetSites().Count;
        var set = new DeviceImportSet([Row(2, "10.70.0.1", "trụ sở"), Row(3, "10.70.0.2", "Local"), Row(4, "10.70.0.3", "Kho mới")], []);

        var preview = _catalog.PreviewImport(set);
        Assert.Equal(["Kho mới"], preview.SitesToCreate);
        Assert.True((await _catalog.ApplyImportAsync(set, Admin, default)).Succeeded);

        var devices = _catalog.GetDevices().Where(d => !d.Deleted).ToDictionary(d => d.Settings.Host);
        Assert.Null(devices["10.70.0.1"].Settings.SiteId);
        Assert.Null(devices["10.70.0.2"].Settings.SiteId);
        Assert.NotNull(devices["10.70.0.3"].Settings.SiteId);
        Assert.Equal(sitesBefore + 1, _catalog.GetSites().Count);
    }

    [Fact]
    public void Excel_local_name_check_accepts_the_current_name_and_the_reserved_word()
    {
        Assert.True(SitePicker.IsLocalName("Trụ sở ★", "trụ sở"));
        Assert.True(SitePicker.IsLocalName("local", "Trụ sở"));
        Assert.False(SitePicker.IsLocalName("Kho A", "Trụ sở"));
        Assert.False(SitePicker.IsLocalName(null, "Trụ sở"));
    }

    [Fact]
    public void Site_manager_lists_local_first_allows_edit_but_not_delete() => Sta.Run(() =>
    {
        UiText.SetCulture(UiText.Vietnamese);
        using var dialog = new SiteManagerDialog(
            () => [_catalog.LocalSite, .. _catalog.GetSites()],
            () => _catalog.GetDevices().GroupBy(d => d.Settings.SiteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Count()),
            () => new Dictionary<Guid, int>(),
            (name, description) => _catalog.CreateSiteAsync(name, description, Admin, default),
            (site, name, description) => site.IsLocal
                ? _catalog.UpdateLocalSiteAsync(site.Revision, name, description, Admin, default)
                : _catalog.UpdateSiteAsync(site.Id, site.Revision, name, description, Admin, default),
            site => _catalog.DeleteSiteAsync(site.Id, Admin, default),
            new RecordingErrorReporter());

        // Hiện ngoài màn hình: lưới cần handle thì mới chọn được dòng
        dialog.StartPosition = FormStartPosition.Manual;
        dialog.Location = new Point(-20000, -20000);
        dialog.ShowInTaskbar = false;
        dialog.Show();
        Assert.Equal(_catalog.GetSites().Count + 1, dialog.SiteCount);
        dialog.Select(Guid.Empty);
        Assert.False(dialog.CanDelete);
        dialog.Select(_catalog.GetSites()[0].Id);
        Assert.True(dialog.CanDelete);

        var updated = dialog.UpdateAsync(_catalog.LocalSite, "Trụ sở", "Máy chủ chính").GetAwaiter().GetResult();
        Assert.True(updated, dialog.ProblemText);
        Assert.Equal(("Trụ sở", "Máy chủ chính"), (_catalog.LocalSite.Name, _catalog.LocalSite.Description));
        Assert.Equal("Trụ sở ★", SitePicker.LocalTextOf(_catalog));
        dialog.Close();
    });

    [Fact]
    public void Stored_local_value_round_trips_and_bad_values_fall_back_to_default()
    {
        var local = new DeviceSite(Guid.Empty, "Trụ sở", "Tầng 3", 4);

        Assert.Equal(local, EfDeviceStore.ParseLocal(EfDeviceStore.LocalValue(local)));
        Assert.Null(EfDeviceStore.ParseLocal(null));
        Assert.Null(EfDeviceStore.ParseLocal("không phải json"));
        Assert.Null(EfDeviceStore.ParseLocal("{\"Name\":\"\",\"Description\":\"\",\"Revision\":1}"));
    }

    [Fact]
    public void Local_change_is_part_of_the_change_set()
    {
        var before = DeviceCatalogState.Empty;
        var after = before with { Local = new DeviceSite(Guid.Empty, "Trụ sở", string.Empty, 1) };

        var changes = DeviceChangeSet.Diff(before, after);

        Assert.False(changes.IsEmpty);
        Assert.Equal((DeviceSite.DefaultLocal, after.LocalSite), changes.LocalChanged);
        Assert.True(DeviceChangeSet.Diff(after, after).IsEmpty);
    }

    private static DeviceIssue Problem(DeviceWriteResult result) => Assert.Single(result.Problems).Problem.Issue;

    private static DeviceImportRow Row(int row, string host, string? siteName) =>
        new(row, "Thiết bị " + host, "ADAM-6060", host, null, null, siteName, null, null, null, []);
}
