using System.Collections.ObjectModel;
using CmsAlarmNext.Client.Sdk.Contracts;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Một nút trên cây bản đồ trực ban. Chọn nút (người dùng bấm) ⇒ mở bản đồ; ViewModel tự chọn (nhảy báo động) thì không gọi lại.</summary>
public sealed partial class MapNodeViewModel : ObservableObject
{
    private readonly Action<MapNodeViewModel> _selected;
    private bool _isSelected;

    internal MapNodeViewModel(MapDto map, MapNodeViewModel? parent, Action<MapNodeViewModel> selected)
    {
        Id = map.Id;
        Name = map.Name;
        Kind = map.Kind;
        Parent = parent;
        _selected = selected;
    }

    public Guid Id { get; }

    public string Name { get; }

    public MapKind Kind { get; }

    public bool IsGeo => Kind == MapKind.Geo;

    public MapNodeViewModel? Parent { get; }

    public ObservableCollection<MapNodeViewModel> Children { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Số mục bất thường (báo động + kích hoạt) của bản đồ và bản đồ con.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAbnormal))]
    public partial int Abnormal { get; internal set; }

    public bool HasAbnormal => Abnormal > 0;

    /// <summary>Gắn hai chiều với <c>TreeViewItem.IsSelected</c>.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value) && value)
            {
                _selected(this);
            }
        }
    }

    /// <summary>Chọn từ ViewModel (không mở lại bản đồ), mở các nút cha để thấy nút.</summary>
    internal void Reveal()
    {
        for (var parent = Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }

        if (!_isSelected)
        {
            _isSelected = true;
            OnPropertyChanged(nameof(IsSelected));
        }
    }

    internal void Unselect()
    {
        if (_isSelected)
        {
            _isSelected = false;
            OnPropertyChanged(nameof(IsSelected));
        }
    }
}
