using System.Collections.ObjectModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
using CommunityToolkit.Mvvm.Input;
namespace CMSAlarmNext.Client.Presentation.Modules.Monitoring;

public record DeviceRow(MonitoringDevice Value, IText Text)
{
    public string Name => Value.Name;
    public string Model => Value.Model;
    public string Link => Text["Mon" + Value.Link];
    public string LastSeen => Value.LastSeen.ToLocalTime().ToString("dd/MM HH:mm:ss");
}
public record StationAlarmRow(AlarmRecord Value, IText Text)
{
    public string Source => Value.Source;
    public string Priority => "P" + Value.Priority;
    public string State => Text[Value.State.ToString()];
    public string Raised => Value.RaisedAt.ToLocalTime().ToString("dd/MM HH:mm:ss");
}
public sealed class StationDetailViewModel : MonitoringViewModel
{
    private readonly IArmService _arm;
    private readonly DemoSession _authorization;
    private readonly IArmConfirmation? _confirmation;
    private readonly ICameraCatalog? _cameras;
    private readonly IMonitoringSimulator? _simulator;
    private bool _busy;
    private string _message = "";
    private ArmRequest? _unresolved;
    private StationState? _station;
    public Guid SiteId { get; }
    public StationRow? Summary => Stations.FirstOrDefault();
    public string Name => _station?.Name ?? Text["Monitoring"];
    public string Breadcrumb => Summary?.Region + " › " + Name;
    public string Address => string.Format(Text["MonDemoAddress"], Name);
    public string Link => Text["Mon" + (_station?.Link ?? LinkState.Unknown)];
    public string Arm => Text["Mon" + (_station?.Arm ?? ArmState.Unknown)];
    public string Signal => Summary is null ? Text["MonUnknown"] : Text[Summary?.Value.NewAlarms > 0 ? "MonSignalActive" : "MonSignalQuiet"];
    public string Processing => Summary is null ? Text["MonUnknown"] : string.Format(Text["MonProcessing"], Summary?.Value.NewAlarms ?? 0, Summary?.Value.AcknowledgedAlarms ?? 0);
    public bool ShowArm => _authorization.AllowedSites.Contains(SiteId) && _authorization.Capabilities.Contains("Monitoring") && _authorization.Capabilities.Contains("Arm") && _station is { SupportsArm: true };
    public bool Busy { get => _busy; private set { SetProperty(ref _busy, value); NotifyCommands(); } }
    public string Message => string.IsNullOrEmpty(_message) ? "" : Text[_message];
    public string ArmHint => Text[_unresolved is not null ? "MonArmUnknown" : _station?.Link is LinkState.Offline or LinkState.Unknown || _station?.Arm == ArmState.Unknown ? "MonArmUnavailable" : "MonArmHint"];
    public ObservableCollection<DeviceRow> Devices { get; } = [];
    public ObservableCollection<StationAlarmRow> Alarms { get; } = [];
    public ObservableCollection<CameraRow> Cameras { get; } = [];
    public IAsyncRelayCommand<string> ArmCommand { get; }
    // Lệnh ARM đã gửi nhưng đọc lại 3 lần vẫn không rõ kết quả (tham số: mã lệnh) — Notification Center ghi tin hệ thống.
    public event EventHandler<string>? ArmUnresolved;
    public IAsyncRelayCommand ReconcileCommand { get; }
    public IRelayCommand<StationAlarmRow> OpenAlarmCommand { get; }
    public IRelayCommand<CameraRow> OpenCameraCommand { get; }
    public IRelayCommand<string> SimulateCommand { get; }
    public StationDetailViewModel(Guid siteId, IMonitoringService monitoring, IArmService arm, DemoSession session, IText text,
        Action<string, string> navigate, IArmConfirmation? confirmation = null, IAlarmService? alarms = null, ICameraCatalog? cameras = null,
        IMonitoringSimulator? simulator = null, IClientLog? log = null)
        : base(monitoring, session with { AllowedSites = session.AllowedSites.Contains(siteId) ? new HashSet<Guid> { siteId } : new HashSet<Guid>() }, text, navigate, alarms, log)
    {
        SiteId = siteId; _authorization = session; _arm = arm; _confirmation = confirmation; _cameras = cameras; _simulator = simulator;
        ArmCommand = new AsyncRelayCommand<string>(SendAsync, CanSend);
        ReconcileCommand = new AsyncRelayCommand(ReconcileAsync, () => !Busy && _unresolved is not null && !Disposed && _authorization.AllowedSites.Contains(SiteId) && _authorization.Capabilities.Contains("Monitoring"));
        OpenAlarmCommand = new RelayCommand<StationAlarmRow>(a => { if (a is not null && a.Value.SiteId == SiteId && Session.Capabilities.Contains("Alarms")) Navigate("Alarms", "incident=" + a.Value.Id); });
        OpenCameraCommand = new RelayCommand<CameraRow>(c => { if (c is not null && c.Camera.SiteId == SiteId && Session.Capabilities.Contains("CameraViewer")) Navigate("CameraViewer", "camera=" + c.Camera.Id); });
        SimulateCommand = new RelayCommand<string>(mode => { if (_station is null || !_authorization.AllowedSites.Contains(SiteId) || !_authorization.Capabilities.Contains("Monitoring")) return; if (mode == "Offline") _simulator?.ToggleOffline(SiteId); else if (mode == "Other") _simulator?.ChangeArmByOther(SiteId); else { _simulator?.UnknownNext(SiteId); SetMessage("MonUnknownQueued"); } });
    }
    public override Task RefreshAsync()
    {
        Session = _authorization with { AllowedSites = _authorization.AllowedSites.Contains(SiteId) ? new HashSet<Guid> { SiteId } : new HashSet<Guid>() };
        return base.RefreshAsync();
    }
    protected override void Project()
    {
        base.Project();
        _station = Summary?.Value.Station;
        Devices.Clear(); Alarms.Clear(); Cameras.Clear();
        foreach (var d in Snapshot?.Devices.Where(d => d.SiteId == SiteId && Session.AllowedSites.Contains(d.SiteId)) ?? []) Devices.Add(new(d, Text));
        foreach (var a in Snapshot?.Alarms.Where(a => a.SiteId == SiteId && Session.AllowedSites.Contains(a.SiteId)).OrderByDescending(a => a.Priority).ThenByDescending(a => a.RaisedAt) ?? Enumerable.Empty<AlarmRecord>()) Alarms.Add(new(a, Text));
        if (Session.Capabilities.Contains("CameraViewer") && Session.AllowedSites.Contains(SiteId))
            foreach (var c in _cameras?.GetCameras().Where(c => c.SiteId == SiteId) ?? []) Cameras.Add(new(c, Text));
        NotifyStation();
    }
    private void NotifyStation()
    {
        foreach (var key in new[] { nameof(Summary), nameof(Name), nameof(Breadcrumb), nameof(Address), nameof(Link), nameof(Arm), nameof(Signal), nameof(Processing), nameof(ShowArm), nameof(ArmHint), nameof(Message) }) OnPropertyChanged(key);
        NotifyCommands();
    }
    protected override void OnStateChanged() => NotifyCommands();
    private void NotifyCommands() { ArmCommand?.NotifyCanExecuteChanged(); ReconcileCommand?.NotifyCanExecuteChanged(); OnPropertyChanged(nameof(ArmHint)); }
    private bool CanSend(string? target) => !Disposed && !Busy && _unresolved is null && _confirmation is not null && State == DataState.Current && ShowArm
        && _station is { Link: LinkState.Online or LinkState.Degraded, Arm: not ArmState.Unknown }
        && Enum.TryParse<ArmState>(target, out var arm) && arm is ArmState.Armed or ArmState.Disarmed && arm != _station.Arm;
    private void SetMessage(string key) { _message = key; OnPropertyChanged(nameof(Message)); }
    private async Task SendAsync(string? target)
    {
        if (!CanSend(target)) return;
        var station = _station!;
        var request = new ArmRequest(SiteId, Enum.Parse<ArmState>(target!), station.Version, Guid.NewGuid().ToString("N"));
        Busy = true;
        try
        {
            if (!await _confirmation!.ConfirmAsync(new(Name, station.Arm, request.Target), Lifetime.Token) || Disposed) return;
            if (!_authorization.AllowedSites.Contains(SiteId) || !_authorization.Capabilities.Contains("Monitoring") || !_authorization.Capabilities.Contains("Arm")) { SetMessage("NoPermission"); await RefreshAsync(); return; }
            SetMessage("MonSending");
            _unresolved = request;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            ArmResult result;
            try { result = await _arm.SetArmAsync(Session, request, timeout.Token); }
            catch (OperationCanceledException) when (!Lifetime.IsCancellationRequested) { result = new(CommandOutcome.Unknown, request.CorrelationId); }
            catch (Exception e) when (e is not OperationCanceledException) { Log?.Error("Gửi ARM mô phỏng trạm " + SiteId, e); result = new(CommandOutcome.Unknown, request.CorrelationId); }
            if (Disposed) return;
            if (result.Outcome == CommandOutcome.Unknown) await ReadBackAsync();
            else { _unresolved = null; if (result.Current is not null) _station = result.Current; SetMessage(result.Outcome == CommandOutcome.Succeeded ? "MonArmSucceeded" : result.ReasonKey ?? "MonArmRejected"); }
            await RefreshAsync();
        }
        catch (OperationCanceledException) when (Disposed || Lifetime.IsCancellationRequested) { }
        catch (Exception e) { Log?.Error("Xác nhận ARM mô phỏng trạm " + SiteId, e); SetMessage(_unresolved is null ? "Error" : "MonArmUnknown"); }
        finally { Busy = false; NotifyStation(); }
    }
    private async Task ReadBackAsync()
    {
        var pending = _unresolved;
        if (pending is null) return;
        SetMessage("MonReconciling");
        for (var i = 0; i < 3; i++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                if (!_authorization.AllowedSites.Contains(SiteId) || !_authorization.Capabilities.Contains("Monitoring")) { SetMessage("NoPermission"); return; }
                var state = await _arm.ReadStationAsync(Session, SiteId, timeout.Token);
                if (Disposed) return;
                if (state is not null) _station = state;
                if (state?.LastCommandId == pending.CorrelationId && state.Arm == pending.Target && state.Version > pending.Version)
                { _unresolved = null; SetMessage("MonArmSucceeded"); return; }
            }
            catch (OperationCanceledException) when (!Lifetime.IsCancellationRequested) { }
            catch (Exception e) when (e is not OperationCanceledException) { Log?.Error("Đối soát ARM mô phỏng trạm " + SiteId, e); }
            if (i < 2) await Task.Delay(150 * (i + 1), Lifetime.Token);
        }
        SetMessage("MonArmUnknown");
        ArmUnresolved?.Invoke(this, pending.CorrelationId);
    }
    private async Task ReconcileAsync()
    {
        if (_unresolved is null || Busy || Disposed) return;
        Busy = true;
        try { await ReadBackAsync(); await RefreshAsync(); }
        catch (OperationCanceledException) when (Disposed || Lifetime.IsCancellationRequested) { }
        finally { Busy = false; NotifyStation(); }
    }
}
