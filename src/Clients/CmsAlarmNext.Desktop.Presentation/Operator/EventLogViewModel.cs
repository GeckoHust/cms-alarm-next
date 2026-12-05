using System.Collections.ObjectModel;
using CmsAlarmNext.Client.Sdk.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>Mức hiển thị của một dòng sự kiện (chọn màu ở View).</summary>
public enum EventSeverity
{
    Info,
    Alarm,
    Fault,
    Normal,
}

/// <summary>Một dòng nhật ký sự kiện.</summary>
public sealed class EventLineViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public EventLineViewModel(EventDto entry, string siteName, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        Event = entry;
        SiteName = siteName;
        _localizer = localizer;
    }

    public EventDto Event { get; }

    public string SiteName { get; }

    public string SourceName => Event.SourceName;

    public string TimeText => DisplayFormat.Time(Event.At);

    public string DateTimeText => DisplayFormat.DateTime(Event.At, _localizer);

    public string EventText => DisplayFormat.Event(Event.Code, _localizer);

    public string? ActorText => Event.Actor is null ? null : DisplayFormat.Format(_localizer, "Event_ByFormat", Event.Actor);

    public EventSeverity Severity => Event.Code switch
    {
        EventCodes.Alarm or EventCodes.Tamper => EventSeverity.Alarm,
        EventCodes.LinkLost => EventSeverity.Fault,
        EventCodes.Restore or EventCodes.LinkRestored => EventSeverity.Normal,
        _ => EventSeverity.Info,
    };

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(DateTimeText));
        OnPropertyChanged(nameof(EventText));
        OnPropertyChanged(nameof(ActorText));
    }
}

/// <summary>Nhật ký sự kiện dưới cùng: mới nhất trên đầu; thu gọn được.</summary>
public sealed partial class EventLogViewModel : ObservableObject
{
    /// <summary>Số dòng giữ trên màn hình (realtime ở TB-07 dùng vòng cùng cỡ).</summary>
    public const int Capacity = 500;

    public ObservableCollection<EventLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    public void Load(IEnumerable<EventLineViewModel> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Lines.Clear();
        foreach (var line in lines.OrderByDescending(l => l.Event.At).ThenByDescending(l => l.Event.Id).Take(Capacity))
        {
            Lines.Add(line);
        }
    }

    internal void RefreshTexts()
    {
        foreach (var line in Lines)
        {
            line.RefreshTexts();
        }
    }
}
