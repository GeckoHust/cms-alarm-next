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
    public async Task New_device_gets_channels_from_profile()
    {
        var result = await Save(Draft("NEW-01", "10.9.9.9"));

        Assert.True(result.Succeeded);
        var channels = _catalog.GetChannels().Where(c => c.DeviceId == result.Ids[0]).ToList();
        Assert.Equal(6, channels.Count(c => c.Kind == ChannelKind.DigitalInput));
        Assert.Equal(6, channels.Count(c => c.Kind == ChannelKind.DigitalOutput));
        Assert.Equal(DeviceConnectionState.Unknown, Device(result.Ids[0]).State);
    }

    [Fact]
    public async Task Duplicate_code_ignoring_case_and_same_address_are_rejected()
    {
        var existing = Active()[0].Settings;

        var sameCode = await Save(Draft(existing.Code.ToLowerInvariant(), "10.9.9.9"));
        var sameAddress = await Save(Draft("NEW-02", existing.Host) with { Port = existing.Port, UnitId = existing.UnitId });
        var otherUnit = await Save(Draft("NEW-03", existing.Host) with { Port = existing.Port, UnitId = existing.UnitId + 1 });

        Assert.Contains(sameCode.Problems, p => p.Problem.Issue == DeviceIssue.CodeDuplicate);
        Assert.Contains(sameAddress.Problems, p => p.Problem.Issue == DeviceIssue.AddressDuplicate);
        Assert.True(otherUnit.Succeeded);
    }

    [Fact]
    public async Task Code_of_deleted_device_stays_reserved()
    {
        var deleted = _catalog.GetDevices().Single(d => d.Deleted);

        var result = await Save(Draft(deleted.Settings.Code, "10.9.9.9"));

        Assert.Contains(result.Problems, p => p.Problem.Issue == DeviceIssue.CodeOfDeletedDevice);
    }

    [Theory]
    [InlineData("", "10.0.0.1", 502, 500, DeviceIssue.CodeRequired)]
    [InlineData("X", "10.0.0", 502, 500, DeviceIssue.HostInvalid)]
    [InlineData("X", "10.0.0.1", 0, 500, DeviceIssue.PortInvalid)]
    [InlineData("X", "10.0.0.1", 502, 50, DeviceIssue.PollIntervalInvalid)]
    public async Task Invalid_fields_are_rejected(string code, string host, int port, int poll, DeviceIssue expected)
    {
        var result = await Save(Draft(code, host) with { Port = port, PollIntervalMs = poll });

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
            [Draft("B-1", "10.8.0.1"), Draft("B-2", "10.8.0.2"), Draft("b-1", "10.8.0.3"), Draft("B-4", "bad")], Admin, default);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Problems, p => p.Position == 2 && p.Problem.Issue == DeviceIssue.CodeDuplicate);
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
    public void Delete_impact_counts_zoned_channels()
    {
        var device = Active()[0];

        var impact = _catalog.PreviewDelete([device.Id]);

        Assert.Equal(1, impact.Devices);
        Assert.Equal(4, impact.ChannelsWithZone);   // dữ liệu mẫu: DI1–DI4 gắn vùng
    }

    [Fact]
    public async Task Import_preview_classifies_rows_and_apply_saves_everything()
    {
        var existing = Active()[0].Settings;
        var set = new DeviceImportSet(
            [
                Row(2, existing.Code) with { Name = existing.Name },                       // không đổi
                Row(3, Active()[1].Settings.Code.ToLowerInvariant()) with { Note = "đổi ghi chú" },   // khớp mã không phân biệt hoa / thường
                Row(4, "IMP-1") with { Name = "Mới", ProfileId = "adam-6060", Host = "10.7.0.1" },
            ],
            [new ChannelImportRow(5, "IMP-1", ChannelKind.DigitalInput, 1, "Cửa A", ContactType.NormallyClosed, "Vùng A", [])]);

        var preview = _catalog.PreviewImport(set);

        Assert.Equal([ImportAction.Unchanged, ImportAction.Update, ImportAction.Create, ImportAction.Create], preview.Rows.Select(r => r.Action));
        Assert.Equal([DeviceField.Note], preview.Rows[1].ChangedFields);
        Assert.True(preview.CanApply);

        Assert.True((await _catalog.ApplyImportAsync(set, Admin, default)).Succeeded);
        var created = _catalog.GetDevices().Single(d => d.Settings.Code == "IMP-1");
        Assert.Equal("ADAM-6060", created.Settings.ProfileId);
        Assert.Equal(502, created.Settings.Port);
        var channel = _catalog.GetChannels().Single(c => c.DeviceId == created.Id && c.Kind == ChannelKind.DigitalInput && c.Index == 1);
        Assert.Equal(("Cửa A", ContactType.NormallyClosed, "Vùng A"), (channel.Name, channel.Contact, channel.Zone));
        Assert.Equal("đổi ghi chú", Active()[1].Settings.Note);
    }

    [Fact]
    public async Task One_bad_row_blocks_the_whole_import()
    {
        var before = _catalog.GetDevices();
        var version = _catalog.ConfigurationVersion;
        var set = new DeviceImportSet(
            [
                Row(2, "OK-1") with { Name = "A", ProfileId = "ADAM-6060", Host = "10.6.0.1" },
                Row(3, Active()[0].Settings.Code) with { Note = "đổi" },
                Row(4, "BAD-1") with { Name = "B", ProfileId = "ADAM-6060", Host = "10.6.0.300" },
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
    public void Import_detects_duplicates_in_file_deleted_codes_and_address_clashes()
    {
        var deleted = _catalog.GetDevices().Single(d => d.Deleted).Settings.Code;
        var takenHost = Active()[0].Settings.Host;
        var set = new DeviceImportSet(
            [
                Row(2, "DUP") with { Name = "A", ProfileId = "ADAM-6060", Host = "10.5.0.1" },
                Row(3, "dup") with { Name = "B", ProfileId = "ADAM-6060", Host = "10.5.0.2" },
                Row(4, deleted) with { Name = "C" },
                Row(5, "CLASH") with { Name = "D", ProfileId = "ADAM-6060", Host = takenHost },
                Row(6, "NOPROFILE") with { Name = "E", Host = "10.5.0.3" },
            ],
            [
                new ChannelImportRow(7, "UNKNOWN", ChannelKind.DigitalInput, 1, "x", null, null, []),
                new ChannelImportRow(8, Active()[1].Settings.Code, ChannelKind.DigitalOutput, 7, "x", null, null, []),
            ]);

        var issues = _catalog.PreviewImport(set).Rows.Select(r => r.Problems.Select(p => p.Issue).ToList()).ToList();

        Assert.Contains(DeviceIssue.DuplicateInFile, issues[0]);
        Assert.Contains(DeviceIssue.DuplicateInFile, issues[1]);
        Assert.Contains(DeviceIssue.CodeOfDeletedDevice, issues[2]);
        Assert.Contains(DeviceIssue.AddressDuplicate, issues[3]);
        Assert.Contains(DeviceIssue.ProfileUnknown, issues[4]);
        Assert.Contains(DeviceIssue.ChannelDeviceUnknown, issues[5]);
        Assert.Contains(DeviceIssue.ChannelInvalid, issues[6]);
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

    private static DeviceDraft Draft(string code, string host) =>
        new(code, "Thiết bị " + code, "ADAM-6060", host, 502, 1, "Kho Hà Nội", "Kho chính", true, 500, string.Empty);

    private static DeviceImportRow Row(int row, string code) =>
        new(row, code, null, null, null, null, null, null, null, null, null, null, []);
}
