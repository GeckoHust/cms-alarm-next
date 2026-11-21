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
    CodeTemplateNeedsNumber,
}

public sealed record BatchItem(string Code, string Name, string Host);

public sealed record BatchResult(IReadOnlyList<BatchItem> Items, BatchError? Error);

/// <summary>
/// Trợ giúp nhập liệu của trang Thiết bị (kế hoạch mục 5.2): sinh dải IP + mẫu tên / mã cho "Thêm hàng loạt", mã / IP kế tiếp cho "Nhân bản".
/// Chỉ sinh dữ liệu đề xuất — kiểm tra hợp lệ, trùng mã / địa chỉ vẫn do <c>IDeviceCatalog</c> làm khi lưu.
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

    /// <summary>
    /// Mã kế tiếp chưa dùng: tăng số ở cuối, giữ độ rộng ("KHO1-02" → "KHO1-03", "A9" → "A10"); không có số ở cuối thì thêm "-2".
    /// <paramref name="taken"/> so không phân biệt hoa / thường.
    /// </summary>
    public static string NextCode(string code, IReadOnlySet<string> taken)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(taken);
        code = code.Trim();
        var match = TrailingNumber().Match(code);
        var prefix = match.Success ? code[..match.Index] : code + "-";
        var width = match.Success ? match.Length : 1;
        var number = match.Success ? long.Parse(match.Value, CultureInfo.InvariantCulture) + 1 : 2;

        for (var guard = 0; guard < 100_000; guard++, number++)
        {
            var candidate = prefix + number.ToString(CultureInfo.InvariantCulture).PadLeft(width, '0');
            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"Không tìm được mã kế tiếp cho {code}");
    }

    /// <summary>Thay <c>{n}</c> / <c>{n:000}</c> trong mẫu bằng số thứ tự (đệm số 0 theo số chữ 0 sau dấu hai chấm).</summary>
    public static string ApplyTemplate(string template, int number) =>
        NumberToken().Replace(template ?? string.Empty, m =>
            number.ToString(CultureInfo.InvariantCulture).PadLeft(m.Groups[1].Success ? m.Groups[1].Length : 0, '0'));

    public static bool HasNumberToken(string? template) => template is not null && NumberToken().IsMatch(template);

    /// <summary>
    /// Đổi tên kênh theo mẫu (tab Kênh): <c>{device}</c> mã thiết bị, <c>{name}</c> tên thiết bị, <c>{kind}</c> DI / DO,
    /// <c>{n}</c> / <c>{n:00}</c> số kênh. Mẫu không có ký hiệu nào ⇒ mọi kênh cùng tên đó.
    /// </summary>
    public static string ApplyChannelTemplate(string template, string deviceCode, string deviceName, string kind, int index) =>
        ApplyTemplate(
            (template ?? string.Empty)
                .Replace("{device}", deviceCode, StringComparison.OrdinalIgnoreCase)
                .Replace("{name}", deviceName, StringComparison.OrdinalIgnoreCase)
                .Replace("{kind}", kind, StringComparison.OrdinalIgnoreCase),
            index).Trim();

    /// <summary>
    /// Sinh danh sách thiết bị cho dải IP <paramref name="startHost"/> … <paramref name="endHost"/> (bỏ .0 / .255), số thứ tự bắt đầu từ
    /// <paramref name="startNumber"/>. Mẫu mã phải có <c>{n}</c> khi sinh nhiều hơn một thiết bị.
    /// </summary>
    public static BatchResult Expand(string? startHost, string? endHost, int startNumber, string codeTemplate, string nameTemplate)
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

                items.Add(new BatchItem(ApplyTemplate(codeTemplate, number).Trim(), ApplyTemplate(nameTemplate, number).Trim(), FormatIPv4(value)));
                number++;
            }

            if (value == end)
            {
                break;
            }
        }

        if (items.Count > 1 && !HasNumberToken(codeTemplate))
        {
            return new BatchResult([], BatchError.CodeTemplateNeedsNumber);
        }

        return new BatchResult(items, null);
    }

    private static bool IsUsableHost(uint value)
    {
        var last = value & 0xFF;
        return last is not 0 and not 255;
    }

    [GeneratedRegex(@"\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingNumber();

    [GeneratedRegex(@"\{n(?::(0+))?\}", RegexOptions.CultureInvariant)]
    private static partial Regex NumberToken();
}
