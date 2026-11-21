# DLL SilverSea dùng cho driver cũ

**Mã độc quyền của SilverSea Software — repo này phải để PRIVATE.** Không cập nhật/thay DLL khi chưa hỏi chủ dự án.

Dùng bởi `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Drivers.Legacy`.

| Tệp | Nguồn | Kích thước | SHA-256 |
|---|---|---|---|
| `SilverSea.IODeviceX64.dll` | `cms_alarm_x64/ref/` (chép 2026-11-20) | 801 280 | `3c8b62c8ad22bfd554d182cf92e200cb2505cb67c4bbb28d1a4ae9352976b308` |
| `SilverSea.SocketsX64.dll` | `cms_alarm_x64/ref/` (chép 2026-11-20) | 25 600 | `4edda72f9b092287be2287a633668c9654c9e19ee0b85eb7e1aa1f971ac80beb` |
| `Advantech.Adam.dll` | `cms_alarm_x64/ref/` (chép 2026-11-20) | 380 928 | `e578223141a152d26431ea8c72671897ac69f48e7283104b32914765f2624778` |
| `Advantech.Common.dll` | `cms_alarm_x64/ref/` (chép 2026-11-20) | 49 152 | `083192a6aad5385b2e9a9cc44517a253ab1c31479191545dbe8a50b987a1b7fd` |

Đặc điểm: .NET Framework 4.5, x64 (`PE32+/AMD64`), tham chiếu `System.Windows.Forms` / `System.Drawing`.
Đã thử 2026-11-20: nạp được trên .NET 10, tạo được đối tượng driver và đọc số kênh (`Adam6060` → 6 DI / 6 DO).
**Chưa thử kết nối thiết bị thật trên .NET 10.** Driver dùng cổng COM (KCZIO, NhaTheTCD, TSAIO) cần thêm gói `System.IO.Ports`.
