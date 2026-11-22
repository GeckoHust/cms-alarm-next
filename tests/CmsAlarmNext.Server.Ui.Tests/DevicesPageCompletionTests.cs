using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Pages;
using CmsAlarmNext.Server.Ui.Preferences;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-02b — hoàn thiện giao diện trang Thiết bị (phiếu <c>docs/tasks/GD-02b-hoan-thien-giao-dien-thiet-bi.md</c>, mục L1–L8).</summary>
public sealed class DevicesPageCompletionTests
{
    private static readonly AdminUser Admin = new("admin", "admin");

    // ───────────── L1: tab đổi chữ cùng độ rộng vẫn vẽ lại (EN hiện "Thiết bị")

    [Fact]
    public void Tab_header_redraws_when_new_text_has_the_same_width()
    {
        Sta.Run(() =>
        {
            using var tab = new TabHeader { Text = "ab" };
            _ = tab.Handle;
            var size = tab.Size;
            var invalidated = 0;
            tab.Invalidated += (_, _) => invalidated++;

            tab.Text = "ba";

            Assert.Equal(size, tab.Size);
            Assert.True(invalidated > 0, "đổi chữ mà không vẽ lại");
        });
    }

    // ───────────── L2: chip giữ độ rộng khi số đếm đổi (bộ lọc bên cạnh không nhảy)

    [Fact]
    public void Status_chip_keeps_its_width_while_the_count_changes()
    {
        Sta.Run(() =>
        {
            using var chip = new StatusChip { MinCountDigits = 3, DotColor = Color.Red };
            chip.SetContent("Mất kết nối", 9);
            var width = chip.Width;

            chip.SetContent("Mất kết nối", 12);
            Assert.Equal(width, chip.Width);
            chip.SetContent("Mất kết nối", 105);
            Assert.Equal(width, chip.Width);
        });
    }

    // ───────────── L3: chip kênh không lặp "DO4 DO4"

    [Theory]
    [InlineData("DO4", "DO4 · Mức 0")]
    [InlineData("", "DO4 · Mức 0")]
    [InlineData("  do4 ", "DO4 · Mức 0")]
    [InlineData("Còi", "DO4 Còi · Mức 0")]
    public void Channel_chip_does_not_repeat_the_channel_code(string name, string expected)
    {
        UiText.SetCulture(UiText.Vietnamese);
        var channel = new ChannelRecord(Guid.NewGuid(), ChannelKind.DigitalOutput, 4, name, ContactType.NormallyOpen, string.Empty, false, null);

        Assert.Equal(expected, DevicesPage.ChannelChipText(channel));
    }

    // ───────────── L4: dữ liệu mẫu — mất kết nối tự có lại, không trôi; có lại thì kênh có giá trị

    [Fact]
    public void Simulated_disconnections_recover_and_do_not_drift()
    {
        using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), simulate: false);
        var initial = catalog.GetDevices().Count(d => !d.Deleted && d.State == DeviceConnectionState.Disconnected);
        var peak = 0;

        for (var tick = 0; tick < 2000; tick++)
        {
            catalog.SimulateTick();
            var live = catalog.GetDevices().Where(d => !d.Deleted).ToList();
            var disconnected = live.Count(d => d.State == DeviceConnectionState.Disconnected);
            peak = Math.Max(peak, disconnected);
            Assert.True(disconnected < live.Count * 0.2, $"nhịp {tick}: {disconnected}/{live.Count} thiết bị mất kết nối");

            var connected = live.Where(d => d.State == DeviceConnectionState.Connected).Select(d => d.Id).ToHashSet();
            Assert.All(catalog.GetChannels().Where(c => connected.Contains(c.DeviceId)), c => Assert.NotNull(c.Value));
        }

        // Giả lập vẫn có mất kết nối thoáng qua (không đứng im)
        Assert.True(peak > initial, $"không có lần mất kết nối nào ngoài {initial} thiết bị ban đầu");
    }

    // ───────────── L6: kiểm trước khi thêm hàng loạt

    [Fact]
    public async Task Validate_create_reports_the_same_problems_as_create_and_writes_nothing()
    {
        using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 20, simulate: false);
        var existing = catalog.GetDevices().First(d => !d.Deleted).Settings;
        // GD-02e: không còn mã — trùng địa chỉ trong lô / với thiết bị đang có, tên trống
        DeviceDraft[] drafts = [Draft("V-1", "10.7.0.1"), Draft("V-2", "10.7.0.1"), Draft("V-3", "10.7.0.3") with { Name = " " }, Draft("V-4", existing.Host)];
        var version = catalog.ConfigurationVersion;
        var count = catalog.GetDevices().Count;

        var problems = catalog.ValidateCreate(drafts);

        Assert.Equal(version, catalog.ConfigurationVersion);
        Assert.Equal(count, catalog.GetDevices().Count);
        Assert.DoesNotContain(problems, p => p.Position == 0);
        Assert.Contains(problems, p => p.Position == 1 && p.Problem.Issue == DeviceIssue.AddressDuplicate);
        Assert.Contains(problems, p => p.Position == 2 && p.Problem.Issue == DeviceIssue.NameRequired);
        Assert.Contains(problems, p => p.Position == 3 && p.Problem.Issue == DeviceIssue.AddressDuplicate);

        var created = await catalog.CreateManyAsync(drafts, Admin, default);
        Assert.False(created.Succeeded);
        Assert.Equal(problems.OrderBy(p => p.Position).ThenBy(p => p.Problem.Issue), created.Problems.OrderBy(p => p.Position).ThenBy(p => p.Problem.Issue));
        Assert.Empty(catalog.ValidateCreate([Draft("V-9", "10.7.0.9")]));
    }

    [Fact]
    public void Read_only_source_rejects_every_row_before_create()
    {
        var catalog = new LegacyDeviceCatalog("cmsalarm_next", [], [], []);

        var problems = catalog.ValidateCreate([Draft("A", "10.0.0.1"), Draft("B", "10.0.0.2")]);

        Assert.Equal([0, 1], problems.Select(p => p.Position));
        Assert.All(problems, p => Assert.Equal(DeviceIssue.ReadOnlySource, p.Problem.Issue));
    }

    [Fact]
    public void Bulk_add_preview_flags_address_clashes_and_blocks_create()
    {
        Sta.Run(() =>
        {
            using var catalog = new DemoDeviceCatalog(TimeProvider.System, new DemoAuditFeed(TimeProvider.System), deviceCount: 20, simulate: false);
            using var dialog = new BulkCreateDialog(catalog.Profiles, [], [], catalog.ValidateCreate, _ => null, new RecordingErrorReporter());

            // Thiết bị mẫu 0, 1, 2 dùng 192.168.10.10 – .12
            dialog.SetRange("192.168.10.9", "192.168.10.12", "NEW-{n:00}");
            Assert.Equal(4, dialog.PreviewRowCount);
            Assert.Equal(3, dialog.ErrorRowCount);
            Assert.False(dialog.CanCreate);

            dialog.SetRange("10.20.0.1", "10.20.0.5", "NEW-{n:00}");
            Assert.Equal(5, dialog.PreviewRowCount);
            Assert.Equal(0, dialog.ErrorRowCount);
            Assert.True(dialog.CanCreate);
        });
    }

    [Fact]
    public void Bulk_add_preview_that_cannot_validate_reports_and_still_allows_create()
    {
        Sta.Run(() =>
        {
            var errors = new RecordingErrorReporter();
            var profiles = new[] { new DeviceProfile("ADAM-6060", "ADAM-6060", "ADAM60XX", 502, 6, 6) };
            using var dialog = new BulkCreateDialog(profiles, [], [], _ => throw new TimeoutException("CSDL không trả lời"), _ => null, errors);

            dialog.RefreshPreview();

            // "Chưa rõ" không phải "lỗi": không chặn tạo (lúc tạo kiểm lại), nhưng phải ghi log
            Assert.Equal(0, dialog.ErrorRowCount);
            Assert.True(dialog.CanCreate);
            Assert.Contains(errors.Reports, r => r.Exception is TimeoutException);
        });
    }

    // ───────────── L7: tab Kênh

    [Fact]
    public void View_channels_shows_exactly_that_device_and_total_skips_deleted_devices()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var target = demo.DeviceCatalog.SaveAsync(null, 0, Draft("T-1", "10.30.0.1") with { Name = "Kho 1" }, Admin, default).GetAwaiter().GetResult().Ids[0];
            var other = demo.DeviceCatalog.SaveAsync(null, 0, Draft("T-10", "10.30.0.10") with { Name = "Kho 10" }, Admin, default).GetAwaiter().GetResult().Ids[0];
            // GD-02c: thiết bị mới chưa có kênh — thêm 3 kênh cho T-1, 2 kênh cho T-10
            Assert.True(demo.DeviceCatalog.AddChannelsAsync(
                [Channel(target, ChannelKind.DigitalInput, 0), Channel(target, ChannelKind.DigitalInput, 1), Channel(target, ChannelKind.DigitalOutput, 0),
                 Channel(other, ChannelKind.DigitalInput, 0), Channel(other, ChannelKind.DigitalInput, 1)], Admin, default).GetAwaiter().GetResult().Succeeded);
            using var page = NewPage(demo);
            page.Localize();

            // 120 thiết bị mẫu (1 đã xoá) mỗi thiết bị 12 kênh + 5 kênh mới
            Assert.Equal(119 * 12 + 5, page.ChannelTotal);

            page.ShowChannelsOfDevice(target);

            Assert.Equal(3, page.VisibleChannelCount);
            Assert.All(page.VisibleChannels, c => Assert.Equal(target, c.DeviceId));
        });
    }

    [Fact]
    public void Channel_tab_sorts_by_column_and_reverses_on_second_click()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            using var page = NewPage(demo);
            page.Localize();

            page.SortChannelsBy("name");
            var names = page.VisibleChannels.Select(c => c.Name).ToList();
            Assert.Equal(names.Order(StringComparer.CurrentCultureIgnoreCase), names);

            page.SortChannelsBy("name");
            names = [.. page.VisibleChannels.Select(c => c.Name)];
            Assert.Equal(names.OrderDescending(StringComparer.CurrentCultureIgnoreCase), names);
        });
    }

    // ───────────── L8: ghi nhớ lựa chọn của trang

    [Fact]
    public void Device_page_choices_survive_reopening_and_a_language_only_save()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            using (var page = NewPage(demo))
            {
                page.Localize();
                page.SetDeviceColumnVisible("site", false);
                page.SetDeviceColumnVisible("note", true);
                page.SortDevicesBy("host", ascending: false);
                page.ToggleDetail();
            }

            // Cửa sổ chính chỉ ghi ngôn ngữ (Devices = null) — không được xoá lựa chọn của trang
            demo.Services.Preferences.Save(new UiPreferences("en"));

            using var reopened = NewPage(demo);
            Assert.False(reopened.IsDeviceColumnVisible("site"));
            Assert.True(reopened.IsDeviceColumnVisible("note"));
            Assert.Equal("host", reopened.DeviceSortColumn);
            Assert.False(reopened.DeviceSortAscending);
            Assert.True(reopened.DetailCollapsed);
            Assert.Equal("en", demo.Services.Preferences.Load().Language);
        });
    }

    [Fact]
    public void Unknown_saved_columns_and_sort_fall_back_to_defaults()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            demo.Services.Preferences.Save(new UiPreferences("vi", new DevicesPagePreferences(new Dictionary<string, bool> { ["khong-co"] = true }, "index", false, false)));

            using var page = NewPage(demo);

            Assert.True(page.IsDeviceColumnVisible("name"));
            Assert.True(page.IsDeviceColumnVisible("site"));
            Assert.False(page.IsDeviceColumnVisible("note"));
            Assert.Equal("name", page.DeviceSortColumn);   // STT không sắp xếp được ⇒ giữ mặc định
            Assert.True(page.DeviceSortAscending);
        });
    }

    [Fact]
    public void Columns_missing_from_saved_choices_keep_their_default()
    {
        // Tệp lưu trước khi có cột Số DI / Số DO: chỉ nhắc các cột cũ — cột mới phải hiện theo mặc định, cột đã ẩn vẫn ẩn
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var old = new Dictionary<string, bool> { ["name"] = true, ["host"] = true, ["site"] = false, ["note"] = false };
            demo.Services.Preferences.Save(new UiPreferences("vi", new DevicesPagePreferences(old)));

            using var page = NewPage(demo);

            Assert.True(page.IsDeviceColumnVisible("di"));
            Assert.True(page.IsDeviceColumnVisible("do"));
            Assert.False(page.IsDeviceColumnVisible("site"));
            Assert.False(page.IsDeviceColumnVisible("poll"));
        });
    }

    // ───────────── Bổ sung 2026-11-21: cột Số DI / Số DO sau cột Loại, ô lọc "Tất cả"

    [Fact]
    public void Device_list_shows_input_and_output_counts_right_after_type()
    {
        Sta.Run(() =>
        {
            // Thiết bị đọc từ CMS cũ có thể ít kênh hơn hồ sơ (6 DI + 6 DO): cột đếm theo kênh thật
            var id = Guid.NewGuid();
            var device = new DeviceRecord(id, 1, Draft("OLD-1", "10.40.0.1"), false, DeviceConnectionState.Unknown, null);
            ChannelRecord[] channels =
            [
                new(id, ChannelKind.DigitalInput, 0, "Cửa", ContactType.NormallyOpen, string.Empty, null, null),
                new(id, ChannelKind.DigitalInput, 1, "Hồng ngoại", ContactType.NormallyOpen, string.Empty, null, null),
                new(id, ChannelKind.DigitalOutput, 0, "Còi", ContactType.NormallyOpen, string.Empty, null, null),
            ];
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false,
                legacyDevices: new LegacyDeviceCatalog("cmsalarm_next", [device], channels, []));
            using var page = NewPage(demo);
            page.Localize();
            var grid = page.DeviceGrid;

            // GD-02e: Chủng loại ngay trước Mã hiệu (cột "profile", trước là "Loại"); chủng loại suy ra từ mã hiệu
            Assert.Equal(grid.Columns["category"]!.DisplayIndex + 1, grid.Columns["profile"]!.DisplayIndex);
            Assert.Equal(("Chủng loại", "Mã hiệu"), (grid.Columns["category"]!.HeaderText, grid.Columns["profile"]!.HeaderText));
            Assert.Equal(("ADAM60XX", "ADAM-6060"), (grid.Rows[0].Cells["category"].Value, grid.Rows[0].Cells["profile"].Value));
            Assert.Equal(grid.Columns["profile"]!.DisplayIndex + 1, grid.Columns["di"]!.DisplayIndex);
            Assert.Equal(grid.Columns["profile"]!.DisplayIndex + 2, grid.Columns["do"]!.DisplayIndex);
            Assert.Equal("2", grid.Rows[0].Cells["di"].Value);
            Assert.Equal("1", grid.Rows[0].Cells["do"].Value);
            Assert.Equal("Số DI", grid.Columns["di"]!.HeaderText);
            Assert.Equal("Tất cả", UiText.Get("Dev_AllSites"));
            Assert.Equal("Tất cả", UiText.Get("Dev_AllProfiles"));
        });
    }

    [Fact]
    public void Old_preferences_file_without_page_choices_still_loads()
    {
        using var temp = new TempDirectory();
        var path = temp.File("server-ui.json");
        File.WriteAllText(path, "{\"Language\": \"en\"}");

        var loaded = new JsonUiPreferencesStore(path).Load();

        Assert.Equal("en", loaded.Language);
        Assert.Null(loaded.Devices);
    }

    private static DevicesPage NewPage(DemoEnvironment demo)
    {
        var session = new AdminSession(demo.Services.Auth, new RecordingErrorReporter());
        return new DevicesPage(new PageContext(demo.Services, session, new AdminGate(session), _ => { }));
    }

    private static ChannelDraft Channel(Guid device, ChannelKind kind, int index) =>
        new(device, kind, index, string.Empty, ContactType.NormallyOpen, string.Empty);

    private static DeviceDraft Draft(string label, string host) =>
        new("Thiết bị " + label, "ADAM-6060", host, 502, 1, "Kho Hà Nội", "Kho chính", true, 500, string.Empty);
}
