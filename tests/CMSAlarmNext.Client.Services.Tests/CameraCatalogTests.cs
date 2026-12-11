using CMSAlarmNext.Client.Services.Mock;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Services.Tests;
public class CameraCatalogTests
{
    [Fact] public void View_store_persists_by_account_and_reports_corruption()
    {
        var dir = Path.Combine(Path.GetTempPath(), "CMSAlarmNext-MockViews-" + Guid.NewGuid().ToString("N"));
        var store = new CMSAlarmNext.Client.Services.Settings.JsonCameraViewStore(dir);
        var view = new CMSAlarmNext.Client.Presentation.Modules.Cameras.SavedCameraView(Guid.NewGuid(), "Gate", 4, [Guid.NewGuid(), null, null, null]);
        store.Save("../operator", [view]);
        var saved = Assert.Single(new CMSAlarmNext.Client.Services.Settings.JsonCameraViewStore(dir).Load("../operator"));
        Assert.Equal(view.Id, saved.Id); Assert.Equal(view.CameraIds, saved.CameraIds);
        Assert.Empty(store.Load("other"));
        var path = Assert.Single(Directory.GetFiles(dir)); Assert.Equal(dir, Path.GetDirectoryName(path));
        File.WriteAllText(path, "{invalid");
        Assert.Throws<System.Text.Json.JsonException>(() => store.Load("../operator"));
    }
    [Fact] public async Task Mock_catalog_is_repeatable_and_uses_authorized_site_ids()
    {
        var catalog = new MockCameraCatalog(); var cameras = catalog.GetCameras();
        Assert.Equal(cameras, catalog.GetCameras()); Assert.Equal(48, cameras.Count); Assert.Equal(48, cameras.Select(c => c.Id).Distinct().Count());
        var backend = new MockBackend(TimeProvider.System);
        var session = await backend.LoginAsync("operator", "demo", "Restricted", default);
        Assert.Equal(12, cameras.Count(c => session.AllowedSites.Contains(c.SiteId)));
        Assert.Contains(cameras, c => c.State == LinkState.Offline); Assert.Contains(cameras, c => c.State == LinkState.Unknown);
    }
}