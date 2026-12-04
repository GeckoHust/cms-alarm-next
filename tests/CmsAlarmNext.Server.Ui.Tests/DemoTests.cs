using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DemoTests
{
    [Fact]
    public async Task Demo_account_signs_in_and_is_audited()
    {
        var audit = new DemoAuditFeed(TimeProvider.System);
        using var logs = new DemoLogFeed(TimeProvider.System, startBackground: false);
        var before = audit.GetSince(0).Count;
        var auth = DemoIdentity.Create(audit, logs, TimeProvider.System).Auth;

        var ok = await auth.AuthenticateAsync(DemoIdentity.DemoLogin, DemoIdentity.DemoPassword, CancellationToken.None);
        var wrong = await auth.AuthenticateAsync(DemoIdentity.DemoLogin, "wrong", CancellationToken.None);

        Assert.Equal(AuthOutcome.Succeeded, ok.Outcome);
        Assert.NotNull(ok.User);
        Assert.True(ok.User.Permissions.IsAdministrator);   // tài khoản mẫu có vai trò Quản trị: mọi thao tác như trước DN-01
        Assert.Equal(AuthOutcome.InvalidCredentials, wrong.Outcome);
        Assert.Equal(before + 2, audit.GetSince(0).Count);
    }

    [Fact]
    public async Task Demo_account_password_change_lives_in_memory()
    {
        // DN-02: bản mẫu dùng lõi đăng nhập thật trên kho bộ nhớ ⇒ đổi được mật khẩu (mất khi thoát)
        using var logs = new DemoLogFeed(TimeProvider.System, startBackground: false);
        var auth = DemoIdentity.Create(new DemoAuditFeed(TimeProvider.System), logs, TimeProvider.System).Auth;

        var result = await auth.ChangePasswordAsync(DemoIdentity.DemoLogin, DemoIdentity.DemoPassword, "New-pass-2026", CancellationToken.None);
        var login = await auth.AuthenticateAsync(DemoIdentity.DemoLogin, "New-pass-2026", CancellationToken.None);
        var old = await auth.AuthenticateAsync(DemoIdentity.DemoLogin, DemoIdentity.DemoPassword, CancellationToken.None);

        Assert.Equal(PasswordChangeOutcome.Succeeded, result.Outcome);
        Assert.Equal(AuthOutcome.Succeeded, login.Outcome);
        Assert.Equal(AuthOutcome.InvalidCredentials, old.Outcome);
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
            Assert.InRange(s.Resources.CpuPercent!.Value, 0, 100);
            Assert.InRange(s.Resources.MemoryPercent!.Value, 0, 100);
            Assert.InRange(s.Alarms.AreasArmed, 0, s.Alarms.AreasTotal);
            Assert.NotNull(s.Troubles);
            Assert.NotNull(s.Clients);
        }
    }

    [Fact]
    public void Database_mode_status_has_no_sample_numbers()
    {
        // Soát giao diện 2026-12-04: chạy với CSDL không được hiện sự cố / máy trạm / host mẫu như số thật
        var source = new DemoServerStatusSource(TimeProvider.System, deviceGateway: () => HealthState.Off, sample: false);

        var first = source.GetSnapshot();
        var second = source.GetSnapshot();

        Assert.Null(first.Troubles);
        Assert.Null(first.Clients);
        Assert.Equal(string.Empty, first.Host.ListenAddress);
        Assert.Equal(HealthState.Off, first.Roles.Single(r => r.Role == ServerRole.DeviceGateway).State);
        Assert.Equal(HealthState.Off, first.Roles.Single(r => r.Role == ServerRole.ClientGateway).State);
        Assert.Equal(HealthState.Unknown, first.Roles.Single(r => r.Role == ServerRole.EventAlarm).State);
        Assert.Null(first.Resources.CpuPercent);   // CPU cần hai lần đọc
        Assert.InRange(second.Resources.CpuPercent ?? 0, 0, 100);
        Assert.InRange(first.Resources.MemoryPercent ?? -1, 0, 100);   // RAM thật của máy
        Assert.True(first.Machine.MemoryBytes > 0);
        Assert.Equal(SystemMetrics.IpAddress() ?? string.Empty, first.Machine.IpAddress);   // IP thật, không viết cứng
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
