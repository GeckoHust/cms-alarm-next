using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>GD-05b: <see cref="IArmControl"/> của giao diện trên chế độ mẫu — dữ liệu mẫu, nhật ký thao tác, xoá site xoá trạng thái ARM.</summary>
public sealed class ArmControlTests : IDisposable
{
    private static readonly AdminUser Operator = new("trucban", "Trực ban")
    {
        Permissions = PermissionSet.FromRoles([new RoleGrant("Trực ban", false, [Permissions.ArmingControl, Permissions.DevicesManage])]),
    };

    private readonly TempDirectory _temp = new();
    private readonly DemoEnvironment _demo;

    public ArmControlTests() => _demo = DemoEnvironment.Create(preferencesPath: _temp.File("prefs.json"), startBackgroundLog: false);

    private IArmControl Arms => _demo.Services.Arms;

    public void Dispose()
    {
        _demo.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void Demo_has_armed_disarmed_and_one_unknown_site()
    {
        var sites = _demo.Services.Devices.GetSites();
        var states = sites.Select(s => Arms.States.Of(new ArmGroup(s.Id))).ToList();

        Assert.True(Arms.IsLoaded);
        Assert.Contains(ArmState.Armed, states);
        Assert.Contains(ArmState.Disarmed, states);
        Assert.Equal(1, states.Count(s => s == ArmState.Unknown));
        Assert.All(Arms.States.Groups.Values, g => Assert.True(g.State is ArmState.Armed or ArmState.Disarmed));
    }

    [Fact]
    public async Task Set_goes_through_the_core_and_shows_up_in_the_audit_feed()
    {
        var site = _demo.Services.Devices.GetSites().First(s => Arms.States.Of(new ArmGroup(s.Id)) == ArmState.Unknown);
        var group = new ArmGroup(site.Id);
        var version = Arms.Version;

        Assert.Equal(new ArmProblem(ArmIssue.PermissionDenied),
            await Arms.SetAsync(group, ArmState.Armed, 0, new AdminUser("xem", "Xem"), default));
        Assert.Equal(new ArmProblem(ArmIssue.InvalidTarget), await Arms.SetAsync(group, ArmState.Unknown, 0, Operator, default));
        Assert.Null(await Arms.SetAsync(group, ArmState.Armed, 0, Operator, default));

        Assert.Equal((ArmState.Armed, 1L), (Arms.States.Of(group), Arms.States.RevisionOf(group)));
        Assert.True(Arms.Version > version);
        var entry = _demo.Services.Audit.GetSince(0)[^1];
        Assert.Equal(("trucban", "ARM site", $"{site.Name}: chưa rõ → ARM"), (entry.User, entry.Action, entry.Detail));

        // Site không còn ⇒ lỗi rõ
        Assert.Equal(new ArmProblem(ArmIssue.SiteNotFound), await Arms.SetAsync(new ArmGroup(Guid.NewGuid()), ArmState.Armed, 0, Operator, default));
    }

    [Fact]
    public async Task Deleting_a_site_deletes_its_arm_state()
    {
        var devices = _demo.Services.Devices;
        var site = (await devices.CreateSiteAsync("Kho xoá thử", string.Empty, Operator, default)).Ids[0];
        Assert.Null(await Arms.SetAsync(new ArmGroup(site), ArmState.Armed, 0, Operator, default));

        Assert.True((await devices.DeleteSiteAsync(site, Operator, default)).Succeeded);

        Assert.Null(Arms.States.Find(new ArmGroup(site)));

        // Đọc lại từ nơi lưu cũng không còn (như khoá ngoại CASCADE ở CSDL)
        await _demo.AlarmCatalogs.Arms.ReloadAsync(default);
        Assert.Null(Arms.States.Find(new ArmGroup(site)));
        Assert.Equal(ArmState.Unknown, Arms.States.Of(new ArmGroup(site)));
    }

    [Fact]
    public async Task Without_a_store_every_site_is_unknown_and_never_disarmed()
    {
        await using var alarms = new AlarmCatalogs(null, null, new DevicePointDirectory(_demo.DeviceCatalog, () => true),
            new RuleCameraDirectory(_demo.CameraCatalog), (_, _) => { }, new RecordingErrorReporter(), TimeProvider.System);
        var arms = new ArmControl(alarms.Arms);

        Assert.True(arms.IsLoaded);
        Assert.All(_demo.Services.Devices.GetSites(), s => Assert.Equal(ArmState.Unknown, arms.States.Of(new ArmGroup(s.Id))));
        Assert.Equal(ArmState.Unknown, arms.States.Of(new ArmGroup(null)));
    }
}
