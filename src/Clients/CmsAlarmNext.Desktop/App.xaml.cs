using System.IO;
using System.Net.Http;
using System.Windows;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Fake;
using CmsAlarmNext.Desktop.Maps;
using CmsAlarmNext.Desktop.Presentation;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Dashboard;
using CmsAlarmNext.Desktop.Presentation.Operator;
using CmsAlarmNext.Desktop.Presentation.Operator.Maps;
using CmsAlarmNext.Desktop.Presentation.Settings;
using CmsAlarmNext.Desktop.Services;
using CmsAlarmNext.Desktop.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CmsAlarmNext.Desktop;

public partial class App : Application
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);
    private static readonly Uri DefaultServerAddress = new("http://localhost:5080/");

    private readonly CancellationTokenSource _stopping = new();
    private IHost? _host;
    private ILogger<App>? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var fakeRequested = false;
            _host = BuildHost(e.Args, requested => fakeRequested = requested);
            _logger = _host.Services.GetRequiredService<ILogger<App>>();
            _host.Services.GetRequiredService<GlobalExceptionHandler>().Register(this);
            await _host.StartAsync(_stopping.Token);

            var options = _host.Services.GetRequiredService<ClientOptions>();
            var environment = _host.Services.GetRequiredService<IHostEnvironment>();
            _logger.LogInformation(
                "Khởi động Desktop {Version}, môi trường {Environment}, UseFakeApi={UseFakeApi}",
                typeof(App).Assembly.GetName().Version, environment.EnvironmentName, options.UseFakeApi);
            if (fakeRequested && !options.UseFakeApi)
            {
                // Chặn lớp hai: cờ dữ liệu giả lọt vào cấu hình máy thật thì bỏ qua (fail-closed), không chạy giả.
                _logger.LogWarning("Client:UseFakeApi=true bị bỏ qua vì môi trường {Environment} không phải Development", environment.EnvironmentName);
            }
            else if (options.UseFakeApi)
            {
                _logger.LogWarning("Đang chạy với dữ liệu GIẢ (Client.Sdk.Fake) — không dùng để trực ban thật");
            }

            // Ngôn ngữ và bộ nền đã nhớ phải áp trước khi tạo cửa sổ: chữ đầu tiên đã đúng, không nháy nền xám rồi mới sang Navy.
            var preferences = _host.Services.GetRequiredService<IPreferences>().Current;
            var localizer = _host.Services.GetRequiredService<ILocalizer>();
            localizer.SetLanguage(preferences.Language);
            _host.Services.GetRequiredService<IThemeService>().Apply(
                BackgroundThemes.Find(preferences.BackgroundTheme) ?? BackgroundThemes.Default);

            // Binding chữ hiển thị: {Binding [Khoa], Source={StaticResource Loc}} — phải có trước khi tạo cửa sổ.
            Resources["Loc"] = localizer;

            var window = _host.Services.GetRequiredService<MainWindow>();
            MainWindow = window;
            window.Show();

            _ = MonitorServerAsync(_host.Services.GetRequiredService<ServerStatusViewModel>());
        }
        catch (Exception ex)
        {
            // Chưa có localizer chắc chắn → thông báo song ngữ cố định.
            _logger?.LogCritical(ex, "Khởi động Desktop thất bại");
            MessageBox.Show(
                "Không khởi động được ứng dụng / Application failed to start:\n" + ex.Message,
                "CMS Alarm Next",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stopping.Cancel();
        _logger?.LogInformation("Đóng Desktop, mã thoát {ExitCode}", e.ApplicationExitCode);
        if (_host is { } host)
        {
            try
            {
                // Dừng host trên luồng nền, chờ có giới hạn — không chặn luồng UI vô hạn khi tắt app.
                if (!Task.Run(() => host.StopAsync(StopTimeout)).Wait(StopTimeout + TimeSpan.FromSeconds(1)))
                {
                    _logger?.LogWarning("Dừng host quá {Timeout} giây, đóng luôn", StopTimeout.TotalSeconds);
                }
            }
            catch (AggregateException ex)
            {
                _logger?.LogError(ex, "Lỗi khi dừng host");
            }

            host.Dispose();
        }

        _stopping.Dispose();
        base.OnExit(e);
    }

    private static IHost BuildHost(string[] args, Action<bool> reportFakeRequested) =>
        Host.CreateDefaultBuilder(args)
            .UseContentRoot(AppContext.BaseDirectory)
            .ConfigureLogging((context, logging) =>
            {
                logging.ClearProviders();
                var directory = context.Configuration["Logging:Directory"]
                    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "logs");
                logging.AddProvider(new FileLoggerProvider(directory, LogLevel.Information));
            })
            .ConfigureServices((context, services) =>
            {
                services.Configure<ConsoleLifetimeOptions>(o => o.SuppressStatusMessages = true);

                // Dữ liệu giả chỉ bật khi CẢ HAI: môi trường Development VÀ Client:UseFakeApi=true.
                var fakeRequested = context.Configuration.GetValue<bool>("Client:UseFakeApi");
                reportFakeRequested(fakeRequested);
                var options = new ClientOptions { UseFakeApi = fakeRequested && context.HostingEnvironment.IsDevelopment() };
                services.AddSingleton(options);
                services.AddSingleton(TimeProvider.System);
                services.AddSingleton<ILocalizer, ResxLocalizer>();
                services.AddSingleton<GlobalExceptionHandler>();

                services.AddSingleton<IPreferences>(sp =>
                {
                    var logger = sp.GetRequiredService<ILogger<JsonPreferencesStore>>();
                    var path = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMSAlarmNext", "desktop.json");
                    return new JsonPreferencesStore(path, (message, ex) => logger.LogWarning(ex, "{Message} ({Path})", message, path));
                });
                services.AddSingleton(sp => new ServerEndpoint(ResolveServerAddress(
                    sp.GetRequiredService<IPreferences>().Current.ServerAddress,
                    context.Configuration["Server:BaseUrl"])));

                if (options.UseFakeApi)
                {
                    services.AddSingleton<IAuthenticationService, FakeAuthenticationService>();
                    services.AddSingleton<IMonitorFeed, SampleMonitorFeed>();
                    // Nền GIS mẫu: Map Server của máy dev (chỉ đọc ô); trống trong cấu hình ⇒ mặc định cổng 15020
                    var mapServerUrl = context.Configuration["Client:MapServerUrl"] is { Length: > 0 } configured ? configured : "http://localhost:15020";
                    services.AddSingleton<IMapApi>(sp => new SampleMapApi(sp.GetRequiredService<TimeProvider>(), tileBaseUrl: mapServerUrl));
                    services.AddSingleton<IServerHealthProbe, FakeServerHealthProbe>();
                }
                else
                {
                    services.AddSingleton<IAuthenticationService, UnavailableAuthenticationService>();
                    services.AddSingleton<IMonitorFeed, UnsupportedMonitorFeed>();
                    services.AddSingleton<IMapApi, UnsupportedMapApi>();
                    services.AddSingleton<IServerHealthProbe, ServerHealthProbe>();
                }

                services.AddSingleton(_ => new HttpClient { Timeout = TimeSpan.FromSeconds(3) });
                services.AddSingleton<ServerHealthClient>();

                services.AddSingleton<IThemeService, ThemeService>();
                services.AddSingleton<ISettingsDialog, SettingsDialog>();
                services.AddSingleton<IMapTileCache, GeoTileCache>();
                // Bản đồ GIS (VMC-2): tìm địa điểm Nominatim, thử Map Server — HttpClient riêng (client chung chỉ chờ 3 s cho kiểm Server)
                services.AddSingleton<IPlaceSearch>(sp => new NominatimPlaceSearch(
                    new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, sp.GetRequiredService<TimeProvider>(),
                    typeof(App).Assembly.GetName().Version?.ToString(3) ?? "1.0"));
                services.AddSingleton<IMapServerProbe>(_ => new MapServerProbe(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }));
                services.AddSingleton<IOfflineMapDialog, OfflineMapDialog>();
                services.AddSingleton<IConfirmDialog, ConfirmDialog>();
                services.AddSingleton<IDashboardWindowService, DashboardWindowService>();
                services.AddSingleton<ServerStatusViewModel>();
                services.AddSingleton<Func<UserSession, ObservableObject>>(sp => session => new OperatorViewModel(
                    sp.GetRequiredService<IMonitorFeed>(),
                    sp.GetRequiredService<ILocalizer>(),
                    session,
                    new OperatorMapViewModel(
                        sp.GetRequiredService<IMapApi>(),
                        sp.GetRequiredService<IPreferences>(),
                        sp.GetRequiredService<ILocalizer>(),
                        sp.GetRequiredService<TimeProvider>(),
                        sp.GetRequiredService<ILogger<OperatorMapViewModel>>(),
                        sp.GetRequiredService<IPlaceSearch>(),
                        sp.GetRequiredService<IOfflineMapDialog>(),
                        sp.GetRequiredService<IMapTileCache>(),
                        sp.GetRequiredService<IMapServerProbe>(),
                        sp.GetRequiredService<IConfirmDialog>()),
                    sp.GetRequiredService<ILogger<OperatorViewModel>>(),
                    sp.GetRequiredService<IDashboardWindowService>(),
                    sp.GetRequiredService<TimeProvider>()));
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

    /// <summary>Địa chỉ đã nhớ ở màn Đăng nhập &gt; <c>Server:BaseUrl</c> &gt; mặc định. Giá trị hỏng bị bỏ qua.</summary>
    private static Uri ResolveServerAddress(string? remembered, string? configured)
    {
        if (ServerEndpoint.TryParse(remembered, out var address) || ServerEndpoint.TryParse(configured, out address))
        {
            return address;
        }

        return DefaultServerAddress;
    }

    private async Task MonitorServerAsync(ServerStatusViewModel status)
    {
        try
        {
            await status.RunAsync(_stopping.Token);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            // Đóng app.
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Theo dõi trạng thái Server dừng vì lỗi");
        }
    }
}
