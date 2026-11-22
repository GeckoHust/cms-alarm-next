using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// GD-02c — tab Kênh: thêm / sửa / xoá kênh, lọc theo thiết bị, số kênh đếm từ 0 (phiếu <c>docs/tasks/GD-02c-kenh-them-xoa-loc-thiet-bi.md</c>).
/// Luật thêm / xoá là của danh mục MẪU — riêng dải số theo hồ sơ (ADAM-6060: 0–5) và "nguyên khối" là tiêu chí chủ dự án chốt.
/// </summary>
public sealed class ChannelManagementTests : IDisposable
{
    private static readonly AdminUser Admin = new("admin", "admin");
    private readonly DemoDeviceCatalog _catalog = new(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 20, simulate: false);

    public void Dispose() => _catalog.Dispose();

    // ───────────── Thêm kênh

    [Fact]
    public async Task Channels_0_to_5_are_accepted_and_6_is_out_of_range_for_ADAM_6060()
    {
        var device = await NewDevice("CH-1", "10.50.0.1");

        var ok = await _catalog.AddChannelsAsync([.. Enumerable.Range(0, 6).Select(n => Channel(device, ChannelKind.DigitalInput, n))], Admin, default);
        var bad = await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalOutput, 6)], Admin, default);

        Assert.True(ok.Succeeded);
        Assert.Equal([0, 1, 2, 3, 4, 5], ChannelsOf(device).Select(c => c.Index));
        Assert.Equal("DI0", ChannelsOf(device)[0].Name);   // tên trống ⇒ tên mặc định theo số kênh
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Problems, p => p.Problem.Issue == DeviceIssue.ChannelInvalid && p.Problem.Field == DeviceField.ChannelIndex);
        Assert.False((await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalInput, -1)], Admin, default)).Succeeded);
    }

    [Fact]
    public async Task Adding_is_all_or_nothing_and_rejects_duplicates()
    {
        var device = await NewDevice("CH-2", "10.50.0.2");
        await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalInput, 0)], Admin, default);
        var version = _catalog.ConfigurationVersion;

        var result = await _catalog.AddChannelsAsync(
            [Channel(device, ChannelKind.DigitalInput, 1), Channel(device, ChannelKind.DigitalInput, 0),
             Channel(device, ChannelKind.DigitalOutput, 2), Channel(device, ChannelKind.DigitalOutput, 2)], Admin, default);

        Assert.False(result.Succeeded);
        Assert.Contains(result.Problems, p => p.Position == 1 && p.Problem.Issue == DeviceIssue.ChannelDuplicate);   // đã có
        Assert.Contains(result.Problems, p => p.Position == 3 && p.Problem.Issue == DeviceIssue.ChannelDuplicate);   // trùng trong lô
        Assert.Single(ChannelsOf(device));
        Assert.Equal(version, _catalog.ConfigurationVersion);
    }

    [Fact]
    public async Task Channels_cannot_be_added_to_a_deleted_device()
    {
        var device = await NewDevice("CH-3", "10.50.0.3");
        await _catalog.DeleteAsync([device], Admin, default);

        var result = await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalInput, 0)], Admin, default);

        Assert.Contains(result.Problems, p => p.Problem.Issue == DeviceIssue.NotFound);
    }

    // ───────────── Xoá kênh (xoá hẳn)

    [Fact]
    public async Task Delete_removes_channels_permanently_and_reports_zone_impact()
    {
        var device = _catalog.GetDevices().First(d => !d.Deleted).Id;   // thiết bị mẫu: DI0–DI3 có vùng
        var keys = ChannelsOf(device).Where(c => c.Kind == ChannelKind.DigitalInput && c.Index <= 1).Select(ChannelKey.Of).ToList();

        var impact = _catalog.PreviewDeleteChannels(keys);
        var result = await _catalog.DeleteChannelsAsync(keys, Admin, default);

        Assert.Equal(new ChannelDeleteImpact(2, 2, 2), impact);
        Assert.True(result.Succeeded);
        Assert.DoesNotContain(ChannelsOf(device), c => c.Kind == ChannelKind.DigitalInput && c.Index <= 1);

        // Thêm lại là kênh mới: tên mặc định, không có vùng (không khôi phục)
        await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalInput, 0)], Admin, default);
        var again = ChannelsOf(device).Single(c => c.Kind == ChannelKind.DigitalInput && c.Index == 0);
        Assert.Equal(("DI0", string.Empty), (again.Name, again.Zone));
    }

    [Fact]
    public async Task Deleting_or_editing_a_missing_channel_changes_nothing()
    {
        var device = await NewDevice("CH-4", "10.50.0.4");
        await _catalog.AddChannelsAsync([Channel(device, ChannelKind.DigitalInput, 0)], Admin, default);

        var delete = await _catalog.DeleteChannelsAsync(
            [new ChannelKey(device, ChannelKind.DigitalInput, 0), new ChannelKey(device, ChannelKind.DigitalInput, 5)], Admin, default);
        var edit = await _catalog.UpdateChannelsAsync([new ChannelUpdate(device, ChannelKind.DigitalOutput, 3, "X", null, null)], Admin, default);

        Assert.Contains(delete.Problems, p => p.Position == 1 && p.Problem.Issue == DeviceIssue.ChannelNotFound);
        Assert.Single(ChannelsOf(device));
        Assert.Contains(edit.Problems, p => p.Problem.Issue == DeviceIssue.ChannelNotFound);
    }

    [Fact]
    public async Task Read_only_source_refuses_adding_and_deleting_channels()
    {
        var catalog = new LegacyDeviceCatalog("cmsalarm_next", [], [], []);
        var key = new ChannelKey(Guid.NewGuid(), ChannelKind.DigitalInput, 0);

        Assert.Contains((await catalog.AddChannelsAsync([Channel(key.DeviceId, key.Kind, 0)], Admin, default)).Problems,
            p => p.Problem.Issue == DeviceIssue.ReadOnlySource);
        Assert.Contains((await catalog.DeleteChannelsAsync([key], Admin, default)).Problems, p => p.Problem.Issue == DeviceIssue.ReadOnlySource);
    }

    // ───────────── Nhập Excel, giả lập, đánh số từ 0

    [Fact]
    public async Task Import_adds_missing_channels_within_range_and_rejects_out_of_range()
    {
        var device = await NewDevice("CH-5", "10.50.0.5");
        var set = new DeviceImportSet([],
        [
            new ChannelImportRow(2, "10.50.0.5", null, null, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyClosed, "Z1", []),
            new ChannelImportRow(3, "10.50.0.5", 502, 1, ChannelKind.DigitalOutput, 5, null, null, null, []),
        ]);

        var preview = _catalog.PreviewImport(set);
        Assert.All(preview.Rows, r => Assert.Equal(ImportAction.Create, r.Action));
        Assert.True((await _catalog.ApplyImportAsync(set, Admin, default)).Succeeded);
        Assert.Equal([("DI0", "Cửa"), ("DO5", "DO5")], ChannelsOf(device).Select(c => ($"{DeviceWorkbook.KindText(c.Kind)}{c.Index}", c.Name)));

        var outOfRange = _catalog.PreviewImport(new DeviceImportSet([],
            [new ChannelImportRow(2, "10.50.0.5", null, null, ChannelKind.DigitalInput, 6, null, null, null, [])]));
        Assert.Contains(outOfRange.Rows.Single().Problems, p => p.Issue == DeviceIssue.ChannelInvalid);
    }

    [Fact]
    public async Task Simulation_handles_devices_with_few_or_no_channels()
    {
        var empty = await NewDevice("CH-6", "10.50.0.6");
        var outputsOnly = await NewDevice("CH-7", "10.50.0.7");
        await _catalog.AddChannelsAsync([Channel(outputsOnly, ChannelKind.DigitalOutput, 3)], Admin, default);

        for (var i = 0; i < 500; i++)
        {
            _catalog.SimulateTick();
        }

        Assert.Empty(ChannelsOf(empty));
        Assert.Null(ChannelsOf(outputsOnly).Single().ChangedAt);   // giả lập chỉ đổi kênh DI đang có
    }

    [Fact]
    public void Channels_are_numbered_from_zero_on_screen_and_in_Excel()
    {
        UiText.SetCulture(UiText.Vietnamese);
        var device = _catalog.GetDevices().First(d => !d.Deleted);
        var channels = ChannelsOf(device.Id);
        using var stream = new MemoryStream();

        DeviceWorkbook.Write(stream, [device], channels, UiText.Culture);
        stream.Position = 0;
        var read = DeviceWorkbook.Read(stream);

        Assert.Equal("DI0", DeviceFormat.Channel(channels[0]));
        Assert.Equal(channels.Select(c => (c.Kind, c.Index)), read.Set.Channels.Select(c => (c.Kind, c.Index)));
        Assert.Contains(read.Set.Channels, c => c.Kind == ChannelKind.DigitalOutput && c.Index == 0);
    }

    // ───────────── Giao diện: hộp Thêm kênh, lọc theo thiết bị, khung kênh trống

    [Fact]
    public void Add_dialog_suggests_the_first_free_number_and_builds_named_channels()
    {
        Sta.Run(() =>
        {
            UiText.SetCulture(UiText.Vietnamese);
            var id = Guid.NewGuid();
            ChannelRecord[] existing =
            [
                new(id, ChannelKind.DigitalInput, 0, "A", ContactType.NormallyOpen, string.Empty, null, null),
                new(id, ChannelKind.DigitalInput, 1, "B", ContactType.NormallyOpen, string.Empty, null, null),
            ];
            var choice = new ChannelDeviceChoice(id, "Kho 1", "Kho 1", _catalog.Profiles[0], existing);
            using var dialog = new ChannelAddDialog([choice], id, _ => null, new RecordingErrorReporter());

            Assert.Equal((2, 2), (dialog.From, dialog.To));   // DI0, DI1 đã có ⇒ gợi ý DI2

            dialog.SetRange(ChannelKind.DigitalOutput, 0, 5);
            Assert.True(dialog.CanAdd);
            Assert.Equal(["DO0", "DO1", "DO2", "DO3", "DO4", "DO5"], dialog.Drafts().Select(d => d.Name));

            dialog.SetRange(ChannelKind.DigitalOutput, 4, 2);
            Assert.False(dialog.CanAdd);   // Đến < Từ
            dialog.SetRange(ChannelKind.DigitalOutput, 0, ChannelAddDialog.MaxChannels);
            Assert.False(dialog.CanAdd);   // quá số kênh mỗi lần
        });
    }

    [Fact]
    public void Device_filter_shows_only_that_device_and_lists_new_devices()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            using var page = NewPage(demo);
            page.Localize();
            var target = demo.DeviceCatalog.GetDevices().First(d => !d.Deleted).Id;

            page.FilterChannelsByDevice(target);
            Assert.Equal(12, page.VisibleChannelCount);
            Assert.All(page.VisibleChannels, c => Assert.Equal(target, c.DeviceId));

            // Thiết bị thêm sau ⇒ có trong ô lọc sau lần đọc kế tiếp; lọc theo nó ⇒ chưa có kênh
            var added = demo.DeviceCatalog.SaveAsync(null, 0, Draft("NEW-9", "10.60.0.9"), Admin, default).GetAwaiter().GetResult().Ids[0];
            page.Poll();
            page.FilterChannelsByDevice(added);
            Assert.Equal(0, page.VisibleChannelCount);

            page.FilterChannelsByDevice(null);
            Assert.Equal(119 * 12, page.VisibleChannelCount);
        });
    }

    [Fact]
    public void Device_without_channels_shows_add_prompt_without_rebuilding_every_tick()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var added = demo.DeviceCatalog.SaveAsync(null, 0, Draft("NEW-8", "10.60.0.8"), Admin, default).GetAwaiter().GetResult().Ids[0];
            using var page = NewPage(demo);
            page.Localize();

            page.SelectDevices([added]);
            Assert.True(page.DetailShowsNoChannels);
            var rebuilds = page.DetailRebuildCount;
            for (var i = 0; i < 10; i++)
            {
                demo.DeviceCatalog.SimulateTick();
                page.Poll();
            }

            Assert.Equal(rebuilds, page.DetailRebuildCount);

            // Thêm kênh ⇒ khung chuyển sang chip kênh
            demo.DeviceCatalog.AddChannelsAsync([Channel(added, ChannelKind.DigitalInput, 0)], Admin, default).GetAwaiter().GetResult();
            page.Poll();
            Assert.False(page.DetailShowsNoChannels);
        });
    }

    private async Task<Guid> NewDevice(string label, string host) => (await _catalog.SaveAsync(null, 0, Draft(label, host), Admin, default)).Ids[0];

    private List<ChannelRecord> ChannelsOf(Guid device) => [.. _catalog.GetChannels().Where(c => c.DeviceId == device)];

    private static ChannelDraft Channel(Guid device, ChannelKind kind, int index) =>
        new(device, kind, index, string.Empty, ContactType.NormallyOpen, string.Empty);

    private static DeviceDraft Draft(string label, string host) =>
        new("Thiết bị " + label, "ADAM-6060", host, 502, 1, "Kho Hà Nội", "Kho chính", true, 500, string.Empty);

    private static DevicesPage NewPage(DemoEnvironment demo)
    {
        var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
        return new DevicesPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
    }
}
