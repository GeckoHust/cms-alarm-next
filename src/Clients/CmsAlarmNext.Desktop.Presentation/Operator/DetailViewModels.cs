using CmsAlarmNext.Client.Sdk.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>Chi tiết vụ đang chọn (tab "Vụ" ở giữa). Thao tác Nhận / Trả / Đóng ở TB-06.</summary>
public sealed class IncidentDetailViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public IncidentDetailViewModel(IncidentItemViewModel item, IReadOnlyList<EventLineViewModel> timeline, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(localizer);
        Item = item;
        Timeline = timeline;
        _localizer = localizer;
    }

    public IncidentItemViewModel Item { get; }

    /// <summary>Sự kiện của vụ, cũ trước.</summary>
    public IReadOnlyList<EventLineViewModel> Timeline { get; }

    public string RaisedAtText => DisplayFormat.DateTime(Item.Incident.RaisedAt, _localizer);

    public string LastEventText => DisplayFormat.DateTime(Item.Incident.LastEventAt, _localizer);

    public string OccurrencesText => Item.Incident.Occurrences.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string StateLine => Item.Incident.Owner is null
        ? Item.StateText
        : $"{Item.StateText} — {Item.Incident.Owner.DisplayName}"
          + (Item.Incident.AcknowledgedAt is { } at ? $" ({DisplayFormat.Time(at)})" : string.Empty);

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(RaisedAtText));
        OnPropertyChanged(nameof(LastEventText));
        OnPropertyChanged(nameof(StateLine));
    }
}

/// <summary>Một thiết bị trong chi tiết site.</summary>
public sealed class DeviceItemViewModel(DeviceStatusDto device, ILocalizer localizer) : ObservableObject
{
    public DeviceStatusDto Device { get; } = device ?? throw new ArgumentNullException(nameof(device));

    public string Name => Device.Name;

    public string Model => Device.Model;

    public string Address => Device.Address;

    public LinkHealth Link => Device.Link;

    public string LinkText => DisplayFormat.Link(Device.Link, localizer);

    internal void RefreshTexts() => OnPropertyChanged(nameof(LinkText));
}

/// <summary>Chi tiết site đang chọn (tab "Site" ở giữa). ARM / DISARM ở TB-08.</summary>
public sealed class SiteDetailViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public SiteDetailViewModel(
        SiteItemViewModel site,
        IReadOnlyList<DeviceItemViewModel> devices,
        IReadOnlyList<EventLineViewModel> recentEvents,
        ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(recentEvents);
        ArgumentNullException.ThrowIfNull(localizer);
        Site = site;
        Devices = devices;
        RecentEvents = recentEvents;
        _localizer = localizer;
    }

    public SiteItemViewModel Site { get; }

    public IReadOnlyList<DeviceItemViewModel> Devices { get; }

    public bool HasNoDevices => Devices.Count == 0;

    /// <summary>Sự kiện gần đây của site, mới trước.</summary>
    public IReadOnlyList<EventLineViewModel> RecentEvents { get; }

    /// <summary>"ARM lúc 21:05:10 bởi trucban1"; null khi Server không cho biết.</summary>
    public string? ArmChangedText => Site.Status is { ArmChangedAt: { } at } status
        ? DisplayFormat.Format(_localizer, "Site_ArmChanged", Site.ArmText, DisplayFormat.DateTime(at, _localizer), status.ArmChangedBy ?? "—")
        : null;

    internal void RefreshTexts()
    {
        foreach (var device in Devices)
        {
            device.RefreshTexts();
        }

        OnPropertyChanged(nameof(ArmChangedText));
    }
}
