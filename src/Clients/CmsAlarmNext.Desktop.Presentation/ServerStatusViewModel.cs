using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation;

public enum ServerState
{
    Unknown,
    Online,
    Offline,
}

/// <summary>
/// Trạng thái kết nối Server: hỏi định kỳ, chỉ báo "Mất kết nối" sau <see cref="FailuresBeforeOffline"/> lần lỗi liên tiếp
/// (một lần hụt không đổi trạng thái — quy tắc chung về tín hiệu "mất" thoáng qua).
/// </summary>
public sealed partial class ServerStatusViewModel : ObservableObject, IDisposable
{
    public const int FailuresBeforeOffline = 2;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly IServerHealthProbe _probe;
    private readonly ILocalizer _localizer;
    private readonly TimeProvider _time;
    private int _consecutiveFailures;

    public ServerStatusViewModel(IServerHealthProbe probe, ILocalizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _probe = probe;
        _localizer = localizer;
        _time = time;
        _localizer.PropertyChanged += OnLocalizerChanged;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial ServerState State { get; private set; }

    public string StatusText => _localizer[State switch
    {
        ServerState.Online => "Server_Status_Online",
        ServerState.Offline => "Server_Status_Offline",
        _ => "Server_Status_Unknown",
    }];

    /// <summary>Hỏi một lần và cập nhật trạng thái.</summary>
    public async Task CheckOnceAsync(CancellationToken cancellationToken)
    {
        if (await _probe.IsLiveAsync(cancellationToken).ConfigureAwait(true))
        {
            _consecutiveFailures = 0;
            State = ServerState.Online;
            return;
        }

        _consecutiveFailures++;
        if (_consecutiveFailures >= FailuresBeforeOffline)
        {
            State = ServerState.Offline;
        }
    }

    /// <summary>Hỏi định kỳ tới khi huỷ.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Interval, _time);
        do
        {
            await CheckOnceAsync(cancellationToken).ConfigureAwait(true);
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(true));
    }

    public void Dispose() => _localizer.PropertyChanged -= OnLocalizerChanged;

    private void OnLocalizerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        OnPropertyChanged(nameof(StatusText));
}
