using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Theme;

namespace CmsAlarmNext.Server.Ui.Localization;

/// <summary>Chữ và màu của trang Bản đồ (MAP-04). Chưa rõ / chưa đọc được luôn có chữ riêng, không bao giờ là "bình thường".</summary>
internal static class MapFormat
{
    public static string Visual(MapVisual visual) => UiText.Get("MapVisual_" + visual);

    public static string Kind(MapObjectKind kind) => UiText.Get("MapKind_" + kind);

    public static string Problem(MapProblem problem) =>
        problem.Field is { } field ? $"{UiText.Get("MapField_" + field)}: {UiText.Get("MapIssue_" + problem.Issue)}" : UiText.Get("MapIssue_" + problem.Issue);

    public static IEnumerable<string> ProblemLines(CatalogWriteResult<MapProblem> result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Problems.Select(p => p.Problem).Distinct().Select(Problem);
    }

    /// <summary>"24 mục · 1 báo động · 2 kích hoạt · …" — chỉ ghi các loại có mục.</summary>
    public static string Summary(MapSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var parts = new List<string> { UiText.Format("Map_SumTotal", UiFormat.Number(summary.Total)) };
        Add(parts, "Map_SumAlarm", summary.Alarm);
        Add(parts, "Map_SumActive", summary.Active);
        Add(parts, "Map_SumDisconnected", summary.Disconnected);
        Add(parts, "Map_SumUnknown", summary.Unknown);
        Add(parts, "Map_SumDisabled", summary.Disabled);
        return string.Join(" · ", parts);
    }

    /// <summary>Màu chữ trên cây theo trạng thái xấu nhất của bản đồ (gồm bản đồ con).</summary>
    public static Color TreeColor(MapVisual worst) => worst switch
    {
        MapVisual.Alarm or MapVisual.Active => UiTheme.StatusAlarm,
        MapVisual.Disconnected => UiTheme.StatusTrouble,
        _ => UiTheme.TextPrimary,
    };

    /// <summary>"4 000 × 3 000 · PNG · 2,1 MB".</summary>
    public static string Image(int width, int height, MapImageFormat format, long bytes) =>
        $"{UiFormat.Number(width)} × {UiFormat.Number(height)} · {format.ToString().ToUpperInvariant()} · {FileSize(bytes)}";

    /// <summary>Cỡ tệp ảnh (≤ 20 MB): dưới 1 MB ghi KB, còn lại MB một chữ số lẻ. <see cref="UiFormat.Bytes"/> ghi GB — ảnh nhỏ thành "0 GB".</summary>
    public static string FileSize(long bytes) => bytes < 1024 * 1024
        ? $"{Math.Max(1, (long)Math.Ceiling(bytes / 1024d)).ToString("N0", UiText.Culture)} KB"
        : $"{(bytes / (1024d * 1024)).ToString("N1", UiText.Culture)} MB";

    private static void Add(List<string> parts, string key, int count)
    {
        if (count > 0)
        {
            parts.Add(UiText.Format(key, UiFormat.Number(count)));
        }
    }
}
