using System.Globalization;
using ClosedXML.Excel;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Devices;
using CmsAlarmNext.Server.Ui.Localization;

namespace CmsAlarmNext.Server.Ui.Cameras;

public enum CameraWorkbookIssue
{
    Empty,
    ColumnMissing,
    TooManyRows,

    /// <summary>Tệp có cột mật khẩu: không đọc — người dùng phải biết mật khẩu không được nhập từ Excel.</summary>
    PasswordColumn,
}

public sealed record CameraWorkbookProblem(CameraWorkbookIssue Issue, string Detail);

public sealed record CameraWorkbookResult(IReadOnlyList<CameraImportRow> Rows, IReadOnlyList<CameraWorkbookProblem> Problems)
{
    public bool Succeeded => Problems.Count == 0;
}

/// <summary>
/// Tệp Excel nhập / xuất camera (CAM-07): một sheet, tiêu đề cột tiếng Việt hoặc tiếng Anh (đọc nhận cả hai, ghi theo ngôn ngữ chọn). Chỉ đổi tệp ↔ dòng; kiểm tra và áp dụng do
/// lõi làm. <b>Không có mật khẩu, không có link kèm tài khoản.</b> Cột không có trong tệp ⇒ trường null (camera cũ giữ nguyên).
/// </summary>
public static class CameraWorkbook
{
    public const int MaxRows = 10_000;

    /// <summary>Thứ tự cột khi xuất. Khoá tiêu đề riêng (không dùng nhãn màn hình): đổi chữ trên màn hình không làm tệp cũ không đọc được.</summary>
    private static readonly CameraField[] Columns =
    [
        CameraField.Name, CameraField.Type, CameraField.VmsServer, CameraField.VmsChannel, CameraField.Host, CameraField.Port, CameraField.Channel,
        CameraField.MainUrl, CameraField.SubUrl, CameraField.Username, CameraField.Site, CameraField.Enabled, CameraField.Note,
    ];

    private static readonly CultureInfo[] Languages = [UiText.Vietnamese, UiText.English];

    /// <param name="sites">Danh mục site — cột Site ghi tên site.</param>
    public static void Write(
        Stream output, IEnumerable<Camera> cameras, IReadOnlyDictionary<Guid, VmsServer> servers, IEnumerable<DeviceSite> sites, CultureInfo language)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentNullException.ThrowIfNull(servers);
        var siteNames = sites.ToDictionary(s => s.Id, s => s.Name);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(UiText.GetFor("XlsxCam_Sheet", language));
        for (var i = 0; i < Columns.Length; i++)
        {
            var header = sheet.Cell(1, i + 1);
            header.Value = UiText.GetFor("XlsxCam_" + Columns[i], language);
            header.Style.Font.Bold = true;
            sheet.Column(i + 1).Width = 18;
        }

        sheet.SheetView.FreezeRows(1);
        var row = 2;
        foreach (var camera in cameras.Where(c => !c.Deleted))
        {
            var values = Values(camera.Settings, servers, siteNames, language);
            for (var i = 0; i < Columns.Length; i++)
            {
                if (values.TryGetValue(Columns[i], out var value))
                {
                    sheet.Cell(row, i + 1).Value = value;
                }
            }

            row++;
        }

        workbook.SaveAs(output);
    }

    /// <param name="localName">Tên hiện tại của site Local (GD-05g): ô Site ghi tên này hoặc "Local" ⇒ Local.</param>
    public static CameraWorkbookResult Read(Stream input, IReadOnlyList<DeviceSite> sites, string? localName = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(sites);
        using var workbook = new XLWorkbook(input);
        var sheet = FindSheet(workbook);
        if (sheet is null)
        {
            return Failed(CameraWorkbookIssue.Empty, string.Empty);
        }

        var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        var headers = Enumerable.Range(1, lastColumn).ToDictionary(c => c, c => DeviceWorkbook.CellText(sheet.Cell(1, c)));
        if (headers.Values.FirstOrDefault(h => Matches(h, "XlsxCam_Password")) is { } passwordHeader)
        {
            return Failed(CameraWorkbookIssue.PasswordColumn, passwordHeader);
        }

        var map = new Dictionary<CameraField, int>();
        foreach (var (column, header) in headers)
        {
            foreach (var field in Columns.Where(f => !map.ContainsKey(f) && Matches(header, "XlsxCam_" + f)))
            {
                map[field] = column;
                break;
            }
        }

        if (!map.ContainsKey(CameraField.Type))
        {
            return Failed(CameraWorkbookIssue.ColumnMissing, UiText.Get("XlsxCam_Type"));
        }

        var rows = new List<CameraImportRow>();
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
        for (var r = 2; r <= lastRow; r++)
        {
            var cells = map.ToDictionary(m => m.Key, m => DeviceWorkbook.CellText(sheet.Cell(r, m.Value)));
            if (cells.Values.All(v => v.Length == 0))
            {
                continue;
            }

            if (rows.Count == MaxRows)
            {
                return Failed(CameraWorkbookIssue.TooManyRows, MaxRows.ToString(CultureInfo.InvariantCulture));
            }

            rows.Add(ReadRow(r, cells, sites, localName));
        }

        return new CameraWorkbookResult(rows, []);
    }

    private static CameraWorkbookResult Failed(CameraWorkbookIssue issue, string detail) => new([], [new CameraWorkbookProblem(issue, detail)]);

    private static Dictionary<CameraField, XLCellValue> Values(
        CameraDraft settings, IReadOnlyDictionary<Guid, VmsServer> servers, Dictionary<Guid, string> siteNames, CultureInfo language)
    {
        var values = new Dictionary<CameraField, XLCellValue>
        {
            [CameraField.Name] = settings.Name,
            [CameraField.Type] = UiText.GetFor("CamType_" + settings.Type, language),
            [CameraField.Username] = settings.Username,
            [CameraField.Site] = settings.SiteId is { } siteId && siteNames.TryGetValue(siteId, out var siteName) ? siteName : string.Empty,
            [CameraField.Enabled] = UiText.GetFor(settings.Enabled ? "Xlsx_Yes" : "Xlsx_No", language),
            [CameraField.Note] = settings.Note,
        };
        switch (settings.Connection)
        {
            case VmsProConnection vms:
                // Địa chỉ:cổng là duy nhất (tên máy chủ có thể trùng)
                values[CameraField.VmsServer] = servers.TryGetValue(vms.ServerId, out var server) ? CameraFormat.ServerAddress(server.Settings) : string.Empty;
                values[CameraField.VmsChannel] = vms.ChannelId.ToString("D");
                break;
            case VendorConnection vendor:
                values[CameraField.Host] = vendor.Host;
                values[CameraField.Port] = vendor.RtspPort;
                values[CameraField.Channel] = vendor.Channel;
                break;
            case CustomRtspConnection custom:
                values[CameraField.MainUrl] = SafeUrl(custom.MainUrl);
                values[CameraField.SubUrl] = SafeUrl(custom.SubUrl ?? string.Empty);
                break;
        }

        return values;
    }

    /// <summary>
    /// Link không có tài khoản (dữ liệu hợp lệ vốn không có; chặn thêm một lớp trước khi ra tệp). Link không đọc được theo luật — kể cả link có mật khẩu trong đường dẫn — thì
    /// bỏ trống: che <c>user:pass@</c> chưa đủ.
    /// </summary>
    private static string SafeUrl(string url) => RtspUrls.TryParse(url, out var parsed, out _) ? parsed!.Url : string.Empty;

    private static CameraImportRow ReadRow(int row, Dictionary<CameraField, string> cells, IReadOnlyList<DeviceSite> sites, string? localName)
    {
        var problems = new List<CameraProblem>();
        string? Text(CameraField field) => cells.TryGetValue(field, out var value) ? value : null;
        void Invalid(CameraField field) => problems.Add(new CameraProblem(CameraIssue.ValueInvalid, field));

        int? Number(CameraField field)
        {
            if (Text(field) is not { Length: > 0 } text)
            {
                return null;
            }

            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }

            Invalid(field);
            return null;
        }

        CameraType? type = null;
        foreach (var candidate in Enum.GetValues<CameraType>())
        {
            var text = Text(CameraField.Type) ?? string.Empty;
            if (Matches(text, "CamType_" + candidate) || string.Equals(text, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                type = candidate;
                break;
            }
        }

        if (type is null)
        {
            Invalid(CameraField.Type);
        }

        Guid? channel = null;
        if (type == CameraType.VmsPro && Text(CameraField.VmsChannel) is { Length: > 0 } channelText)
        {
            if (Guid.TryParse(channelText, out var parsed))
            {
                channel = parsed;
            }
            else
            {
                Invalid(CameraField.VmsChannel);
            }
        }

        bool? enabled = null;
        if (Text(CameraField.Enabled) is { Length: > 0 } enabledText)
        {
            if (Matches(enabledText, "Xlsx_Yes") || enabledText is "1" || enabledText.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
            {
                enabled = true;
            }
            else if (Matches(enabledText, "Xlsx_No") || enabledText is "0" || enabledText.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
            {
                enabled = false;
            }
            else
            {
                Invalid(CameraField.Enabled);
            }
        }

        // Site phải có sẵn: tạo site là quyền và giao dịch của danh mục thiết bị, không làm kèm được trong một lần lưu camera
        CameraSiteChange? site = null;
        if (Text(CameraField.Site) is { } rawSite)
        {
            // "Local" = site Local (GD-05f) — như ô trống
            var siteText = Pages.SitePicker.IsLocalName(rawSite, localName) ? string.Empty : rawSite;
            var found = siteText.Length == 0 ? null : sites.FirstOrDefault(s => DeviceSite.SameName(s.Name, siteText));
            if (siteText.Length > 0 && found is null)
            {
                problems.Add(new CameraProblem(CameraIssue.SiteNotFound, CameraField.Site));
            }

            site = new CameraSiteChange(found?.Id);
        }

        return new CameraImportRow(
            row, Text(CameraField.Name), type, Text(CameraField.VmsServer), channel, Text(CameraField.Host), Number(CameraField.Port), Number(CameraField.Channel),
            Text(CameraField.MainUrl), Text(CameraField.SubUrl), Text(CameraField.Username), site, enabled, Text(CameraField.Note), problems);
    }

    private static IXLWorksheet? FindSheet(XLWorkbook workbook) =>
        workbook.Worksheets.FirstOrDefault(s => Matches(s.Name.Trim(), "XlsxCam_Sheet")) ?? workbook.Worksheets.FirstOrDefault();

    private static bool Matches(string text, string key) =>
        Languages.Any(language => string.Equals(UiText.GetFor(key, language), text, StringComparison.OrdinalIgnoreCase));
}
