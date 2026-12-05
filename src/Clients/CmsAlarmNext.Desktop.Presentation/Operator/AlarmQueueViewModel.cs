using System.Collections.ObjectModel;
using CmsAlarmNext.Client.Sdk.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>Một vụ trong hàng đợi.</summary>
public sealed class IncidentItemViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public IncidentItemViewModel(IncidentDto incident, string siteName, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(incident);
        ArgumentNullException.ThrowIfNull(localizer);
        Incident = incident;
        SiteName = siteName;
        _localizer = localizer;
    }

    public IncidentDto Incident { get; }

    public Guid Id => Incident.Id;

    public IncidentKind Kind => Incident.Kind;

    public int Priority => Incident.Priority;

    public string PriorityText => "P" + Incident.Priority.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsNew => Incident.State == IncidentState.New;

    public string SiteName { get; }

    public string SourceName => Incident.SourceName;

    public string TimeText => DisplayFormat.Time(Incident.RaisedAt);

    public string StateText => _localizer[Incident.State switch
    {
        IncidentState.New => "Incident_State_New",
        IncidentState.Acknowledged => "Incident_State_Acknowledged",
        _ => "Incident_State_Closed",
    }];

    public string KindText => _localizer[Incident.Kind == IncidentKind.Alarm ? "Incident_Kind_Alarm" : "Incident_Kind_Fault"];

    public string EventText => DisplayFormat.Event(Incident.EventCode, _localizer);

    public string? OwnerText => Incident.Owner is null ? null : DisplayFormat.Format(_localizer, "Incident_OwnerFormat", Incident.Owner.DisplayName);

    public bool HasOwner => Incident.Owner is not null;

    /// <summary>"×3" khi sự kiện lặp gộp vào cùng vụ.</summary>
    public string? OccurrencesText => Incident.Occurrences > 1
        ? "×" + Incident.Occurrences.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : null;

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(OwnerText));
    }
}

/// <summary>
/// Hàng đợi bên phải: hai tab Báo động / Sự cố, sắp ưu tiên giảm dần rồi vụ cũ trước (vụ chờ lâu nhất lên trên trong cùng ưu tiên).
/// </summary>
public sealed partial class AlarmQueueViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private IReadOnlyList<IncidentItemViewModel> _alarms = [];
    private IReadOnlyList<IncidentItemViewModel> _faults = [];

    public AlarmQueueViewModel(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
    }

    /// <summary>Vụ của tab đang chọn.</summary>
    public ObservableCollection<IncidentItemViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAlarmTab))]
    public partial bool ShowFaults { get; set; }

    /// <summary>Hai chiều cho nút tab "Báo động".</summary>
    public bool IsAlarmTab
    {
        get => !ShowFaults;
        set => ShowFaults = !value;
    }

    [ObservableProperty]
    public partial IncidentItemViewModel? Selected { get; set; }

    /// <summary>
    /// Vùng Hàng đợi đang mở; false = thu gọn thành dải hẹp (vẫn hiện số báo động / sự cố). Mặc định mở, không lưu giữa các lần
    /// đăng nhập; báo động mới không tự mở lại (TB-15 Q2, Q3).
    /// </summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    public int AlarmCount => _alarms.Count;

    public int FaultCount => _faults.Count;

    public int NewAlarmCount => _alarms.Count(a => a.IsNew);

    public string AlarmTabText => $"{_localizer["Queue_Alarms"]} ({AlarmCount})";

    public string FaultTabText => $"{_localizer["Queue_Faults"]} ({FaultCount})";

    public bool IsEmpty => Items.Count == 0;

    public IEnumerable<IncidentItemViewModel> All => _alarms.Concat(_faults);

    public void Load(IEnumerable<IncidentItemViewModel> incidents)
    {
        ArgumentNullException.ThrowIfNull(incidents);
        var ordered = incidents
            .OrderByDescending(i => i.Priority)
            .ThenBy(i => i.Incident.RaisedAt)
            .ThenBy(i => i.Id)
            .ToList();
        _alarms = ordered.Where(i => i.Kind == IncidentKind.Alarm).ToList();
        _faults = ordered.Where(i => i.Kind == IncidentKind.Fault).ToList();
        OnPropertyChanged(nameof(AlarmCount));
        OnPropertyChanged(nameof(FaultCount));
        OnPropertyChanged(nameof(NewAlarmCount));
        RefreshTabTexts();
        Fill();
    }

    /// <summary>Chọn vụ theo id, tự chuyển tab chứa vụ.</summary>
    public void Select(Guid id)
    {
        var target = All.FirstOrDefault(i => i.Id == id);
        if (target is null)
        {
            return;
        }

        ShowFaults = target.Kind == IncidentKind.Fault;
        Selected = target;
    }

    /// <summary>Nút » ở đầu vùng / bấm dải thu gọn.</summary>
    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    internal void RefreshTexts()
    {
        foreach (var item in All)
        {
            item.RefreshTexts();
        }

        RefreshTabTexts();
    }

    partial void OnShowFaultsChanged(bool value) => Fill();

    private void RefreshTabTexts()
    {
        OnPropertyChanged(nameof(AlarmTabText));
        OnPropertyChanged(nameof(FaultTabText));
    }

    private void Fill()
    {
        var selected = Selected;
        Items.Clear();
        foreach (var item in ShowFaults ? _faults : _alarms)
        {
            Items.Add(item);
        }

        Selected = selected is not null && Items.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(IsEmpty));
    }
}
