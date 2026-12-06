using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CmsAlarmNext.Client.Sdk;
using CmsAlarmNext.Client.Sdk.Contracts;

namespace CmsAlarmNext.Desktop.Presentation.Tests;

public class ServerEndpointTests
{
    [Theory]
    [InlineData("http://192.168.1.10:5080", "http://192.168.1.10:5080/")]
    [InlineData("192.168.1.10:5080", "http://192.168.1.10:5080/")]
    [InlineData("  server-01  ", "http://server-01/")]
    [InlineData("https://cms.example.local/api", "https://cms.example.local/api/")]
    [InlineData("http://localhost:5080/", "http://localhost:5080/")]
    public void Accepts_http_addresses_and_adds_trailing_slash(string text, string expected)
    {
        Assert.True(ServerEndpoint.TryParse(text, out var address));
        Assert.Equal(expected, address.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ftp://server/")]
    [InlineData("file:///C:/temp")]
    [InlineData("http://server/?a=1")]
    [InlineData("http://server/#x")]
    [InlineData("http://")]
    public void Rejects_invalid_addresses(string? text)
    {
        Assert.False(ServerEndpoint.TryParse(text, out _));
    }
}

public sealed class PreferencesStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "cmsnext-prefs-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _errors = [];

    private string PathOf => Path.Combine(_directory, "desktop.json");

    [Fact]
    public void Missing_file_gives_defaults_without_error()
    {
        var store = Create();

        Assert.Equal(ClientPreferences.Default, store.Current);
        Assert.Empty(_errors);
        Assert.False(File.Exists(PathOf));
    }

    [Fact]
    public void Update_is_saved_and_read_back()
    {
        Create().Update(p => p with { Language = Languages.English, ServerAddress = "http://10.0.0.5:5080/" });

        var reopened = Create();

        Assert.Equal(Languages.English, reopened.Current.Language);
        Assert.Equal("http://10.0.0.5:5080/", reopened.Current.ServerAddress);
        Assert.False(File.Exists(PathOf + ".tmp"));
        Assert.Empty(_errors);
    }

    [Fact]
    public void Corrupt_file_gives_defaults_and_reports_error()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf, "{ không phải JSON");

        var store = Create();

        Assert.Equal(ClientPreferences.Default, store.Current);
        Assert.Single(_errors);
    }

    [Fact]
    public void Unknown_language_in_file_falls_back_to_vietnamese()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf, """{ "language": "fr", "serverAddress": "http://a/" }""");

        var store = Create();

        Assert.Equal(Languages.Vietnamese, store.Current.Language);
        Assert.Equal("http://a/", store.Current.ServerAddress);
    }

    [Fact]
    public void Map_settings_round_trip_and_a_bad_map_server_address_falls_back_to_the_server()
    {
        var store = Create();
        var changes = 0;
        store.Changed += (_, _) => changes++;
        store.Update(p => p with { MapBrightTiles = true, MapServerUrl = "http://maps.local:15020" });
        store.Update(p => p with { MapBrightTiles = true });   // không đổi ⇒ không báo

        Assert.Equal(1, changes);
        var reread = Create().Current;
        Assert.True(reread.MapBrightTiles);
        Assert.Equal("http://maps.local:15020", reread.MapServerUrl);
        Assert.Empty(_errors);

        File.WriteAllText(PathOf, """{ "mapServerUrl": "maps.local:15020" }""");
        Assert.Null(Create().Current.MapServerUrl);
        Assert.Single(_errors);

        File.WriteAllText(PathOf, """{ "mapServerUrl": " http://maps.local/ " }""");
        Assert.Equal("http://maps.local", Create().Current.MapServerUrl);
        Assert.Single(_errors);   // chỉ chuẩn hoá, không báo lỗi
    }

    [Fact]
    public void Old_file_without_background_theme_gets_navy()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf, """{ "language": "en" }""");

        var store = Create();

        Assert.Equal("navy", store.Current.BackgroundTheme);
        Assert.Equal(Languages.English, store.Current.Language);
        Assert.Empty(_errors);
    }

    [Theory]
    [InlineData("""{ "backgroundTheme": "pink" }""")]
    [InlineData("""{ "backgroundTheme": "" }""")]
    [InlineData("""{ "backgroundTheme": null }""")]
    public void Unknown_background_theme_falls_back_to_navy_and_reports(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf, json);

        var store = Create();

        Assert.Equal("navy", store.Current.BackgroundTheme);
        Assert.Single(_errors);
    }

    [Fact]
    public void Background_theme_key_is_normalized_and_round_trips()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PathOf, """{ "backgroundTheme": "SLATE" }""");
        Assert.Equal("slate", Create().Current.BackgroundTheme);

        Create().Update(p => p with { BackgroundTheme = "plum" });

        Assert.Equal("plum", Create().Current.BackgroundTheme);
        Assert.Contains("\"backgroundTheme\": \"plum\"", File.ReadAllText(PathOf), StringComparison.Ordinal);
        Assert.Empty(_errors);
    }

    [Fact]
    public void Same_value_does_not_rewrite_file()
    {
        var store = Create();

        store.Update(p => p);

        Assert.False(File.Exists(PathOf));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private JsonPreferencesStore Create() => new(PathOf, (message, _) => _errors.Add(message));
}

/// <summary>Luật phụ thuộc client (CLAUDE.md): Presentation / Sdk không biết WPF, lõi Server hay dữ liệu giả.</summary>
public class DependencyTests
{
    private static readonly string[] Forbidden =
    [
        "PresentationFramework",
        "PresentationCore",
        "WindowsBase",
        "System.Xaml",
        "CmsAlarmNext.Core",
        "CmsAlarmNext.Infrastructure",
        "CmsAlarmNext.Server",
        "CmsAlarmNext.DeviceGateway",
        "CmsAlarmNext.Client.Sdk.Fake",
    ];

    public static TheoryData<string> Assemblies => new() { "Presentation", "Sdk" };

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Assembly_does_not_reference_forbidden_assemblies(string which)
    {
        var assembly = which == "Presentation" ? typeof(LoginViewModel).Assembly : typeof(IMonitorFeed).Assembly;

        var bad = assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => Forbidden.Any(f => name == f || name.StartsWith(f + ".", StringComparison.Ordinal)))
            .ToList();

        Assert.Empty(bad);
    }

    [Theory]
    [InlineData("CmsAlarmNext.Desktop.Presentation")]
    [InlineData("CmsAlarmNext.Client.Sdk")]
    public void Project_file_does_not_reference_wpf_or_fake(string project)
    {
        // Tham chiếu chưa dùng tới không hiện trong assembly — kiểm thêm ở tệp project.
        var text = File.ReadAllText(RepoPaths.Combine("src", "Clients", project, project + ".csproj"));

        Assert.DoesNotContain("UseWPF", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Client.Sdk.Fake", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CmsAlarmNext.Core", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CmsAlarmNext.Infrastructure", text, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Chữ hiển thị: bộ VI và EN cùng khoá, không rỗng, mọi khoá dùng trong code / XAML đều có.</summary>
public partial class ResxParityTests
{
    private static readonly string ResourceDirectory = RepoPaths.Combine("src", "Clients", "CmsAlarmNext.Desktop", "Resources");

    [Fact]
    public void Vietnamese_and_english_have_same_keys()
    {
        var vi = Load("Strings.resx");
        var en = Load("Strings.en-US.resx");

        Assert.Empty(vi.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(vi.Keys));
    }

    [Theory]
    [InlineData("Strings.resx")]
    [InlineData("Strings.en-US.resx")]
    public void No_empty_values(string file)
    {
        Assert.Empty(Load(file).Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key));
    }

    [Fact]
    public void Every_event_code_has_text()
    {
        var keys = Load("Strings.resx").Keys;
        var codes = typeof(EventCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!);

        var missing = codes.Select(code => "Event_" + code).Except(keys).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Every_key_used_in_code_and_xaml_exists()
    {
        var keys = Load("Strings.resx").Keys.ToHashSet(StringComparer.Ordinal);
        var clients = RepoPaths.Combine("src", "Clients");
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(clients, "*.xaml", SearchOption.AllDirectories).Where(NotBuildOutput))
        {
            used.UnionWith(XamlKey().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value));
        }

        foreach (var file in Directory.EnumerateFiles(clients, "*.cs", SearchOption.AllDirectories)
                     .Where(NotBuildOutput)
                     .Where(f => !f.Contains("Client.Sdk", StringComparison.Ordinal)))
        {
            used.UnionWith(CodeKey().Matches(File.ReadAllText(file)).Select(m => m.Groups[1].Value));
        }

        Assert.NotEmpty(used);
        Assert.Empty(used.Where(key => !keys.Contains(key)).Order());
    }

    private static bool NotBuildOutput(string path) =>
        !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static Dictionary<string, string> Load(string file) =>
        XDocument.Load(Path.Combine(ResourceDirectory, file))
            .Root!
            .Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty, StringComparer.Ordinal);

    // {Binding [Khoa], Source={StaticResource Loc}}
    [GeneratedRegex(@"Binding \[([A-Za-z]+_[A-Za-z_]+)\]")]
    private static partial Regex XamlKey();

    // localizer["Khoa"], DisplayFormat.Format(..., "Khoa", ...), SetError("Khoa")…
    [GeneratedRegex("\"([A-Z][A-Za-z]+_[A-Za-z][A-Za-z_]*)\"")]
    private static partial Regex CodeKey();
}
