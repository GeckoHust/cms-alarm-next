using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Server.Ui.Controls;
using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Maps;
using CmsAlarmNext.Server.Ui.Theme;
using FontAwesome.Sharp;

namespace CmsAlarmNext.Server.Ui.Pages;

/// <summary>
/// Hộp "Cài đặt nền GIS" (GIS-03b, kế hoạch GIS 4.5): địa chỉ Map Server mặc định (lưu qua lõi theo <c>revision</c>), nút Kiểm tra, kiểu nền tối / sáng của máy này,
/// xoá bộ đệm nền. Địa chỉ không đổi thì Lưu chỉ đóng hộp (kiểu nền nơi gọi tự lưu). Hàm lưu trả null (huỷ đăng nhập) ⇒ hộp vẫn mở.
/// </summary>
internal sealed class MapGeoSettingsDialog : DeviceDialogBase
{
    private readonly MapGeoSettings _current;
    private readonly Func<string, Task<CatalogWriteResult<MapProblem>>?> _save;
    private readonly Func<string, CancellationToken, Task<string?>> _check;
    private readonly Func<int> _clearCache;
    private readonly FormGrid _form = new();
    private readonly TextBox _urlBox = UiGrid.Input(320);
    private readonly Label _hintLabel = UiGrid.Label();
    private readonly Button _checkButton = UiGrid.Button();
    private readonly Label _checkLabel = UiGrid.Label(secondary: false);
    private readonly RadioButton _darkBox = new() { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 6, 16, 0) };
    private readonly RadioButton _brightBox = new() { AutoSize = true, ForeColor = UiTheme.TextPrimary, Margin = new Padding(0, 6, 16, 0) };
    private readonly Button _clearButton = UiGrid.Button();
    private readonly Label _clearLabel = UiGrid.Label();
    private CancellationTokenSource? _checking;

    /// <param name="save">Lưu địa chỉ; null = huỷ đăng nhập, hộp vẫn mở.</param>
    /// <param name="check">Kiểm một địa chỉ: null = được, khác null = lý do (test thay bằng hàm giả — không gọi mạng).</param>
    /// <param name="clearCache">Xoá bộ đệm nền, trả số ô đã xoá trên đĩa.</param>
    public MapGeoSettingsDialog(
        MapGeoSettings current,
        bool bright,
        Func<string, Task<CatalogWriteResult<MapProblem>>?> save,
        Func<string, CancellationToken, Task<string?>> check,
        Func<int> clearCache,
        IUiErrorReporter errors)
        : base(errors, new Size(600, 360), compact: true)
    {
        _current = current;
        _save = save;
        _check = check;
        _clearCache = clearCache;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        UiIcons.Set(OkButton, IconChar.FloppyDisk);
        UiTheme.StyleSecondary(_checkButton);
        UiTheme.StyleSecondary(_clearButton);
        UiIcons.Set(_checkButton, IconChar.PlugCircleCheck);
        UiIcons.Set(_clearButton, IconChar.TrashCan);
        _urlBox.MaxLength = MapGeoSettings.MaxUrlLength;
        // Chưa cấu hình: gợi ý địa chỉ Map Server cài cùng máy
        _urlBox.Text = current.IsConfigured ? current.TileBaseUrl : MapGeoSettings.SuggestedUrl;
        (_darkBox.Checked, _brightBox.Checked) = (!bright, bright);
        _hintLabel.MaximumSize = new Size(440, 0);
        _checkLabel.MaximumSize = new Size(440, 0);
        _clearLabel.MaximumSize = new Size(440, 0);

        _form.Section("MapGeo_SecServer");
        _form.Row();
        _form.Field("MapGeo_Address", _urlBox, span: 3);
        _form.Row();
        _form.Full(_hintLabel);
        _form.Row();
        _form.Full(Flow(_checkButton, _checkLabel));
        _form.Section("MapGeo_SecMachine");
        _form.Row();
        _form.Field("MapGeo_Style", Flow(_darkBox, _brightBox), span: 3);
        _form.Row();
        _form.Full(Flow(_clearButton, _clearLabel));
        Body.Controls.Add(_form.Panel);

        AcceptButton = OkButton;
        _checkButton.Click += async (_, _) => await CheckAsync();
        _clearButton.Click += (_, _) => ClearCache();
        OkButton.Click += async (_, _) => await SaveAsync();
        Localize();
    }

    /// <summary>Kiểu nền sáng đã chọn (nơi gọi lưu vào sở thích máy).</summary>
    public bool Bright => _brightBox.Checked;

    internal TextBox UrlBox => _urlBox;

    internal RadioButton BrightBox => _brightBox;

    internal string CheckText => _checkLabel.Text;

    internal string ClearText => _clearLabel.Text;

    internal string ProblemText => ProblemLabel.Text;

    public override void Localize()
    {
        Text = UiText.Get("MapGeo_Title");
        _form.Localize();
        _hintLabel.Text = UiText.Format("MapGeo_AddressHint", MapGeoSettings.SuggestedUrl);
        _checkButton.Text = UiText.Get("MapGeo_Check");
        _darkBox.Text = UiText.Get("MapGeo_Dark");
        _brightBox.Text = UiText.Get("MapGeo_Bright");
        _clearButton.Text = UiText.Get("MapGeo_ClearCache");
        LocalizeButtons("Common_Save");
    }

    /// <summary>Nút Kiểm tra (test gọi thẳng). Không chặn giao diện; bấm lại thì huỷ lần trước.</summary>
    internal async Task CheckAsync()
    {
        _checking?.Cancel();
        _checking?.Dispose();
        var cancellation = new CancellationTokenSource();
        _checking = cancellation;
        var url = MapGeoSettings.NormalizeUrl(_urlBox.Text);
        if (url.Length == 0 || !MapGeoSettings.IsValidUrl(url))
        {
            _checkLabel.ForeColor = UiTheme.StatusTrouble;
            _checkLabel.Text = MapFormat.Problem(new MapProblem(MapIssue.TileUrlInvalid, MapField.TileServer));
            return;
        }

        _checkLabel.ForeColor = UiTheme.TextSecondary;
        _checkLabel.Text = UiText.Get("MapGeo_Checking");
        string? failure;
        try
        {
            failure = await _check(url, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        if (IsDisposed || cancellation.IsCancellationRequested)
        {
            return;
        }

        _checkLabel.ForeColor = failure is null ? UiTheme.StatusOk : UiTheme.StatusTrouble;
        _checkLabel.Text = failure is null ? UiText.Get("MapGeo_CheckOk") : UiText.Format("MapGeo_CheckFailed", url, failure);
        FitHeightToContent();
    }

    /// <summary>Nút Xoá bộ đệm nền (test gọi thẳng).</summary>
    internal void ClearCache()
    {
        try
        {
            _clearLabel.ForeColor = UiTheme.TextSecondary;
            _clearLabel.Text = UiText.Format("MapGeo_CacheCleared", UiFormat.Number(_clearCache()));
        }
        catch (Exception ex)
        {
            Errors.Report(UiText.Get("MapGeo_ClearCache"), ex);
            _clearLabel.ForeColor = UiTheme.StatusTrouble;
            _clearLabel.Text = ex.Message;
        }

        FitHeightToContent();
    }

    internal Task SaveAsync()
    {
        var url = MapGeoSettings.NormalizeUrl(_urlBox.Text);
        if (url == _current.TileBaseUrl)
        {
            // Địa chỉ không đổi: chỉ kiểu nền (của máy) — không ghi CSDL, không cần quyền ghi lõi
            DialogResult = DialogResult.OK;
            Close();
            return Task.CompletedTask;
        }

        return RunAsync(() => _save(url), r => r.Succeeded, r =>
        {
            ShowProblemLines(MapFormat.ProblemLines(r));
            FitHeightToContent();
        });
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitHeightToContent();
        ActiveControl = _urlBox;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Close() của hộp không modal đã giải phóng một lần; using gọi lần nữa
            _checking?.Cancel();
            _checking?.Dispose();
            _checking = null;
        }

        base.Dispose(disposing);
    }

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiTheme.CardBackground, Margin = Padding.Empty };
        panel.Controls.AddRange(controls);
        return panel;
    }
}

/// <summary>Kiểm Map Server: <c>/health</c> và <c>/vietnam.json</c> trả lời thành công trong 5 giây (kế hoạch GIS 4.5).</summary>
internal static class MapServerProbe
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <returns>null = được; khác null = lý do.</returns>
    public static async Task<string?> CheckAsync(string baseUrl, CancellationToken cancellationToken)
    {
        foreach (var path in new[] { "/health", "/vietnam.json" })
        {
            try
            {
                using var response = await Client.GetAsync(baseUrl + path, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return $"{path}: HTTP {(int)response.StatusCode}";
                }
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return $"{path}: {UiText.Get("MapGeo_Timeout")}";
            }
            catch (HttpRequestException ex)
            {
                return $"{path}: {ex.Message}";
            }
        }

        return null;
    }
}
