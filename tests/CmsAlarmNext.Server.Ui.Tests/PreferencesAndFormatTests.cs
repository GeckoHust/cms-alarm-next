using CmsAlarmNext.Server.Ui.Data;
using CmsAlarmNext.Server.Ui.Localization;
using CmsAlarmNext.Server.Ui.Preferences;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class PreferencesStoreTests
{
    [Fact]
    public void Missing_file_gives_default()
    {
        using var temp = new TempDirectory();
        var store = new JsonUiPreferencesStore(temp.File("none.json"));

        Assert.Equal(UiPreferences.Default, store.Load());
    }

    [Fact]
    public void Save_then_load_round_trips_and_creates_the_folder()
    {
        using var temp = new TempDirectory();
        var store = new JsonUiPreferencesStore(Path.Combine(temp.Path, "sub", "server-ui.json"));

        store.Save(new UiPreferences("en"));

        Assert.Equal("en", store.Load().Language);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("{\"Language\": \"\"}")]
    public void Corrupt_or_empty_file_gives_default(string content)
    {
        using var temp = new TempDirectory();
        var path = temp.File("server-ui.json");
        File.WriteAllText(path, content);

        Assert.Equal(UiPreferences.Default, new JsonUiPreferencesStore(path).Load());
    }

    [Fact]
    public void Default_location_is_per_user_not_ProgramData()
    {
        var path = JsonUiPreferencesStore.DefaultFilePath;
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

        Assert.StartsWith(localAppData, path, StringComparison.OrdinalIgnoreCase);
        Assert.False(path.StartsWith(programData, StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class UiFormatTests : IDisposable
{
    public void Dispose() => UiText.SetCulture(UiText.Vietnamese);

    [Fact]
    public void Duration_is_formatted_per_language()
    {
        var value = new TimeSpan(1, 2, 3, 0);

        UiText.SetCulture(UiText.Vietnamese);
        Assert.Equal("1 ngày 2 giờ 3 phút", UiFormat.Duration(value));
        Assert.Equal("2 giờ 3 phút", UiFormat.Duration(new TimeSpan(2, 3, 0)));
        Assert.Equal("0 phút", UiFormat.Duration(TimeSpan.FromSeconds(-5)));

        UiText.SetCulture(UiText.English);
        Assert.Equal("1 d 2 h 3 min", UiFormat.Duration(value));
    }

    [Fact]
    public void Every_enum_value_has_text()
    {
        UiText.ResetMissingKeys();
        foreach (var language in new[] { UiText.Vietnamese, UiText.English })
        {
            UiText.SetCulture(language);
            foreach (var v in Enum.GetValues<HealthState>())
            {
                UiFormat.Health(v);
            }

            foreach (var v in Enum.GetValues<ServerRole>())
            {
                UiFormat.Role(v);
            }

            foreach (var v in Enum.GetValues<HostRunMode>())
            {
                UiFormat.RunMode(v);
            }

            foreach (var v in Enum.GetValues<UiLogLevel>())
            {
                UiFormat.LogLevel(v);
            }

            foreach (var v in Enum.GetValues<AuditSource>())
            {
                UiFormat.AuditSourceName(v);
            }
        }

        Assert.Empty(UiText.MissingKeys);
    }
}
