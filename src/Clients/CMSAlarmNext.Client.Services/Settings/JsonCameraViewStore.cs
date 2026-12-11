using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
namespace CMSAlarmNext.Client.Services.Settings;

public sealed class JsonCameraViewStore(string directory) : ICameraViewStore
{
    private string PathFor(string account) => Path.Combine(directory,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account))) + ".json");
    public IReadOnlyList<SavedCameraView> Load(string account)
    {
        var path = PathFor(account);
        return File.Exists(path) ? JsonSerializer.Deserialize<SavedCameraView[]>(File.ReadAllText(path)) ?? [] : [];
    }
    public void Save(string account, IReadOnlyList<SavedCameraView> views)
    {
        Directory.CreateDirectory(directory);
        var path = PathFor(account);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(views));
        File.Move(temp, path, true);
    }
}
