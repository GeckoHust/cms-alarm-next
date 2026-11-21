using System.Collections;
using System.Globalization;
using System.Resources;
using CmsAlarmNext.Server.Demo;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Security;
using CmsAlarmNext.Server.Ui.Shell;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class LocalizationTests
{
    private static readonly ResourceManager Resources =
        new("CmsAlarmNext.Server.Ui.Resources.Strings", typeof(UiText).Assembly);

    [Fact]
    public void Vietnamese_and_English_resources_have_the_same_keys_and_no_empty_values()
    {
        var vi = ReadSet(CultureInfo.InvariantCulture);
        var en = ReadSet(CultureInfo.GetCultureInfo("en-US"));

        Assert.NotEmpty(vi);
        Assert.Empty(vi.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(vi.Keys));
        Assert.DoesNotContain(vi, kv => string.IsNullOrWhiteSpace(kv.Value));
        Assert.DoesNotContain(en, kv => string.IsNullOrWhiteSpace(kv.Value));
    }

    [Fact]
    public void Format_placeholders_match_between_languages()
    {
        var vi = ReadSet(CultureInfo.InvariantCulture);
        var en = ReadSet(CultureInfo.GetCultureInfo("en-US"));
        foreach (var (key, value) in vi)
        {
            Assert.True(Placeholders(value).SetEquals(Placeholders(en[key])), $"Khoá {key}: tham số {{n}} khác nhau giữa VI và EN");
        }
    }

    [Fact]
    public void Every_page_shows_translated_text_in_both_languages()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var errors = new RecordingErrorReporter();
            var session = new AdminSession(demo.Services.Auth, errors);
            var context = new PageContext(demo.Services, session, new AdminGate(session), _ => { });
            var keys = UiText.AllKeys();
            UiText.ResetMissingKeys();

            foreach (var definition in PageCatalog.All)
            {
                UiText.SetCulture(UiText.Vietnamese);
                using var page = definition.Create(context);
                page.Localize();
                page.OnStatusSnapshot(demo.Services.Status.GetSnapshot());
                AssertNoRawKeys(page, keys, definition.Key + " (vi)");

                UiText.SetCulture(UiText.English);
                AssertNoRawKeys(page, keys, definition.Key + " (en)");
            }

            UiText.SetCulture(UiText.Vietnamese);
            Assert.Empty(UiText.MissingKeys);
        });
    }

    [Fact]
    public void Main_window_shows_translated_text_in_both_languages()
    {
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            var keys = UiText.AllKeys();
            UiText.ResetMissingKeys();
            UiText.SetCulture(UiText.Vietnamese);

            using (var form = new MainForm(demo.Services))
            {
                form.Localize();
                AssertNoRawKeys(form, keys, "MainForm (vi)");
                Assert.Equal(PageCatalog.All.Count, form.Pages.Count);

                UiText.SetCulture(UiText.English);
                AssertNoRawKeys(form, keys, "MainForm (en)");
                UiText.SetCulture(UiText.Vietnamese);
            }

            Assert.Empty(UiText.MissingKeys);
        });
    }

    [Fact]
    public void Main_window_localizes_its_pages_without_extra_calls()
    {
        // Lỗi đã gặp khi chạy thật: trang nhúng chưa được đổi chữ → tiêu đề thẻ, nhãn dòng để trống
        Sta.Run(() =>
        {
            using var temp = new TempDirectory();
            using var demo = DemoEnvironment.Create(preferencesPath: temp.File("prefs.json"), startBackgroundLog: false);
            UiText.SetCulture(UiText.Vietnamese);

            using var form = new MainForm(demo.Services);
            var texts = form.Pages.SelectMany(VisibleTexts).ToHashSet(StringComparer.Ordinal);

            Assert.Contains(UiText.Get("Card_Machine"), texts);
            Assert.Contains(UiText.Get("Machine_Os"), texts);
            Assert.Contains(UiText.Get("Role_DeviceGateway"), texts);
            Assert.Contains(UiText.Get("Log_TabProgram"), texts);
            Assert.Contains(UiText.Get("Dev_TabChannels"), texts);
        });
    }

    [Fact]
    public void Language_code_round_trips_and_unknown_code_falls_back_to_Vietnamese()
    {
        Assert.Equal(UiText.English, UiText.FromLanguageCode("en"));
        Assert.Equal(UiText.Vietnamese, UiText.FromLanguageCode("vi"));
        Assert.Equal(UiText.Vietnamese, UiText.FromLanguageCode(null));
        Assert.Equal(UiText.Vietnamese, UiText.FromLanguageCode("fr"));
    }

    private static Dictionary<string, string> ReadSet(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"Không có tệp chữ cho {culture.Name}");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);
    }

    private static HashSet<string> Placeholders(string value) =>
        System.Text.RegularExpressions.Regex.Matches(value, @"\{\d+[^}]*\}").Select(m => m.Value).ToHashSet();

    private static void AssertNoRawKeys(Control root, IReadOnlySet<string> keys, string where)
    {
        foreach (var text in VisibleTexts(root))
        {
            Assert.False(keys.Contains(text), $"{where}: chữ chưa dịch, đang hiện khoá '{text}'");
        }
    }

    private static IEnumerable<string> VisibleTexts(Control control)
    {
        if (!string.IsNullOrEmpty(control.Text))
        {
            yield return control.Text;
        }

        if (control is DataGridView grid)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                yield return column.HeaderText;
            }
        }

        if (control is ComboBox combo)
        {
            foreach (var item in combo.Items)
            {
                yield return item?.ToString() ?? string.Empty;
            }
        }

        if (control is TabControl tabs)
        {
            foreach (TabPage tab in tabs.TabPages)
            {
                yield return tab.Text;
            }
        }

        foreach (Control child in control.Controls)
        {
            foreach (var text in VisibleTexts(child))
            {
                yield return text;
            }
        }
    }
}
