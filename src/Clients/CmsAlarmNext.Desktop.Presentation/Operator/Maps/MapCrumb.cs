using CmsAlarmNext.MapView;

namespace CmsAlarmNext.Desktop.Presentation.Operator.Maps;

/// <summary>Một bản đồ trên đường dẫn (breadcrumb) của tab Bản đồ; <see cref="IsCurrent"/> = bản đồ đang xem (không bấm).</summary>
public sealed record MapCrumb(Guid Id, string Name, bool IsCurrent);

/// <summary>Một dòng kết quả Ctrl + kéo chọn vùng: mục và tên hiển thị.</summary>
public sealed record MapItemRow(SceneKey Key, string Name);
