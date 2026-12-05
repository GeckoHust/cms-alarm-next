using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CmsAlarmNext.Desktop.Presentation.Operator;

namespace CmsAlarmNext.Desktop.Views.Operator;

/// <summary>
/// Màn trực ban. Code-behind chỉ lo bố cục: thu gọn nhật ký thì hàng dưới co về phần đầu; thu gọn vùng Site / Hàng đợi (TB-15)
/// thì cột co về dải hẹp. Cả hai nhớ kích thước đã kéo để mở lại đúng như cũ (Grid không tự làm được khi hàng / cột có kích thước cố định).
/// </summary>
public partial class OperatorView : UserControl
{
    private const double LogMinHeight = 120;
    private const double SitesMinWidth = 220;
    private const double QueueMinWidth = 300;

    private GridLength _expandedLogHeight = new(220);
    private GridLength _expandedSitesWidth = new(300);
    private GridLength _expandedQueueWidth = new(400);
    private OperatorViewModel? _operator;

    public OperatorView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Attach(e.NewValue as OperatorViewModel);
        Loaded += (_, _) => Attach(DataContext as OperatorViewModel);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(OperatorViewModel? viewModel)
    {
        if (ReferenceEquals(_operator, viewModel))
        {
            return;
        }

        if (_operator is not null)
        {
            _operator.Log.PropertyChanged -= OnLogChanged;
            _operator.Sites.PropertyChanged -= OnSitesChanged;
            _operator.Queue.PropertyChanged -= OnQueueChanged;
        }

        _operator = viewModel;
        if (_operator is not null)
        {
            _operator.Log.PropertyChanged += OnLogChanged;
            _operator.Sites.PropertyChanged += OnSitesChanged;
            _operator.Queue.PropertyChanged += OnQueueChanged;
            ApplyLogLayout();
            ApplySitesLayout();
            ApplyQueueLayout();
        }
    }

    private void OnLogChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EventLogViewModel.IsExpanded))
        {
            ApplyLogLayout();
        }
    }

    private void OnSitesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SiteListViewModel.IsExpanded))
        {
            ApplySitesLayout();
        }
    }

    private void OnQueueChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AlarmQueueViewModel.IsExpanded))
        {
            ApplyQueueLayout();
        }
    }

    private void ApplyLogLayout()
    {
        if (_operator?.Log.IsExpanded ?? true)
        {
            LogRow.MinHeight = LogMinHeight;
            LogRow.Height = _expandedLogHeight;
            LogSplitter.Visibility = Visibility.Visible;
            return;
        }

        if (LogRow.Height.IsAbsolute)
        {
            _expandedLogHeight = LogRow.Height;
        }

        LogRow.MinHeight = 0;
        LogRow.Height = GridLength.Auto;
        LogSplitter.Visibility = Visibility.Collapsed;
    }

    private void ApplySitesLayout() =>
        ApplyColumnLayout(_operator?.Sites.IsExpanded ?? true, SitesColumn, SitesSplitter, SitesMinWidth, ref _expandedSitesWidth);

    private void ApplyQueueLayout() =>
        ApplyColumnLayout(_operator?.Queue.IsExpanded ?? true, QueueColumn, QueueSplitter, QueueMinWidth, ref _expandedQueueWidth);

    /// <summary>
    /// Mở: về bề rộng đã nhớ + hiện splitter. Thu gọn: nhớ bề rộng hiện tại (có thể đã kéo), cột co theo dải (<c>Auto</c>), ẩn splitter
    /// — splitter <c>PreviousAndNext</c> vẫn kéo được cột đang thu gọn nếu để hiện.
    /// </summary>
    private static void ApplyColumnLayout(bool expanded, ColumnDefinition column, GridSplitter splitter, double minWidth, ref GridLength remembered)
    {
        if (expanded)
        {
            column.MinWidth = minWidth;
            column.Width = remembered;
            splitter.Visibility = Visibility.Visible;
            return;
        }

        if (column.Width.IsAbsolute)
        {
            remembered = column.Width;
        }

        column.MinWidth = 0;
        column.Width = GridLength.Auto;
        splitter.Visibility = Visibility.Collapsed;
    }
}
