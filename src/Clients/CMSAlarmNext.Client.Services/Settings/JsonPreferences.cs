using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CMSAlarmNext.Client.Presentation.Contracts;
namespace CMSAlarmNext.Client.Services.Settings;

public sealed class JsonPreferences(string directory, Action<string>? reportError = null) : IPreferences
{
    private string PathFor(string account) => Path.Combine(directory,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account))) + ".json");
    public ClientPreferences Load(string account)
    {
        try
        {
            var path = PathFor(account);
            return File.Exists(path) ? JsonSerializer.Deserialize<ClientPreferences>(File.ReadAllText(path)) ?? new() : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            reportError?.Invoke("Không đọc được tùy chọn Client V2: " + e.GetType().Name);
            return new();
        }
    }
    public void Save(string account, ClientPreferences preferences)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var path = PathFor(account);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(preferences));
            File.Move(temp, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            reportError?.Invoke("Không lưu được tùy chọn Client V2: " + e.GetType().Name);
        }
    }
}
