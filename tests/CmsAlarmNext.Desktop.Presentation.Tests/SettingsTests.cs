using System.Text.RegularExpressions;
using CmsAlarmNext.Desktop.Presentation.Appearance;
using CmsAlarmNext.Desktop.Presentation.Settings;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public partial class BackgroundThemesTests
{
    [Fact]
    public void Navy_is_default_and_listed_first()
    {
        Assert.Same(BackgroundThemes.Navy, BackgroundThemes.Default);
        Assert.Same(BackgroundThemes.Navy, BackgroundThemes.All[0]);
        Assert.Equal("navy", ClientPreferences.Default.BackgroundTheme);
    }

    [Fact]
    public void Catalog_has_the_five_vms_presets_with_unique_keys()
    {
        Assert.Equal(new[] { "navy", "charcoal", "amoled", "slate", "plum" }, BackgroundThemes.All.Select(t => t.Key));
        Assert.Equal(BackgroundThemes.All.Count, BackgroundThemes.All.Select(t => t.NameKey).Distinct().Count());
    }

    [Fact]
    public void Every_color_is_rrggbb()
    {
        var colors = BackgroundThemes.All.SelectMany(t => new[] { t.Primary, t.Secondary, t.Sidebar, t.Deepest, t.Border });

        Assert.All(colors, c => Assert.Matches(HexColor(), c));
    }

    [Theory]
    [InlineData("navy", "navy")]
    [InlineData("SLATE", "slate")]
    [InlineData("Plum", "plum")]
    public void Find_ignores_case(string key, string expected)
    {
        Assert.Equal(expected, BackgroundThemes.Find(key)?.Key);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pink")]
    public void Find_unknown_gives_null(string? key)
    {
        Assert.Null(BackgroundThemes.Find(key));
    }

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex HexColor();
}

public sealed class SettingsViewModelTests : IDisposable
{
    private readonly FakeLocalizer _localizer = new();
    private readonly FakeThemeService _theme = new();
    private readonly FakePreferences _preferences = new();
    private readonly SettingsViewModel _vm;

    public SettingsViewModelTests()
    {
        _theme.Apply(BackgroundThemes.Charcoal);
        _theme.Applied.Clear();
        _vm = new SettingsViewModel(_localizer, _theme, _preferences);
    }

    [Fact]
    public void Opens_with_current_language_and_theme_selected()
    {
        Assert.Equal(Languages.Vietnamese, _vm.SelectedLanguage.Value);
        Assert.Same(BackgroundThemes.Charcoal, _vm.SelectedTheme.Value);
        Assert.Equal("[vi] Theme_Navy", _vm.ThemeOptions[0].Name);
        Assert.Equal("[vi] Language_English", _vm.LanguageOptions[1].Name);
        Assert.Empty(_theme.Applied);
    }

    [Fact]
    public void Selecting_theme_applies_immediately_without_saving()
    {
        _vm.SelectedTheme = Option(BackgroundThemes.Amoled);

        Assert.Equal(new[] { BackgroundThemes.Amoled }, _theme.Applied);
        Assert.Equal(0, _preferences.SaveCount);
    }

    [Fact]
    public void Selecting_language_switches_localizer_and_renames_options()
    {
        _vm.SelectedLanguage = _vm.LanguageOptions.Single(o => o.Value == Languages.English);

        Assert.Equal(Languages.English, _localizer.Language);
        Assert.Equal("[en] Theme_Navy", _vm.ThemeOptions[0].Name);
        Assert.Equal(0, _preferences.SaveCount);
    }

    [Fact]
    public void Save_writes_both_choices_once_and_raises_saved()
    {
        var saved = 0;
        _vm.Saved += (_, _) => saved++;
        _vm.SelectedTheme = Option(BackgroundThemes.Slate);
        _vm.SelectedLanguage = _vm.LanguageOptions.Single(o => o.Value == Languages.English);

        _vm.SaveCommand.Execute(null);
        _vm.SaveCommand.Execute(null);

        Assert.Equal(1, saved);
        Assert.Equal(1, _preferences.SaveCount);
        Assert.Equal("slate", _preferences.Current.BackgroundTheme);
        Assert.Equal(Languages.English, _preferences.Current.Language);
    }

    [Fact]
    public void Cancel_restores_original_theme_and_language_without_saving()
    {
        _vm.SelectedTheme = Option(BackgroundThemes.Plum);
        _vm.SelectedLanguage = _vm.LanguageOptions.Single(o => o.Value == Languages.English);

        _vm.Cancel();

        Assert.Equal(BackgroundThemes.Charcoal, _theme.Current);
        Assert.Equal(Languages.Vietnamese, _localizer.Language);
        Assert.Equal(0, _preferences.SaveCount);
    }

    [Fact]
    public void Cancel_without_changes_applies_nothing()
    {
        _vm.Cancel();

        Assert.Empty(_theme.Applied);
        Assert.Equal(Languages.Vietnamese, _localizer.Language);
    }

    [Fact]
    public void Cancel_after_save_keeps_saved_choice()
    {
        _vm.SelectedTheme = Option(BackgroundThemes.Slate);
        _vm.SaveCommand.Execute(null);

        _vm.Cancel();

        Assert.Equal(BackgroundThemes.Slate, _theme.Current);
        Assert.Equal("slate", _preferences.Current.BackgroundTheme);
    }

    [Fact]
    public void Null_selection_from_view_is_ignored()
    {
        _vm.SelectedTheme = null!;

        Assert.Same(BackgroundThemes.Charcoal, _vm.SelectedTheme.Value);
        Assert.Empty(_theme.Applied);
    }

    [Fact]
    public void Dispose_releases_localizer()
    {
        var before = _localizer.SubscriberCount;

        _vm.Dispose();

        Assert.Equal(before - 1, _localizer.SubscriberCount);
    }

    public void Dispose() => _vm.Dispose();

    private SettingsOption<BackgroundTheme> Option(BackgroundTheme theme) => _vm.ThemeOptions.Single(o => o.Value == theme);
}
