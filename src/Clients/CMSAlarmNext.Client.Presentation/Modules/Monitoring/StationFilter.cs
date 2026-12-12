using CommunityToolkit.Mvvm.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Modules.Monitoring;

public static class StationFilter
{
    public static bool Matches(StationSummary s, StationQuickFilter filter) => filter switch
    {
        StationQuickFilter.Alarm => s.OpenAlarms > 0,
        StationQuickFilter.Offline => s.Station.Link == LinkState.Offline,
        StationQuickFilter.Warning => s.Station.Link == LinkState.Degraded,
        StationQuickFilter.Armed => s.Station.Arm == ArmState.Armed,
        StationQuickFilter.Disarmed => s.Station.Arm == ArmState.Disarmed,
        StationQuickFilter.Unknown => s.Station.Link == LinkState.Unknown || s.Station.Arm == ArmState.Unknown,
        _ => true
    };
    public static StationSummary[] Apply(IEnumerable<StationSummary> source, IReadOnlySet<Guid> allowed, string search, int region, Guid? site, StationQuickFilter filter, bool byName)
        => source.Where(s => allowed.Contains(s.Station.Id) && (region == 0 || s.Station.Region == region) && (site is null || s.Station.Id == site)
                && s.Station.Name.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) && Matches(s, filter))
            .OrderBy(s => byName ? 0 : s.NewAlarms > 0 ? 0 : s.Station.Link == LinkState.Offline ? 1 : Matches(s, StationQuickFilter.Unknown) ? 2 : s.Station.Link == LinkState.Degraded ? 3 : 4)
            .ThenBy(s => s.Station.Name, StringComparer.Ordinal).ThenBy(s => s.Station.Id).ToArray();
}
public enum StationVisualState { Unknown, Armed, Disarmed, Alarm }
public sealed class StationRow(StationSummary value, IText text) : ObservableObject
{
    public StationSummary Value { get; private set; } = value;
    public IText Text { get; } = text;
    // Vụ đã nhận vẫn còn mở: màu ALARM chỉ hết khi không còn vụ chưa đóng.
    public StationVisualState VisualState => Value.OpenAlarms > 0 ? StationVisualState.Alarm : Value.Station.Arm switch
    {
        ArmState.Armed => StationVisualState.Armed,
        ArmState.Disarmed => StationVisualState.Disarmed,
        _ => StationVisualState.Unknown
    };
    public string StatusLabel => Text["MonVisual" + VisualState];
    public string StatusGlyph => VisualState switch { StationVisualState.Alarm => "⚠", StationVisualState.Armed => "◆", StationVisualState.Disarmed => "◇", _ => "?" };
    public string StatusDescription => $"{StatusLabel} · {Arm} · {Link}";
    public void Update(StationSummary summary)
    {
        Value = summary;
        OnPropertyChanged(string.Empty);
    }
    public Guid Id => Value.Station.Id;
    public string Name => Value.Station.Name;
    public string Region => string.Format(Text["MonRegion"], Value.Station.Region);
    public string Link => Text["Mon" + Value.Station.Link];
    public string Arm => Text["Mon" + Value.Station.Arm];
    public string Devices => $"{Value.OnlineDevices} / {Value.TotalDevices}";
    public string Inputs => Value.Inputs?.ToString() ?? "—";
    public string Alarms => Value.OpenAlarms + (Value.HighestPriority is { } p ? $" · P{p}" : "");
    public string Updated => Value.Station.UpdatedAt.ToLocalTime().ToString("HH:mm:ss");
    public bool NeedsAttention => Value.NewAlarms > 0 || Value.Station.Link != LinkState.Online;
}
public record RegionNode(int Number, string Name, IReadOnlyList<StationRow> Stations);
public record QuickChoice(StationQuickFilter Filter, string Label, int Count, bool Active = false);
