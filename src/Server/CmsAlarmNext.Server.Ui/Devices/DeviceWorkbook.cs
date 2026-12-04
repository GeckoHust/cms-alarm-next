using System.Globalization;
using ClosedXML.Excel;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Devices;

public enum WorkbookIssue
{
    SheetMissing,
    ColumnMissing,
    TooManyRows,
}

public sealed record WorkbookProblem(WorkbookIssue Issue, string Detail);

public sealed record WorkbookReadResult(DeviceImportSet Set, IReadOnlyList<WorkbookProblem> Problems)
{
    public bool Succeeded => Problems.Count == 0;
}

/// <summary>
/// Tệp Excel nhập / xuất thiết bị (kế hoạch mục 5.2): 2 sheet <b>Thiết bị</b>, <b>Kênh</b>; tiêu đề cột tiếng Việt hoặc tiếng Anh
/// (đọc nhận cả hai, ghi theo ngôn ngữ chọn). Chỉ đổi tệp ↔ dòng; kiểm tra nghiệp vụ và áp dụng do <see cref="IDeviceCatalog"/> làm.
/// Cột không có trong tệp ⇒ trường null (thiết bị cũ giữ nguyên giá trị). GD-02e: không còn cột Mã — thiết bị nhận diện bằng IP + cổng + Unit
/// (bắt buộc cột IP ở cả hai sheet); tệp xuất trước GD-02e thiếu cột IP ở sheet Kênh ⇒ báo thiếu cột.
/// </summary>
public static class DeviceWorkbook
{
    public const int MaxRows = 10_000;

    private static readonly (DeviceField Field, string Key)[] DeviceColumns =
    [
        (DeviceField.Name, "Xlsx_Name"),
        (DeviceField.Profile, "Xlsx_Profile"),
        (DeviceField.Host, "Xlsx_Host"),
        (DeviceField.Port, "Xlsx_Port"),
        (DeviceField.UnitId, "Xlsx_Unit"),
        (DeviceField.Site, "Xlsx_Site"),
        (DeviceField.Enabled, "Xlsx_Enabled"),
        (DeviceField.PollInterval, "Xlsx_PollInterval"),
        (DeviceField.Note, "Xlsx_Note"),
    ];

    // Tiêu đề cũ chỉ để ĐỌC (tệp xuất trước GD-02f): cột "Địa điểm" đọc như Site; cột "Khu vực" không còn — bỏ qua
    private static readonly (DeviceField Field, string Key)[] DeviceColumnAliases =
    [
        (DeviceField.Site, "Xlsx_SiteOld"),
    ];

    // Thiết bị của kênh: IP (+ cổng, unit tuỳ chọn) — cùng tiêu đề cột với sheet Thiết bị
    private static readonly (DeviceField Field, string Key)[] ChannelColumns =
    [
        (DeviceField.Host, "Xlsx_Host"),
        (DeviceField.Port, "Xlsx_Port"),
        (DeviceField.UnitId, "Xlsx_Unit"),
        (DeviceField.ChannelKind, "Xlsx_Kind"),
        (DeviceField.ChannelIndex, "Xlsx_Index"),
        (DeviceField.Name, "Xlsx_ChannelName"),
        (DeviceField.Contact, "Xlsx_Contact"),
    ];

    private static readonly CultureInfo[] Languages = [UiText.Vietnamese, UiText.English];

    /// <param name="sites">Danh mục site — cột Site ghi tên site (GD-02f).</param>
    public static void Write(Stream output, IEnumerable<DeviceRecord> devices, IEnumerable<ChannelRecord> channels, IEnumerable<DeviceSite> sites,
        CultureInfo language)
    {
        ArgumentNullException.ThrowIfNull(output);
        var list = devices.Where(d => !d.Deleted).ToList();
        var settings = list.ToDictionary(d => d.Id, d => d.Settings);
        var siteNames = sites.ToDictionary(s => s.Id, s => s.Name);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(UiText.GetFor("Xlsx_SheetDevices", language));
        WriteHeader(sheet, DeviceColumns, language);
        var row = 2;
        foreach (var device in list)
        {
            var s = device.Settings;
            sheet.Cell(row, 1).Value = s.Name;
            sheet.Cell(row, 2).Value = s.ProfileId;
            sheet.Cell(row, 3).Value = s.Host;
            sheet.Cell(row, 4).Value = s.Port;
            sheet.Cell(row, 5).Value = s.UnitId;
            sheet.Cell(row, 6).Value = s.SiteId is { } siteId && siteNames.TryGetValue(siteId, out var siteName) ? siteName : string.Empty;
            sheet.Cell(row, 7).Value = UiText.GetFor(s.Enabled ? "Xlsx_Yes" : "Xlsx_No", language);
            sheet.Cell(row, 8).Value = s.PollIntervalMs;
            sheet.Cell(row, 9).Value = s.Note;
            row++;
        }

        var channelSheet = workbook.Worksheets.Add(UiText.GetFor("Xlsx_SheetChannels", language));
        WriteHeader(channelSheet, ChannelColumns, language);
        row = 2;
        foreach (var channel in channels)
        {
            if (!settings.TryGetValue(channel.DeviceId, out var device))
            {
                continue;
            }

            channelSheet.Cell(row, 1).Value = device.Host;
            channelSheet.Cell(row, 2).Value = device.Port;
            channelSheet.Cell(row, 3).Value = device.UnitId;
            channelSheet.Cell(row, 4).Value = KindText(channel.Kind);
            channelSheet.Cell(row, 5).Value = channel.Index;
            channelSheet.Cell(row, 6).Value = channel.Name;
            channelSheet.Cell(row, 7).Value = ContactText(channel.Contact);
            row++;
        }

        workbook.SaveAs(output);
    }

    public static WorkbookReadResult Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var workbook = new XLWorkbook(input);
        var problems = new List<WorkbookProblem>();

        var deviceSheet = FindSheet(workbook, "Xlsx_SheetDevices") ?? workbook.Worksheets.FirstOrDefault();
        if (deviceSheet is null)
        {
            problems.Add(new WorkbookProblem(WorkbookIssue.SheetMissing, UiText.Get("Xlsx_SheetDevices")));
            return Empty(problems);
        }

        var channelSheet = FindSheet(workbook, "Xlsx_SheetChannels");
        var deviceMap = MapHeader(deviceSheet, [.. DeviceColumns, .. DeviceColumnAliases]);
        RequireColumn(deviceMap, DeviceField.Host, DeviceColumns, deviceSheet, problems);
        Dictionary<DeviceField, int>? channelMap = null;
        if (channelSheet is not null)
        {
            channelMap = MapHeader(channelSheet, ChannelColumns);
            RequireColumn(channelMap, DeviceField.Host, ChannelColumns, channelSheet, problems);
            RequireColumn(channelMap, DeviceField.ChannelKind, ChannelColumns, channelSheet, problems);
            RequireColumn(channelMap, DeviceField.ChannelIndex, ChannelColumns, channelSheet, problems);
        }

        if (problems.Count > 0)
        {
            return Empty(problems);
        }

        var deviceRows = DataRows(deviceSheet, deviceMap).ToList();
        var channelRows = channelSheet is null ? [] : DataRows(channelSheet, channelMap!).ToList();
        if (deviceRows.Count + channelRows.Count > MaxRows)
        {
            problems.Add(new WorkbookProblem(WorkbookIssue.TooManyRows, MaxRows.ToString(CultureInfo.InvariantCulture)));
            return Empty(problems);
        }

        var devices = deviceRows.Select(r => ReadDevice(r.Row, r.Cells)).ToList();
        var channels = channelRows.Select(r => ReadChannel(r.Row, r.Cells)).ToList();
        return new WorkbookReadResult(new DeviceImportSet(devices, channels), []);
    }

    public static string KindText(ChannelKind kind) => kind == ChannelKind.DigitalInput ? "DI" : "DO";

    public static string ContactText(ContactType contact) => contact == ContactType.NormallyClosed ? "NC" : "NO";

    private static WorkbookReadResult Empty(List<WorkbookProblem> problems) => new(new DeviceImportSet([], []), problems);

    private static void WriteHeader(IXLWorksheet sheet, (DeviceField Field, string Key)[] columns, CultureInfo language)
    {
        for (var i = 0; i < columns.Length; i++)
        {
            var cell = sheet.Cell(1, i + 1);
            cell.Value = UiText.GetFor(columns[i].Key, language);
            cell.Style.Font.Bold = true;
            sheet.Column(i + 1).Width = 18;
        }

        sheet.SheetView.FreezeRows(1);
    }

    private static IXLWorksheet? FindSheet(XLWorkbook workbook, string key)
    {
        var names = Languages.Select(c => UiText.GetFor(key, c)).ToArray();
        return workbook.Worksheets.FirstOrDefault(ws => names.Any(n => string.Equals(n, ws.Name.Trim(), StringComparison.OrdinalIgnoreCase)));
    }

    private static Dictionary<DeviceField, int> MapHeader(IXLWorksheet sheet, (DeviceField Field, string Key)[] columns)
    {
        var map = new Dictionary<DeviceField, int>();
        var header = sheet.Row(1);
        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        for (var c = 1; c <= lastColumn; c++)
        {
            var text = CellText(header.Cell(c));
            foreach (var (field, key) in columns)
            {
                if (!map.ContainsKey(field)
                    && Languages.Any(lang => string.Equals(UiText.GetFor(key, lang), text, StringComparison.OrdinalIgnoreCase)))
                {
                    map[field] = c;
                    break;
                }
            }
        }

        return map;
    }

    private static void RequireColumn(
        Dictionary<DeviceField, int> map, DeviceField field, (DeviceField Field, string Key)[] columns, IXLWorksheet sheet, List<WorkbookProblem> problems)
    {
        if (!map.ContainsKey(field))
        {
            var key = columns.First(c => c.Field == field).Key;
            problems.Add(new WorkbookProblem(WorkbookIssue.ColumnMissing, $"{sheet.Name}: {UiText.Get(key)}"));
        }
    }

    /// <summary>Các dòng dữ liệu (bỏ dòng tiêu đề và dòng trống ở mọi cột đã nhận).</summary>
    private static IEnumerable<(int Row, Dictionary<DeviceField, string?> Cells)> DataRows(IXLWorksheet sheet, Dictionary<DeviceField, int> map)
    {
        var last = sheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var r = 2; r <= last; r++)
        {
            var row = sheet.Row(r);
            var cells = new Dictionary<DeviceField, string?>();
            var any = false;
            foreach (var (field, column) in map)
            {
                var text = CellText(row.Cell(column));
                cells[field] = text;
                any |= text.Length > 0;
            }

            if (any)
            {
                yield return (r, cells);
            }
        }
    }

    private static DeviceImportRow ReadDevice(int row, Dictionary<DeviceField, string?> cells)
    {
        var problems = new List<DeviceProblem>();
        return new DeviceImportRow(
            Row: row,
            Name: Text(cells, DeviceField.Name),
            ProfileId: Text(cells, DeviceField.Profile),
            Host: Text(cells, DeviceField.Host),
            Port: Number(cells, DeviceField.Port, problems),
            UnitId: Number(cells, DeviceField.UnitId, problems),
            // "Local" = site Local (GD-05f) — như ô trống, không tạo site tên "Local"
            SiteName: Text(cells, DeviceField.Site) is { } siteText && Pages.SitePicker.IsLocalName(siteText) ? string.Empty : Text(cells, DeviceField.Site),
            Enabled: YesNo(cells, DeviceField.Enabled, problems),
            PollIntervalMs: Number(cells, DeviceField.PollInterval, problems),
            Note: Text(cells, DeviceField.Note),
            Problems: problems);
    }

    private static ChannelImportRow ReadChannel(int row, Dictionary<DeviceField, string?> cells)
    {
        var problems = new List<DeviceProblem>();
        var kindText = Text(cells, DeviceField.ChannelKind) ?? string.Empty;
        var kind = ChannelKind.DigitalInput;
        if (string.Equals(kindText, "DO", StringComparison.OrdinalIgnoreCase))
        {
            kind = ChannelKind.DigitalOutput;
        }
        else if (!string.Equals(kindText, "DI", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add(new DeviceProblem(DeviceIssue.ValueInvalid, DeviceField.ChannelKind));
        }

        var index = Number(cells, DeviceField.ChannelIndex, problems);
        if (index is null && !problems.Any(p => p.Field == DeviceField.ChannelIndex))
        {
            problems.Add(new DeviceProblem(DeviceIssue.ValueInvalid, DeviceField.ChannelIndex));
        }

        ContactType? contact = null;
        var contactText = Text(cells, DeviceField.Contact);
        if (!string.IsNullOrEmpty(contactText))
        {
            if (string.Equals(contactText, "NO", StringComparison.OrdinalIgnoreCase))
            {
                contact = ContactType.NormallyOpen;
            }
            else if (string.Equals(contactText, "NC", StringComparison.OrdinalIgnoreCase))
            {
                contact = ContactType.NormallyClosed;
            }
            else
            {
                problems.Add(new DeviceProblem(DeviceIssue.ValueInvalid, DeviceField.Contact));
            }
        }

        return new ChannelImportRow(
            Row: row,
            DeviceHost: Text(cells, DeviceField.Host) ?? string.Empty,
            DevicePort: Number(cells, DeviceField.Port, problems),
            DeviceUnitId: Number(cells, DeviceField.UnitId, problems),
            Kind: kind,
            Index: index ?? 0,
            Name: Text(cells, DeviceField.Name),
            Contact: contact,
            Problems: problems);
    }

    /// <summary>Cột không có ⇒ null; ô trống trong cột có mặt ⇒ chuỗi rỗng (xoá giá trị).</summary>
    private static string? Text(Dictionary<DeviceField, string?> cells, DeviceField field) =>
        cells.TryGetValue(field, out var value) ? value ?? string.Empty : null;

    /// <summary>Cột không có hoặc ô trống ⇒ null (giữ / mặc định); không phải số nguyên ⇒ lỗi.</summary>
    private static int? Number(Dictionary<DeviceField, string?> cells, DeviceField field, List<DeviceProblem> problems)
    {
        var text = Text(cells, field);
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        problems.Add(new DeviceProblem(DeviceIssue.ValueInvalid, field));
        return null;
    }

    private static bool? YesNo(Dictionary<DeviceField, string?> cells, DeviceField field, List<DeviceProblem> problems)
    {
        var text = Text(cells, field);
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (Matches(text, "Xlsx_Yes") || text is "1" || text.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (Matches(text, "Xlsx_No") || text is "0" || text.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        problems.Add(new DeviceProblem(DeviceIssue.ValueInvalid, field));
        return null;
    }

    private static bool Matches(string text, string key) =>
        Languages.Any(lang => string.Equals(UiText.GetFor(key, lang), text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Chữ của ô (số nguyên không có phần thập phân, ô trống = rỗng) — dùng chung cho tệp Excel khác (camera, CAM-07).</summary>
    internal static string CellText(IXLCell cell)
    {
        var value = cell.Value;
        if (value.IsBlank)
        {
            return string.Empty;
        }

        if (value.IsNumber)
        {
            var number = value.GetNumber();
            return number == Math.Floor(number) && Math.Abs(number) < 1e15
                ? ((long)number).ToString(CultureInfo.InvariantCulture)
                : number.ToString(CultureInfo.InvariantCulture);
        }

        if (value.IsBoolean)
        {
            return value.GetBoolean() ? "TRUE" : "FALSE";
        }

        if (value.IsText)
        {
            return value.GetText().Trim();
        }

        return cell.GetFormattedString().Trim();
    }
}
