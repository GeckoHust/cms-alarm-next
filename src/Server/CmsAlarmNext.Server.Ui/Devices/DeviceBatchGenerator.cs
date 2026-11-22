using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace CmsAlarmNext.Server.Ui.Devices;

public enum BatchError
{
    StartInvalid,
    EndInvalid,
    EndBeforeStart,
    TooMany,

    /// <summary>Tạo hơn một thiết bị mà mẫu tên không có <c>{n}</c> ⇒ mọi thiết bị cùng tên (GD-02e: thay luật mẫu mã cũ).</summary>
    NameTemplateNeedsNumber,
}

public sealed record BatchItem(string Name, string Host);

public sealed record BatchResult(IReadOnlyList<BatchItem> Items, BatchError? Error);

/// <summary>
/// Trợ giúp nhập liệu của trang Thiết bị (kế hoạch mục 5.2): sinh dải IP + mẫu tên cho "Thêm hàng loạt", IP kế tiếp cho "Nhân bản".
/// Chỉ sinh dữ liệu đề xuất — kiểm tra hợp lệ, trùng địa chỉ vẫn do <c>IDeviceCatalog</c> làm khi lưu. Không còn mã thiết bị (GD-02e).
/// </summary>
public static partial class DeviceBatchGenerator
{
    public const int MaxBatch = 1000;

    /// <summary>IPv4 đủ 4 phần (IPAddress.TryParse nhận cả "10" là 0.0.0.10 — không chấp nhận).</summary>
    public static bool TryParseIPv4(string? text, out uint value)
    {
        value = 0;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Count(c => c == '.') != 3
            || !IPAddress.TryParse(text, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        value = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        return true;
    }

    public static string FormatIPv4(uint value) =>
        string.Create(CultureInfo.InvariantCulture, $"{value >> 24}.{(value >> 16) & 0xFF}.{(value >> 8) & 0xFF}.{value & 0xFF}");

    /// <summary>Địa chỉ kế tiếp dùng được cho thiết bị (bỏ qua đuôi .0 và .255); null nếu không phải IPv4 hoặc hết dải.</summary>
    public static string? NextHost(string? host)
    {
        if (!TryParseIPv4(host, out var value))
        {
            return null;
        }

        do
        {
            if (value == uint.MaxValue)
            {
                return null;
            }

            value++;
        }
        while (!IsUsableHost(value));

        return FormatIPv4(value);
    }

    /// <summary>Thay <c>{n}</c> / <c>{n:000}</c> trong mẫu bằng số thứ tự (đệm số 0 theo số chữ 0 sau dấu hai chấm).</summary>
    public static string ApplyTemplate(string template, int number) =>
        NumberToken().Replace(template ?? string.Empty, m =>
            number.ToString(CultureInfo.InvariantCulture).PadLeft(m.Groups[1].Success ? m.Groups[1].Length : 0, '0'));

    public static bool HasNumberToken(string? template) => template is not null && NumberToken().IsMatch(template);

    /// <summary>
    /// Đổi tên kênh theo mẫu (tab Kênh): <c>{name}</c> tên thiết bị, <c>{kind}</c> DI / DO, <c>{n}</c> / <c>{n:00}</c> số kênh
    /// (GD-02e bỏ <c>{device}</c> = mã thiết bị). Mẫu không có ký hiệu nào ⇒ mọi kênh cùng tên đó.
    /// </summary>
    public static string ApplyChannelTemplate(string template, string deviceName, string kind, int index) =>
        ApplyTemplate(
            (template ?? string.Empty)
                .Replace("{name}", deviceName, StringComparison.OrdinalIgnoreCase)
                .Replace("{kind}", kind, StringComparison.OrdinalIgnoreCase),
            index).Trim();

    /// <summary>
    /// Sinh danh sách thiết bị cho dải IP <paramref name="startHost"/> … <paramref name="endHost"/> (bỏ .0 / .255), số thứ tự bắt đầu từ
    /// <paramref name="startNumber"/>. Mẫu tên phải có <c>{n}</c> khi sinh nhiều hơn một thiết bị.
    /// </summary>
    public static BatchResult Expand(string? startHost, string? endHost, int startNumber, string nameTemplate)
    {
        if (!TryParseIPv4(startHost, out var start) || !IsUsableHost(start))
        {
            return new BatchResult([], BatchError.StartInvalid);
        }

        if (!TryParseIPv4(endHost, out var end) || !IsUsableHost(end))
        {
            return new BatchResult([], BatchError.EndInvalid);
        }

        if (end < start)
        {
            return new BatchResult([], BatchError.EndBeforeStart);
        }

        var items = new List<BatchItem>();
        var number = startNumber;
        for (var value = start; ; value++)
        {
            if (IsUsableHost(value))
            {
                if (items.Count == MaxBatch)
                {
                    return new BatchResult([], BatchError.TooMany);
                }

                items.Add(new BatchItem(ApplyTemplate(nameTemplate, number).Trim(), FormatIPv4(value)));
                number++;
            }

            if (value == end)
            {
                break;
            }
        }

        if (items.Count > 1 && !HasNumberToken(nameTemplate))
        {
            return new BatchResult([], BatchError.NameTemplateNeedsNumber);
        }

        return new BatchResult(items, null);
    }

    private static bool IsUsableHost(uint value)
    {
        var last = value & 0xFF;
        return last is not 0 and not 255;
    }

    [GeneratedRegex(@"\{n(?::(0+))?\}", RegexOptions.CultureInvariant)]
    private static partial Regex NumberToken();
}
