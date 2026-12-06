using System.ComponentModel;
using System.Runtime.CompilerServices;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

/// <summary>Localizer giả: chữ = "[ngôn ngữ] khoá", đổi ngôn ngữ phát Item[].</summary>
internal sealed class FakeLocalizer : ILocalizer
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language { get; private set; } = Languages.Vietnamese;

    public string this[string key] => $"[{Language}] {key}";

    public int SubscriberCount => PropertyChanged?.GetInvocationList().Length ?? 0;

    public void SetLanguage(string language)
    {
        Language = language;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
    }
}

/// <summary>Dịch vụ đăng nhập giả; giữ kết quả bằng TaskCompletionSource để kiểm trạng thái đang gửi.</summary>
internal sealed class FakeAuthentication : IAuthenticationService
{
    public TaskCompletionSource<LoginResult> NextResult { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<(string UserName, string Password)> Calls { get; } = [];

    public int LogoutCount { get; private set; }

    public Task<LoginResult> LoginAsync(string userName, string password, CancellationToken cancellationToken)
    {
        Calls.Add((userName, password));
        return NextResult.Task;
    }

    public Task LogoutAsync(CancellationToken cancellationToken)
    {
        LogoutCount++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeHealthProbe : IServerHealthProbe
{
    public Queue<bool> Results { get; } = new();

    public Task<bool> IsLiveAsync(CancellationToken cancellationToken) => Task.FromResult(Results.Dequeue());
}

/// <summary>Tuỳ chọn trong bộ nhớ; đếm số lần lưu.</summary>
internal sealed class FakePreferences : IPreferences
{
    public event EventHandler? Changed;

    public ClientPreferences Current { get; private set; } = ClientPreferences.Default;

    public int SaveCount { get; private set; }

    public void Update(Func<ClientPreferences, ClientPreferences> change)
    {
        var next = change(Current);
        if (next != Current)
        {
            Current = next;
            SaveCount++;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>Áp bộ nền giả: ghi lại từng lần áp.</summary>
internal sealed class FakeThemeService : IThemeService
{
    public BackgroundTheme Current { get; private set; } = BackgroundThemes.Default;

    public List<BackgroundTheme> Applied { get; } = [];

    public void Apply(BackgroundTheme theme)
    {
        Current = theme;
        Applied.Add(theme);
    }
}

/// <summary>Hộp Cài đặt giả: chạy thao tác cho trước trên ViewModel (thay người dùng), trả kết quả như cửa sổ thật.</summary>
internal sealed class FakeSettingsDialog(Func<SettingsViewModel, bool> interact) : ISettingsDialog
{
    public List<SettingsViewModel> Shown { get; } = [];

    public bool Show(SettingsViewModel settings)
    {
        Shown.Add(settings);
        return interact(settings);
    }
}

/// <summary>Nguồn trực ban trả ngay ảnh chụp cho trước, hoặc ném lỗi cho trước.</summary>
internal sealed class StaticMonitorFeed(Func<MonitorSnapshot> next) : IMonitorFeed
{
    public static readonly DateTimeOffset Now = new(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);

    public StaticMonitorFeed()
        : this(() => SampleWorld.Create(Now))
    {
    }

    public int Calls { get; private set; }

    public static StaticMonitorFeed Throwing(Exception exception) => new(() => throw exception);

    public Task<MonitorSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        Calls++;
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(next());
    }
}

/// <summary>Trang chính giả cho test shell: ghi nhận nạp dữ liệu và huỷ.</summary>
internal sealed class TestPage(UserSession session) : ObservableObject, IPageLoad, IDisposable
{
    public UserSession Session { get; } = session;

    public int LoadCount { get; private set; }

    public bool Disposed { get; private set; }

    public Task LoadAsync(CancellationToken cancellationToken)
    {
        LoadCount++;
        return Task.CompletedTask;
    }

    public void Dispose() => Disposed = true;
}

/// <summary>Đường dẫn nguồn trong repo (tính lúc biên dịch — không phụ thuộc thư mục build / <c>--artifacts-path</c>).</summary>
internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string FindRoot([CallerFilePath] string thisFile = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(thisFile)!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CmsAlarmNext.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Không tìm thấy thư mục gốc repo (CmsAlarmNext.sln)");
    }
}
