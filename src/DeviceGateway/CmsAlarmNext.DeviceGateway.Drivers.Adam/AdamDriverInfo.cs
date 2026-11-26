namespace CmsAlarmNext.DeviceGateway.Drivers.Adam;

/// <summary>
/// Khoá driver ADAM-60xx trong <c>DriverRegistry</c>. Bảng địa chỉ (DI coil 0–5, DO coil 16–21) đã đối chiếu với driver cũ trên
/// ADAM-6060 thật (G1-B1, 2026-11-20) — không đổi khi chưa đối chiếu lại trên thiết bị.
/// </summary>
public static class AdamDriverInfo
{
    public const string DriverKey = "adam60xx";
}
