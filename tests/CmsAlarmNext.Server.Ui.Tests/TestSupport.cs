using System.Runtime.ExceptionServices;
using CmsAlarmNext.Server.Ui.Data;

// UiText giữ ngôn ngữ dạng tĩnh → các test đổi ngôn ngữ không được chạy song song
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CmsAlarmNext.Server.Ui.Tests;

/// <summary>Chạy đoạn mã trên luồng STA (WinForms yêu cầu) và ném lại lỗi nếu có.</summary>
internal static class Sta
{
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}

/// <summary>Thư mục tạm riêng cho mỗi test, tự xoá.</summary>
internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cmsnext-ui-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Tệp còn bị giữ: để hệ điều hành dọn thư mục tạm
        }
    }
}

internal sealed class RecordingErrorReporter : IUiErrorReporter
{
    public List<(string Context, Exception Exception)> Reports { get; } = [];

    public void Report(string context, Exception exception) => Reports.Add((context, exception));
}

internal sealed class FakeAuthService : IAdminAuthService
{
    public Func<string, string, AuthResult> Authenticate { get; set; } = (_, _) => AuthResult.Invalid();

    public Exception? ThrowOnAuthenticate { get; set; }

    public Exception? ThrowOnSignOut { get; set; }

    public List<(AdminUser User, SignOutReason Reason)> SignOuts { get; } = [];

    public Task<AuthResult> AuthenticateAsync(string login, string password, CancellationToken cancellationToken)
    {
        if (ThrowOnAuthenticate is not null)
        {
            return Task.FromException<AuthResult>(ThrowOnAuthenticate);
        }

        return Task.FromResult(Authenticate(login, password));
    }

    public Func<string, string, string, PasswordChangeResult> ChangePassword { get; set; } = (_, _, _) => PasswordChangeResult.InvalidCurrent();

    public Exception? ThrowOnChangePassword { get; set; }

    public Task<PasswordChangeResult> ChangePasswordAsync(string login, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        if (ThrowOnChangePassword is not null)
        {
            return Task.FromException<PasswordChangeResult>(ThrowOnChangePassword);
        }

        return Task.FromResult(ChangePassword(login, currentPassword, newPassword));
    }

    public void RecordSignOut(AdminUser user, SignOutReason reason)
    {
        SignOuts.Add((user, reason));
        if (ThrowOnSignOut is not null)
        {
            throw ThrowOnSignOut;
        }
    }
}
