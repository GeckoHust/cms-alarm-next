using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Maps.Model;

/// <summary>Luật kiểm bản đồ (thuần, không đọc nơi lưu). Kiểm sau khi <see cref="Normalize"/>.</summary>
public static class MapRules
{
    /// <summary>
    /// Cắt khoảng trắng, chuẩn hoá khoá icon; xếp mục theo thứ tự cố định (CSDL không giữ thứ tự — nếu không thì đọc lại đã thấy "khác").
    /// Mặt bằng thì bỏ khung GIS (không dùng tới).
    /// </summary>
    public static MapDraft Normalize(MapDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return draft with
        {
            Name = draft.Name.Trim(),
            Note = draft.Note.Trim(),
            Items = Sort(draft.Items.Select(i => i with { IconKey = MapIconKeys.Normalize(i.IconKey) })),
            DefaultView = draft.Kind == MapKind.Geo ? draft.DefaultView : null,
            Basemap = draft.Kind == MapKind.Geo ? draft.Basemap ?? GeoBasemap.GoogleMap : null,
        };
    }

    public static ValueList<MapItem> Sort(IEnumerable<MapItem> items) =>
        items.OrderBy(i => i.Object.Kind).ThenBy(i => i.Object.Id).ThenBy(i => i.Object.Index).ToValueList();

    public static IReadOnlyList<MapProblem> Validate(MapDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var problems = new List<MapProblem>();
        void Require(bool ok, MapIssue issue, MapField field, MapObject? item = null)
        {
            if (!ok)
            {
                problems.Add(new MapProblem(issue, field, item));
            }
        }

        Require(draft.Name.Length > 0, MapIssue.NameRequired, MapField.Name);
        Require(draft.Name.Length <= MapDraft.MaxNameLength, MapIssue.TextTooLong, MapField.Name);
        Require(draft.Note.Length <= MapDraft.MaxNoteLength, MapIssue.TextTooLong, MapField.Note);
        Require(draft.SortOrder >= 0, MapIssue.OrderInvalid, MapField.SortOrder);
        Require(draft.SiteId != Guid.Empty, MapIssue.SiteNotFound, MapField.Site);
        Require(draft.ParentId != Guid.Empty, MapIssue.ParentNotFound, MapField.Parent);
        var geo = draft.Kind == MapKind.Geo;
        if (geo)
        {
            Require(draft.DefaultView is not null, MapIssue.GeoViewRequired, MapField.View);
            Require(draft.DefaultView is null or { IsValid: true }, MapIssue.GeoViewInvalid, MapField.View);
            Require(draft.Basemap is null || Enum.IsDefined(draft.Basemap.Value), MapIssue.GeoViewInvalid, MapField.View);
            Require(draft.Image is null, MapIssue.GeoImageNotAllowed, MapField.Image);
        }

        if (draft.Items.Count > MapDraft.MaxItems)
        {
            problems.Add(new MapProblem(MapIssue.TooManyItems, MapField.Items));
            return problems;
        }

        var seen = new HashSet<MapObject>();
        foreach (var item in draft.Items)
        {
            var target = item.Object;
            Require(target.IsValid, MapIssue.ObjectInvalid, MapField.Items, target);
            Require(seen.Add(target), MapIssue.ObjectDuplicate, MapField.Items, target);
            Require(item.Position.IsInside, MapIssue.PositionInvalid, MapField.Items, target);
            Require(item.IconKey.Length == 0 || MapIconKeys.IsBuiltin(item.IconKey) || MapIconKeys.CustomId(item.IconKey) is not null,
                MapIssue.IconInvalid, MapField.Items, target);
            Require(item.IconSize is >= MapItem.MinIconSize and <= MapItem.MaxIconSize, MapIssue.IconSizeInvalid, MapField.Items, target);
            Require(item.Label.IsValid, MapIssue.LabelInvalid, MapField.Items, target);

            // GIS: độ lệch nhãn chuẩn hoá theo cả thế giới thì vô nghĩa khi phóng — nhãn luôn ở vị trí mặc định
            Require(!geo || (item.Label.Offset is null && item.Fence?.LabelOffset is null), MapIssue.LabelInvalid, MapField.Items, target);
            Require(geo || target.Kind != MapObjectKind.Site, MapIssue.SiteItemNotAllowed, MapField.Items, target);
            if (item.CameraView is { } view)
            {
                Require(target.Kind == MapObjectKind.Camera, MapIssue.CameraViewNotAllowed, MapField.Items, target);
                Require(view.IsValid, MapIssue.CameraViewInvalid, MapField.Items, target);
            }

            if (item.Fence is not { } fence)
            {
                continue;
            }

            Require(target.Kind == MapObjectKind.Input, MapIssue.FenceNotAllowed, MapField.Items, target);
            Require(fence.Points.Count is >= MapFence.MinPoints and <= MapFence.MaxPoints && fence.Points.All(p => p.IsInside),
                MapIssue.FencePointsInvalid, MapField.Items, target);
            Require(fence.Width is >= MapFence.MinWidth and <= MapFence.MaxWidth, MapIssue.FenceWidthInvalid, MapField.Items, target);
            Require(fence.LabelOffset is null or { IsValid: true }, MapIssue.LabelInvalid, MapField.Items, target);
        }

        return problems;
    }

    /// <summary>Kiểm tệp ảnh nền; hợp lệ ⇒ <paramref name="header"/> có giá trị.</summary>
    public static MapProblem? CheckImage(ReadOnlySpan<byte> data, out ImageHeader header)
    {
        header = default;

        // Xét cỡ tệp trước: tệp quá lớn thì chưa cần biết là gì
        if (data.Length > MapImageInfo.MaxBytes)
        {
            return new MapProblem(MapIssue.ImageTooLarge, MapField.Image);
        }

        if (ImageHeader.Read(data) is not { } found)
        {
            return new MapProblem(MapIssue.ImageUnsupported, MapField.Image);
        }

        if (found.Pixels > MapImageInfo.MaxPixels)
        {
            return new MapProblem(MapIssue.ImageTooManyPixels, MapField.Image);
        }

        header = found;
        return null;
    }

    /// <summary>Khoá so tên bản đồ (cùng quy tắc với cột <c>name_normalized</c> chữ thường ở CSDL).</summary>
    public static string NameKey(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Trim().ToLowerInvariant();
    }

    /// <summary>Các trường khác nhau (để ghi nhật ký thao tác).</summary>
    public static IReadOnlyList<MapField> ChangedFields(MapDraft before, MapDraft after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var changes = new (MapField Field, bool Changed)[]
        {
            (MapField.Name, before.Name != after.Name),
            (MapField.Site, before.SiteId != after.SiteId),
            (MapField.Parent, before.ParentId != after.ParentId),
            (MapField.SortOrder, before.SortOrder != after.SortOrder),
            (MapField.Note, before.Note != after.Note),
            (MapField.Image, before.Image != after.Image),
            (MapField.Kind, before.Kind != after.Kind),
            (MapField.View, before.DefaultView != after.DefaultView || before.Basemap != after.Basemap),
            (MapField.Items, !before.Items.Equals(after.Items)),
        };
        return [.. changes.Where(c => c.Changed).Select(c => c.Field)];
    }
}
