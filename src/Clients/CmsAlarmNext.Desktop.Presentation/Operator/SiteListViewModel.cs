using System.Collections.ObjectModel;
using System.Globalization;
using CmsAlarmNext.Client.Sdk.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace CmsAlarmNext.Desktop.Presentation.Operator;

/// <summary>Một site trong danh sách bên trái: tên, ARM, kết nối, số báo động / sự cố đang mở.</summary>
public sealed class SiteItemViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public SiteItemViewModel(SiteDto site, SiteStatusDto? status, int alarmCount, int faultCount, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        Key = site.Site;
        Name = site.Name;
        Address = site.Address;
        Status = status;
        AlarmCount = alarmCount;
        FaultCount = faultCount;
        SearchKey = TextSearch.Fold(site.Name + " " + site.Address);
    }

    public SiteKey Key { get; }

    public string Name { get; }

    public string? Address { get; }

    public bool IsLocal => Key.IsLocal;

    public SiteStatusDto? Status { get; }

    /// <summary>Không có trạng thái thì là Không rõ — không hiểu là DISARM.</summary>
    public ArmState Arm => Status?.Arm ?? ArmState.Unknown;

    public LinkHealth Link => Status?.Link ?? LinkHealth.Unknown;

    public int AlarmCount { get; }

    public int FaultCount { get; }

    public bool HasAlarms => AlarmCount > 0;

    public bool HasFaults => FaultCount > 0;

    public string ArmText => DisplayFormat.Arm(Arm, _localizer);

    public string LinkText => DisplayFormat.Link(Link, _localizer);

    internal string SearchKey { get; }

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(ArmText));
        OnPropertyChanged(nameof(LinkText));
    }
}

/// <summary>Danh sách site: tìm không dấu, lọc "chỉ site có báo động", Local luôn đầu rồi theo tên.</summary>
public sealed partial class SiteListViewModel : ObservableObject
{
    private static readonly StringComparer NameOrder = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    private readonly ILocalizer _localizer;
    private IReadOnlyList<SiteItemViewModel> _all = [];

    public SiteListViewModel(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
    }

    /// <summary>Site đang hiện (sau tìm / lọc).</summary>
    public ObservableCollection<SiteItemViewModel> Items { get; } = [];

    public IReadOnlyList<SiteItemViewModel> All => _all;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool OnlyWithAlarms { get; set; }

    [ObservableProperty]
    public partial SiteItemViewModel? Selected { get; set; }

    public bool IsEmpty => Items.Count == 0;

    public string CountText => DisplayFormat.Format(_localizer, "Sites_Count", Items.Count, _all.Count);

    /// <summary>Vùng Site đang mở; false = thu gọn thành dải hẹp. Mặc định mở, không lưu giữa các lần đăng nhập (TB-15 Q2).</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    /// <summary>Số site có báo động đang mở — tính trên mọi site, không theo tìm / lọc (hiện trên dải thu gọn).</summary>
    public int SitesWithAlarms => _all.Count(s => s.HasAlarms);

    /// <summary>Số site có sự cố đang mở — tính trên mọi site, không theo tìm / lọc.</summary>
    public int SitesWithFaults => _all.Count(s => s.HasFaults);

    public void Load(IEnumerable<SiteItemViewModel> sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        _all = sites
            .OrderBy(s => s.IsLocal ? 0 : 1)
            .ThenBy(s => s.Name, NameOrder)
            .ToList();
        OnPropertyChanged(nameof(SitesWithAlarms));
        OnPropertyChanged(nameof(SitesWithFaults));
        ApplyFilter();
    }

    /// <summary>Nút « ở đầu vùng / bấm dải thu gọn.</summary>
    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    internal void RefreshTexts()
    {
        foreach (var site in _all)
        {
            site.RefreshTexts();
        }

        OnPropertyChanged(nameof(CountText));
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnOnlyWithAlarmsChanged(bool value) => ApplyFilter();

    private void ApplyFilter()
    {
        var selected = Selected;
        Items.Clear();
        foreach (var site in _all)
        {
            if (OnlyWithAlarms && !site.HasAlarms)
            {
                continue;
            }

            if (TextSearch.Matches(site.SearchKey, SearchText))
            {
                Items.Add(site);
            }
        }

        // Giữ chọn nếu site còn hiện; site bị lọc đi thì bỏ chọn trong danh sách (chi tiết ở giữa vẫn giữ).
        Selected = selected is not null && Items.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }
}
