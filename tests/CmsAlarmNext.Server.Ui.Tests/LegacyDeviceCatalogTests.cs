using CmsAlarmNext.Server.Legacy;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>
/// Đọc bản sao CSDL CMS cũ cho trang Thiết bị. Test tích hợp cuối tệp chỉ chạy khi đặt biến môi trường
/// <c>CMSNEXT_LEGACY_DB</c> (vd "Host=localhost;Database=cmsalarm_next;Username=postgres") và PGPASSWORD / pgpass — máy dev.
/// </summary>
public sealed class LegacyDeviceCatalogTests
{
    private static readonly DeviceProfile[] Profiles = [new("ADAM-6060", "ADAM-6060", "ADAM60XX", 502, 6, 6)];

    [Fact]
    public void Device_takes_address_from_its_line_and_line_is_dropped()
    {
        var (devices, channels, profiles, sites) = LegacyDeviceMapper.Map(
            [new LegacyStation(1, "Trạm 1 ")],
            [new LegacyLine(1, "RD", 1, "192.168.0.168", 502, false)],
            [new LegacyDevice(1, "DV_0", "Adam6060", 0, 1, false, "")],
            [
                new LegacyInputOutput(2, "DO_DV_0_0", 1, 0, 1, 0),
                new LegacyInputOutput(1, "DI_DV_0_0", 1, 0, 0, 1),
                new LegacyInputOutput(3, "AI lạ", 1, 0, 7, 0),
            ],
            Profiles);

        var device = Assert.Single(devices);
        var s = device.Settings;
        // GD-02f: trạm ⇒ site cùng tên (đã bỏ khoảng trắng), id ổn định theo tên
        var site = Assert.Single(sites);
        Assert.Equal(("Trạm 1", LegacyDeviceMapper.SiteId("trạm 1")), (site.Name, site.Id));
        Assert.Equal(("DV_0", "ADAM-6060", "192.168.0.168", 502, 0, (Guid?)site.Id, true),
            (s.Name, s.ProfileId, s.Host, s.Port, s.UnitId, s.SiteId, s.Enabled));
        Assert.Equal(Profiles, profiles);   // mã hiệu được hỗ trợ ⇒ không khai báo thêm
        Assert.Equal(DeviceConnectionState.Unknown, device.State);   // không kết nối thiết bị → chưa rõ
        // Số kênh giữ nguyên ioindex (đếm từ 0, GD-02c): ioindex 0 ⇒ DI0 / DO0
        Assert.Collection(channels,
            c => Assert.Equal((ChannelKind.DigitalInput, 0, ContactType.NormallyClosed, "DI_DV_0_0"), (c.Kind, c.Index, c.Contact, c.Name)),
            c => Assert.Equal((ChannelKind.DigitalOutput, 0, ContactType.NormallyOpen, "DO_DV_0_0"), (c.Kind, c.Index, c.Contact, c.Name)));
        Assert.All(channels, c => Assert.Null(c.Value));
    }

    [Fact]
    public void Disabled_line_or_device_disables_the_device_and_com_lines_keep_their_port_name()
    {
        var (devices, _, profiles, _) = LegacyDeviceMapper.Map(
            [],
            [new LegacyLine(1, "A", 0, "10.0.0.1", 0, true), new LegacyLine(2, "B", 0, "COM3", 9600, false, DeviceType: 2)],
            [new LegacyDevice(1, "X", "Adam6060", 1, 1, false, ""), new LegacyDevice(2, "Y", "Adam4050", 2, 2, true, "ghi chú"), new LegacyDevice(3, "Z", "", 1, 99, false, "")],
            [],
            Profiles);

        Assert.Equal([false, false, false], devices.Select(d => d.Settings.Enabled));
        Assert.All(devices, d => Assert.Equal(DeviceConnectionState.Disabled, d.State));
        Assert.Equal(502, devices[0].Settings.Port);            // cổng 0 trên Line TCP → mặc định Modbus
        Assert.Equal(("COM3", 9600, "Adam4050"), (devices[1].Settings.Host, devices[1].Settings.Port, devices[1].Settings.ProfileId));
        Assert.Equal(string.Empty, devices[2].Settings.Host);   // Line không tồn tại
        // GD-02e: mã hiệu chưa hỗ trợ ⇒ khai báo thêm (0 kênh), chủng loại theo loại thiết bị của Line (2 = ADAM40XX); mã hiệu rỗng thì không
        Assert.Equal(["ADAM-6060", "Adam4050"], profiles.Select(p => p.Id));
        Assert.Equal(("ADAM40XX", 0, 0), (profiles[1].Category, profiles[1].DigitalInputs, profiles[1].DigitalOutputs));
        Assert.Equal(LegacyDeviceMapper.DeviceId(1), devices[0].Id);
        Assert.NotEqual(LegacyDeviceMapper.DeviceId(1), LegacyDeviceMapper.DeviceId(2));
        Assert.All(devices, d => Assert.Null(d.Settings.SiteId));   // Line không thuộc trạm nào ⇒ chưa có site
    }

    [Fact]
    public void Stations_with_the_same_name_share_one_site_and_blank_names_give_no_site()
    {
        var (devices, _, _, sites) = LegacyDeviceMapper.Map(
            [new LegacyStation(1, "Kho A"), new LegacyStation(2, "kho a "), new LegacyStation(3, "  ")],
            [new LegacyLine(1, "L1", 1, "10.0.0.1", 502, false), new LegacyLine(2, "L2", 2, "10.0.0.2", 502, false),
                new LegacyLine(3, "L3", 3, "10.0.0.3", 502, false)],
            [new LegacyDevice(1, "X", "Adam6060", 1, 1, false, ""), new LegacyDevice(2, "Y", "Adam6060", 1, 2, false, ""),
                new LegacyDevice(3, "Z", "Adam6060", 1, 3, false, "")],
            [],
            Profiles);

        var site = Assert.Single(sites);
        Assert.Equal("Kho A", site.Name);
        Assert.Equal([site.Id, site.Id, (Guid?)null], devices.Select(d => d.Settings.SiteId));
    }

    [Theory]
    [InlineData(0, "ADAM60XX")]
    [InlineData(6, "CP")]
    [InlineData(15, "RISCO")]
    [InlineData(16, "16")]
    [InlineData(-1, "-1")]
    public void Line_device_type_maps_to_the_old_category_name(int deviceType, string expected) =>
        Assert.Equal(expected, LegacyDeviceMapper.LineCategory(deviceType));

    [Theory]
    [InlineData("Host=localhost;Database=monitoringdb;Username=postgres")]
    [InlineData("Host=localhost;Database=MonitoringDB;Username=postgres")]
    [InlineData("Host=localhost;Username=postgres")]
    public void Original_database_or_missing_database_is_refused(string connectionString) =>
        Assert.Throws<InvalidOperationException>(() => LegacyDeviceCatalog.ValidateConnectionString(connectionString));

    [Fact]
    public async Task Every_write_is_refused_as_read_only()
    {
        var catalog = new LegacyDeviceCatalog("cmsalarm_next", [], [], []);
        var admin = new AdminUser("admin", "admin");
        var draft = new DeviceDraft("A", "ADAM-6060", "10.0.0.1", 502, 1, null, true, 500, "");
        var site = new DeviceSite(Guid.NewGuid(), "Kho", string.Empty, 1);

        var results = new[]
        {
            await catalog.SaveAsync(null, 0, draft, admin, default),
            await catalog.CreateManyAsync([draft], admin, default),
            await catalog.UpdateManyAsync([Guid.NewGuid()], new DevicePatch(Enabled: false), admin, default),
            await catalog.DeleteAsync([Guid.NewGuid()], admin, default),
            await catalog.RestoreAsync([Guid.NewGuid()], admin, default),
            await catalog.UpdateChannelsAsync([], admin, default),
            await catalog.ApplyImportAsync(new DeviceImportSet([], []), admin, default),
            await catalog.CreateSiteAsync("Kho", string.Empty, admin, default),
            await catalog.UpdateSiteAsync(site.Id, site.Revision, "Kho 2", string.Empty, admin, default),
            await catalog.DeleteSiteAsync(site.Id, admin, default),
        };

        Assert.All(results, r => Assert.Contains(r.Problems, p => p.Problem.Issue == DeviceIssue.ReadOnlySource));
        Assert.False(catalog.PreviewImport(new DeviceImportSet([new DeviceImportRow(2, "A", null, "10.0.0.1", null, null, null, null, null, null, [])], [])).CanApply);
        Assert.Equal(ConnectionTestOutcome.Unknown, (await catalog.TestConnectionAsync(draft, default)).Outcome);
    }

    [Fact]
    public void Reads_the_copy_database_when_configured()
    {
        var connectionString = Environment.GetEnvironmentVariable("CMSNEXT_LEGACY_DB");
        if (string.IsNullOrEmpty(connectionString))
        {
            return;   // không cấu hình (CI / máy khác) — chỉ chạy trên máy dev có bản sao
        }

        var catalog = LegacyDeviceCatalog.Load(connectionString);

        Assert.NotEmpty(catalog.GetDevices());
        Assert.All(catalog.GetDevices(), d => Assert.Equal(d.Settings.Enabled ? DeviceConnectionState.Unknown : DeviceConnectionState.Disabled, d.State));
        Assert.All(catalog.GetChannels(), c => Assert.Contains(catalog.GetDevices(), d => d.Id == c.DeviceId));
    }
}
