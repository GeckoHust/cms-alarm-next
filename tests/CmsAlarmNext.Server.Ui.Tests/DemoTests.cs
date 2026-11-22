using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DemoTests
{
    [Fact]
    public async Task Demo_account_signs_in_and_is_audited()
    {
        var audit = new DemoAuditFeed(TimeProvider.System);
        var before = audit.GetSince(0).Count;
        var auth = new DemoAdminAuthService(audit);

        var ok = await auth.AuthenticateAsync(DemoAdminAuthService.DemoLogin, DemoAdminAuthService.DemoPassword, CancellationToken.None);
        var wrong = await auth.AuthenticateAsync(DemoAdminAuthService.DemoLogin, "wrong", CancellationToken.None);

        Assert.Equal(AuthOutcome.Succeeded, ok.Outcome);
        Assert.NotNull(ok.User);
        Assert.True(ok.User.Permissions.IsAdministrator);   // tài khoản mẫu toàn quyền: mọi thao tác như trước DN-01
        Assert.Equal(AuthOutcome.InvalidCredentials, wrong.Outcome);
        Assert.Equal(before + 2, audit.GetSince(0).Count);
    }

    [Fact]
    public async Task Demo_account_cannot_change_password()
    {
        var auth = new DemoAdminAuthService(new DemoAuditFeed(TimeProvider.System));

        var result = await auth.ChangePasswordAsync(DemoAdminAuthService.DemoLogin, DemoAdminAuthService.DemoPassword, "New-pass-2026",
            CancellationToken.None);

        Assert.Equal(PasswordChangeOutcome.NotSupported, result.Outcome);
    }

    [Fact]
    public void Demo_status_is_consistent()
    {
        var source = new DemoServerStatusSource(TimeProvider.System);

        for (var i = 0; i < 50; i++)
        {
            var s = source.GetSnapshot();
            Assert.Equal(Enum.GetValues<ServerRole>().Length, s.Roles.Count);
            Assert.Equal(s.Devices.Total, s.Devices.Connected + s.Devices.Disconnected + s.Devices.Disabled);
            Assert.InRange(s.Resources.CpuPercent, 0, 100);
            Assert.InRange(s.Resources.MemoryPercent, 0, 100);
            Assert.InRange(s.Alarms.AreasArmed, 0, s.Alarms.AreasTotal);
        }
    }

    [Fact]
    public void Demo_environment_is_marked_as_demo_and_reports_errors_into_the_log()
    {
        using var temp = new TempDirectory();
        using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
        var last = demo.Services.Logs.GetSince(0)[^1].Sequence;

        demo.Errors.Report("Thử báo lỗi", new IOException("đĩa đầy"));

        Assert.True(demo.Services.IsDemo);
        Assert.Null(demo.Services.Logs.LogDirectory);
        var reported = Assert.Single(demo.Services.Logs.GetSince(last));
        Assert.Equal(UiLogLevel.Warning, reported.Level);
        Assert.Contains("đĩa đầy", reported.Message, StringComparison.Ordinal);
    }
}
