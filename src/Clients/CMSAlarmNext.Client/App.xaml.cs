using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Modules.Home;
using CMSAlarmNext.Client.Services;
using CMSAlarmNext.Client.Services.Mock;
using CMSAlarmNext.Client.Services.Settings;
using CMSAlarmNext.Client.Services.Logging;
using CMSAlarmNext.Client.Shell;
namespace CMSAlarmNext.Client;
public partial class App : Application
{
    private ServiceProvider? _provider;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var root = FindRepository();
        var directory = Path.Combine(root, ".run", "client-v2");
        _provider = CreateProvider(directory);
        DispatcherUnhandledException += (_, args) => _provider.GetRequiredService<IClientLog>().Error("Lỗi giao diện Client V2", args.Exception);
        var window = new MainWindow(_provider.GetRequiredService<ClientViewModel>());
        MainWindow = window; window.Show();
    }
    public static ServiceProvider CreateProvider(string directory, TimeProvider? clock = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(clock ?? TimeProvider.System);
        services.AddSingleton<IText, TextService>();
        services.AddSingleton<ITheme, ThemeService>();
        services.AddSingleton<IClientLog>(_ => new FileClientLog(directory));
        services.AddSingleton<IPreferences>(_ => new JsonPreferences(Path.Combine(directory, "preferences"), message =>
        {
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "client-v2.log"), DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine);
        }));
        services.AddSingleton(sp => new MockBackend(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IMockBackend>(sp => sp.GetRequiredService<MockBackend>());
        // Vụ báo động dùng chung trạng thái với Dashboard (MockBackend.World).
        services.AddSingleton(sp => new MockAlarmService(sp.GetRequiredService<MockBackend>().World));
        services.AddSingleton<IAlarmService>(sp => sp.GetRequiredService<MockAlarmService>());
        services.AddSingleton<IAlarmSimulator>(sp => sp.GetRequiredService<MockAlarmService>());
        services.AddSingleton<CMSAlarmNext.Client.Presentation.Modules.Cameras.ICameraCatalog, MockCameraCatalog>();
        services.AddSingleton<CMSAlarmNext.Client.Presentation.Modules.Cameras.ICameraViewStore>(_ => new JsonCameraViewStore(Path.Combine(directory, "camera-views")));
        services.AddSingleton<MockMonitoringService>();
        services.AddSingleton<IMonitoringService>(sp => sp.GetRequiredService<MockMonitoringService>());
        services.AddSingleton<IArmService>(sp => sp.GetRequiredService<MockMonitoringService>());
        services.AddSingleton<IMonitoringSimulator>(sp => sp.GetRequiredService<MockMonitoringService>());
        services.AddSingleton<IArmConfirmation, ArmConfirmationService>();
        services.AddTransient<ClientViewModel>();
        return services.BuildServiceProvider();
    }
    private static string FindRepository()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "CmsAlarmNext.sln"))) return folder.FullName;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "ClientV2");
    }
    protected override void OnExit(ExitEventArgs e) { _provider?.Dispose(); base.OnExit(e); }
}
