using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CMSAlarmNext.Client.Presentation.Contracts;
namespace CMSAlarmNext.Client.Presentation.Navigation;

public sealed class Workspace(string module, string context) : ObservableObject, IDisposable
{
    private bool _pinned;
    private string _caption = string.Empty;
    public string Caption { get => _caption; set => SetProperty(ref _caption, value); }
    public string Module { get; } = module;
    public string Context { get; } = context;
    public string Key => Module + "|" + Context;
    public string TitleKey => Module;
    public bool HasCloseButton => Module != "Home";
    public bool CanClose => HasCloseButton && !Pinned;
    public bool Pinned { get => _pinned; set { if (SetProperty(ref _pinned, value)) OnPropertyChanged(nameof(CanClose)); } }
    public object? Content { get; set; }
    public string Scope { get; set; } = "*";
    public int Hours { get; set; } = 24;
    public string Scenario { get; set; } = "Normal";
    public bool IsDisposed { get; private set; }
    public void Dispose() { if (IsDisposed) return; IsDisposed = true; (Content as IDisposable)?.Dispose(); }
}
public sealed class WorkspaceManager : ObservableObject, IDisposable
{
    private Workspace? _selected;
    public ObservableCollection<Workspace> Items { get; } = [];
    // Danh sách tab (ListBox) có thể ghi null ngược lại khi tập tab đổi (Move); còn tab thì luôn giữ một tab được chọn — chỉ Clear() mới bỏ chọn.
    public Workspace? Selected { get => _selected; set { if (value is null && Items.Count > 0) { OnPropertyChanged(); return; } SetProperty(ref _selected, value); } }
    public Workspace Open(string module, string context, IReadOnlySet<string> capabilities, Func<Workspace, object?> factory)
    {
        if (!capabilities.Contains(module)) throw new UnauthorizedAccessException();
        var existing = Items.FirstOrDefault(w => w.Module == module && w.Context == context);
        if (existing is not null) { Selected = existing; return existing; }
        var item = new Workspace(module, context);
        item.Content = factory(item);
        Items.Add(item);
        Selected = item;
        return item;
    }
    public void Close(Workspace? item)
    {
        if (item is null || !item.CanClose || !Items.Contains(item)) return;
        var index = Items.IndexOf(item);
        Items.Remove(item);
        item.Dispose();
        if (Selected == item) Selected = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
    }
    public void CloseOthers() { foreach (var item in Items.Where(x => x != Selected && !x.Pinned).ToArray()) Close(item); }
    public void Move(int direction)
    {
        if (Selected is not { } item) return;
        var index = Items.IndexOf(item);
        var next = Math.Clamp(index + direction, 0, Items.Count - 1);
        if (index < 0 || next == index) return; // tab đầu / cuối: không dời, không phát sự kiện Move
        Items.Move(index, next);
        Selected = item;
    }
    public IReadOnlyList<SavedWorkspace> Save() => Items.Select(w => new SavedWorkspace(w.Module, w.Context, w.Pinned, w.Scope, w.Hours, w.Scenario)).ToArray();
    public void Clear() { foreach (var w in Items) w.Dispose(); Items.Clear(); _selected = null; OnPropertyChanged(nameof(Selected)); }
    public void Dispose() => Clear();
}
