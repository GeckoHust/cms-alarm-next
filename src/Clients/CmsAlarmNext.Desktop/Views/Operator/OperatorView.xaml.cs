using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using CmsAlarmNext.Desktop.Presentation.Operator;

namespace CmsAlarmNext.Desktop.Views.Operator;

/// <summary>
/// Màn trực ban. Code-behind chỉ lo bố cục: thu gọn nhật ký thì hàng dưới co về phần đầu và nhớ chiều cao đã kéo
/// (Grid không tự làm được khi hàng có chiều cao cố định).
/// </summary>
public partial class OperatorView : UserControl
{
    private const double LogMinHeight = 120;

    private GridLength _expandedLogHeight = new(220);
    private EventLogViewModel? _log;

    public OperatorView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Attach((e.NewValue as OperatorViewModel)?.Log);
        Loaded += (_, _) => Attach((DataContext as OperatorViewModel)?.Log);
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(EventLogViewModel? log)
    {
        if (ReferenceEquals(_log, log))
        {
            return;
        }

        if (_log is not null)
        {
            _log.PropertyChanged -= OnLogChanged;
        }

        _log = log;
        if (_log is not null)
        {
            _log.PropertyChanged += OnLogChanged;
            ApplyLogLayout();
        }
    }

    private void OnLogChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EventLogViewModel.IsExpanded))
        {
            ApplyLogLayout();
        }
    }

    private void ApplyLogLayout()
    {
        if (_log?.IsExpanded ?? true)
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
}
