using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// Luật của danh mục MẪU — chỉ để giao diện hiện đúng các tình huống (kế hoạch mục 11: không phải đặc tả lõi).
/// Riêng "áp dụng nguyên khối" là tiêu chí nghiệm thu GD-02.
/// </summary>
public sealed class DemoDeviceCatalogTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin");
    private readonly DemoDeviceCatalog _catalog = new(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 20, simulate: false);

    public void Dispose() => _catalog.Dispose();

    [Fact]
    public async Task New_device_has_no_channels()
    {
        // GD-02c (chủ dự án chốt): kênh không tự sinh theo hồ sơ — người dùng thêm ở tab Kênh
        var result = await Save(Draft("NEW-01", "10.9.9.9"));

        Assert.True(result.Succeeded);
        Assert.DoesNotContain(_catalog.GetChannels(), c => c.DeviceId == result.Ids[0]);
        Assert.Equal(DeviceConnectionState.Unknown, Device(result.Ids[0]).State);
    }

    [Fact]
    public async Task Same_address_is_rejected_but_other_unit_and_same_name_are_allowed()
    {
        // GD-02e: không còn mã — thiết bị nhận diện bằng IP + cổng + unit; tên trùng vẫn cho
        var existing = Active()[0].Settings;

        var sameAddress = await Save(Draft("NEW-02", existing.Host) with { Port = existing.Port, UnitId = existing.UnitId });
        var otherUnit = await Save(Draft("NEW-03", existing.Host) with { Port = existing.Port, UnitId = existing.UnitId + 1 });
        var sameName = await Save(Draft("NEW-04", "10.9.9.9") with { Name = existing.Name });

        Assert.Contains(sameAddress.Problems, p => p.Problem.Issue == DeviceIssue.AddressDuplicate);
        Assert.True(otherUnit.Succeeded);
        Assert.True(sameName.Succeeded);
    }

    [Theory]
    [InlineData("", "10.0.0.1", 502, 500, DeviceIssue.NameRequired)]
    [InlineData("X", "10.0.0", 502, 500, DeviceIssue.HostInvalid)]
    [InlineData("X", "10.0.0.1", 0, 500, DeviceIssue.PortInvalid)]
    [InlineData("X", "10.0.0.1", 502, 50, DeviceIssue.PollIntervalInvalid)]
    public async Task Invalid_fields_are_rejected(string name, string host, int port, int poll, DeviceIssue expected)
    {
        var result = await Save(Draft("X", host) with { Name = name, Port = port, PollIntervalMs = poll });

        Assert.Contains(result.Problems, p => p.Problem.Issue == expected);
    }

    [Fact]
    public async Task Saving_an_outdated_revision_is_rejected()
    {
        var device = Active()[0];
        Assert.True((await _catalog.SaveAsync(device.Id, device.Revision, device.Settings with { Name = "A" }, Admin, default)).Succeeded);

        var stale = await _catalog.SaveAsync(device.Id, device.Revision, device.Settings with { Name = "B" }, Admin, default);

        Assert.Contains(stale.Problems, p => p.Problem.Issue == DeviceIssue.ModifiedElsewhere);
        Assert.Equal("A", Device(device.Id).Settings.Name);
    }

    [Fact]
    public async Task Bulk_create_is_all_or_nothing()
    {
        var before = _catalog.GetDevices().Count;
        var version = _catalog.ConfigurationVersion;

        var result = await _catalog.CreateManyAsync(
            [Draft("B-1", "10.8.0.1"), Draft("B-2", "10.8.0.2"), Draft("B-3", "10.8.0.1"), Draft("B-4", "bad")], Admin, default);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Problems, p => p.Position == 2 && p.Problem.Issue == DeviceIssue.AddressDuplicate);
        Assert.Contains(result.Problems, p => p.Position == 3 && p.Problem.Issue == DeviceIssue.HostInvalid);
        Assert.Equal(before, _catalog.GetDevices().Count);
        Assert.Equal(version, _catalog.ConfigurationVersion);
    }

    [Fact]
    public async Task Delete_hides_device_and_restore_brings_it_back()
    {
        var device = Active()[0];

        Assert.True((await _catalog.DeleteAsync([device.Id], Admin, default)).Succeeded);
        Assert.True(Device(device.Id).Deleted);
        Assert.Equal(DeviceConnectionState.Disabled, Device(device.Id).State);

        Assert.True((await _catalog.RestoreAsync([device.Id], Admin, default)).Succeeded);
        Assert.False(Device(device.Id).Deleted);
    }

    [Fact]
    public async Task Restore_is_refused_when_address_is_now_used_by_another_device()
    {
        var deleted = _catalog.GetDevices().Single(d => d.Deleted);
        Assert.True((await Save(Draft("TAKE-1", deleted.Settings.Host))).Succeeded);

        var result = await _catalog.RestoreAsync([deleted.Id], Admin, default);

        Assert.Contains(result.Problems, p => p.Problem.Issue == DeviceIssue.AddressDuplicate);
        Assert.True(Device(deleted.Id).Deleted);
    }

    [Fact]
    public void Delete_impact_counts_devices_and_leaves_map_items_unknown_without_a_map_catalog()
    {
        // GD-02g: kênh không còn vùng ⇒ hộp xoá không còn dòng "kênh gắn vùng"; chưa có luật (GD-04) ⇒ 0; không nối danh mục bản đồ ⇒ chưa rõ, không phải 0 (MAP-06)
        var device = Active().First(d => d.Settings.SiteId is not null);

        var impact = _catalog.PreviewDelete([device.Id]);

        Assert.Equal(new DeleteImpact(1, 0, null), impact);
    }

    [Fact]
    public async Task Import_preview_classifies_rows_by_address_and_apply_saves_everything()
    {
        var existing = Active()[0].Settings;
        var second = Active()[1].Settings;
        var set = new DeviceImportSet(
            [
                Row(2, existing.Host) with { Port = existing.Port, UnitId = existing.UnitId, Name = existing.Name },   // không đổi
                Row(3, second.Host) with { Note = "đổi ghi chú" },   // không ghi cổng / unit, một thiết bị có IP này ⇒ khớp
                Row(4, "10.7.0.1") with { Name = "Mới", ProfileId = "adam-6060" },   // địa chỉ chưa có ⇒ thêm
            ],
            [new ChannelImportRow(5, "10.7.0.1", null, null, ChannelKind.DigitalInput, 1, "Cửa A", ContactType.NormallyClosed, [])]);

        var preview = _catalog.PreviewImport(set);

        Assert.Equal([ImportAction.Unchanged, ImportAction.Update, ImportAction.Create, ImportAction.Create], preview.Rows.Select(r => r.Action));
        Assert.Equal([DeviceField.Note], preview.Rows[1].ChangedFields);
        Assert.Equal(DeviceAddress.Of(existing).ToString(), preview.Rows[0].Key);
        Assert.True(preview.CanApply);

        Assert.True((await _catalog.ApplyImportAsync(set, Admin, default)).Succeeded);
        var created = _catalog.GetDevices().Single(d => d.Settings.Host == "10.7.0.1");
        Assert.Equal(("ADAM-6060", 502, 1), (created.Settings.ProfileId, created.Settings.Port, created.Settings.UnitId));
        var channel = _catalog.GetChannels().Single(c => c.DeviceId == created.Id && c.Kind == ChannelKind.DigitalInput && c.Index == 1);
        Assert.Equal(("Cửa A", ContactType.NormallyClosed), (channel.Name, channel.Contact));
        Assert.Equal("đổi ghi chú", Active()[1].Settings.Note);
    }

    [Fact]
    public async Task Import_without_port_matches_the_only_device_on_that_ip_even_on_a_non_default_port()
    {
        // Tránh tạo thiết bị thứ hai cùng IP chỉ vì tệp không có cột Cổng (thiết bị đang dùng cổng 503)
        var saved = await Save(Draft("P503", "10.4.0.1") with { Port = 503 });
        Assert.True(saved.Succeeded);
        var set = new DeviceImportSet(
            [
                Row(2, "10.4.0.1") with { Note = "khớp cổng 503" },
                Row(3, "10.4.0.1") with { Port = 502, Name = "Cổng 502", ProfileId = "ADAM-6060" },   // ghi rõ cổng khác ⇒ thiết bị khác
            ],
            [new ChannelImportRow(4, "10.4.0.1", 503, null, ChannelKind.DigitalInput, 0, "Cửa", null, [])]);

        var preview = _catalog.PreviewImport(set);

        Assert.Equal([ImportAction.Update, ImportAction.Create, ImportAction.Create], preview.Rows.Select(r => r.Action));
        Assert.True((await _catalog.ApplyImportAsync(set, Admin, default)).Succeeded);
        Assert.Equal("khớp cổng 503", Device(saved.Ids[0]).Settings.Note);
        Assert.Contains(_catalog.GetChannels(), c => c.DeviceId == saved.Ids[0] && c.Kind == ChannelKind.DigitalInput && c.Index == 0);
        Assert.Single(_catalog.GetDevices(), d => !d.Deleted && d.Settings.Host == "10.4.0.1" && d.Settings.Port == 502);
    }

    [Fact]
    public async Task One_bad_row_blocks_the_whole_import()
    {
        var before = _catalog.GetDevices();
        var version = _catalog.ConfigurationVersion;
        var set = new DeviceImportSet(
            [
                Row(2, "10.6.0.1") with { Name = "A", ProfileId = "ADAM-6060" },
                Row(3, Active()[0].Settings.Host) with { Note = "đổi" },
                Row(4, "10.6.0.300") with { Name = "B", ProfileId = "ADAM-6060" },
            ],
            []);

        var preview = _catalog.PreviewImport(set);
        var result = await _catalog.ApplyImportAsync(set, Admin, default);

        Assert.False(preview.CanApply);
        Assert.Equal(ImportAction.Error, preview.Rows[2].Action);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Problems, p => p.Position == 4 && p.Problem.Issue == DeviceIssue.HostInvalid);
        Assert.Equal(version, _catalog.ConfigurationVersion);
        Assert.Equal(before, _catalog.GetDevices());
    }

    [Fact]
    public void Import_detects_duplicate_addresses_missing_ip_unknown_model_and_bad_channels()
    {
        var deletedHost = _catalog.GetDevices().Single(d => d.Deleted).Settings.Host;
        var host = Active()[1].Settings.Host;
        var set = new DeviceImportSet(
            [
                Row(2, "10.5.0.1") with { Name = "A", ProfileId = "ADAM-6060" },
                Row(3, "10.5.0.1") with { Name = "B", ProfileId = "ADAM-6060" },
                Row(4, string.Empty) with { Name = "C" },
                Row(5, "10.5.0.3") with { Name = "E" },
                Row(6, deletedHost) with { Name = "D", ProfileId = "ADAM-6060" },   // địa chỉ của thiết bị đã xoá ⇒ thiết bị mới
            ],
            [
                new ChannelImportRow(7, "10.99.0.1", null, null, ChannelKind.DigitalInput, 1, "x", null, []),
                new ChannelImportRow(8, host, null, null, ChannelKind.DigitalOutput, 7, "x", null, []),
                new ChannelImportRow(9, host, null, null, ChannelKind.DigitalInput, 2, "y", null, []),
                new ChannelImportRow(10, host, null, null, ChannelKind.DigitalInput, 2, "z", null, []),
            ]);

        var rows = _catalog.PreviewImport(set).Rows;
        var issues = rows.Select(r => r.Problems.Select(p => p.Issue).ToList()).ToList();

        Assert.Contains(DeviceIssue.DuplicateInFile, issues[0]);
        Assert.Contains(DeviceIssue.DuplicateInFile, issues[1]);
        Assert.Contains(DeviceIssue.HostInvalid, issues[2]);
        Assert.Contains(DeviceIssue.ProfileUnknown, issues[3]);
        Assert.Equal(ImportAction.Create, rows[4].Action);
        Assert.Contains(DeviceIssue.ChannelDeviceUnknown, issues[5]);
        Assert.Contains(DeviceIssue.ChannelInvalid, issues[6]);
        Assert.Contains(DeviceIssue.DuplicateInFile, issues[7]);
        Assert.Contains(DeviceIssue.DuplicateInFile, issues[8]);
    }

    [Fact]
    public async Task Write_without_actor_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _catalog.SaveAsync(null, 0, Draft("Z", "10.1.1.1"), null!, default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => _catalog.DeleteAsync([Active()[0].Id], null!, default));
    }

    [Fact]
    public void Simulation_keeps_summary_consistent_and_unknown_is_not_disconnected()
    {
        for (var i = 0; i < 200; i++)
        {
            _catalog.SimulateTick();
            var summary = _catalog.GetSummary();
            var active = Active();
            Assert.Equal(active.Count, summary.Total);
            Assert.Equal(active.Count(d => d.State == DeviceConnectionState.Disconnected), summary.Disconnected);
            Assert.All(_catalog.GetChannels().Where(c => Device(c.DeviceId).State == DeviceConnectionState.Disconnected), c => Assert.Null(c.Value));
        }
    }

    private List<DeviceRecord> Active() => _catalog.GetDevices().Where(d => !d.Deleted).ToList();

    private DeviceRecord Device(Guid id) => _catalog.GetDevices().Single(d => d.Id == id);

    private Task<DeviceWriteResult> Save(DeviceDraft draft) => _catalog.SaveAsync(null, 0, draft, Admin, default);

    private static DeviceDraft Draft(string label, string host) =>
        new("Thiết bị " + label, "ADAM-6060", host, 502, 1, null, true, 500, string.Empty);

    /// <summary>Dòng nhập chỉ có IP (cột khác không có trong tệp ⇒ null).</summary>
    private static DeviceImportRow Row(int row, string host) =>
        new(row, null, null, host, null, null, null, null, null, null, []);
}
