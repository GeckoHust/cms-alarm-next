namespace CMSAlarmNext.Client.Presentation.Modules.Cameras;

public record SavedCameraView(Guid Id, string Name, int Layout, IReadOnlyList<Guid?> CameraIds);
public interface ICameraViewStore
{
    IReadOnlyList<SavedCameraView> Load(string account);
    void Save(string account, IReadOnlyList<SavedCameraView> views);
}
public record CameraGroup(string Name, IReadOnlyList<CameraRow> Cameras);
