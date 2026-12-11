using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Presentation.Modules.Cameras;
namespace CMSAlarmNext.Client.Services.Mock;

// Danh mục giả cùng mã trạm với MockBackend; không URL, socket hoặc SDK media.
public sealed class MockCameraCatalog : ICameraCatalog
{
    public IReadOnlyList<CameraInfo> GetCameras() => Enumerable.Range(0, 48).Select(n => new CameraInfo(
        new Guid(20000 + n, 0, 0, new byte[8]), new Guid(n / 4, 0, 0, new byte[8]),
        $"CAM-{n + 1:00}", $"ST-{n / 4 + 1:00}",
        n % 11 == 5 ? LinkState.Offline : n % 13 == 7 ? LinkState.Unknown : LinkState.Online)).ToArray();
}