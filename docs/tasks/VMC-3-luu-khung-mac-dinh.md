# VMC-3 — Lưu khung đang xem làm khung mặc định của bản đồ GIS (client) — 2026-12-07
Trạng thái: Xong mã (chủ dự án duyệt C1–C4 theo đề xuất, 2026-12-07) — đã commit (commit "VMC-3: …"), chờ F5 + Codex review
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-ban-do-client-vmspro.md` (đã duyệt) mục 2 (GIS — "Lưu khung"), 3 (K8, K17), 4 ("Lưu khung mặc định từ client"), Q2; phiếu `VMC-1`, `VMC-2`.

## Bối cảnh
VMSPro.Client có nút "lấy khung đang xem làm mặc định" (tâm + zoom). Client CMS hiện chỉ xem bản đồ (`IMapApi` chỉ đọc; nguồn thật là `UnsupportedMapApi`,
nguồn mẫu là `SampleMapApi`). Server chưa có API bản đồ cho client (Client Gateway) ⇒ theo kế hoạch mục 4, phiếu này làm **hợp đồng + dữ liệu mẫu + quyền + giao diện**;
phần Server làm cùng phiếu API bản đồ của Client Gateway (chưa có phiếu). Core đã có sẵn khung GIS với zoom lẻ (`GeoView.Zoom` là `double`, ghi chú "lấy khung đang xem
làm mặc định") và kiểm xung đột theo `Revision` của bản đồ.

## Khảo sát (code thật)
- `MapDto` (hợp đồng client) **không có** `Revision` ⇒ chưa gửi được "bản tôi đang sửa" để Server chặn ghi đè chồng.
- `MapGeoViewDto.Zoom` là `int`; client đã phóng 0,5 mức (VMC-1) ⇒ khung lưu sẽ mất nửa mức nếu giữ `int`.
- `UserSession` chỉ có tên người dùng ⇒ client **chưa biết quyền** (`map.edit` ở `Core/Directory/Model/Permissions.cs`).
- Nút vị trí hai trạng thái (K8, VMC-1): "về khung mặc định" ⇄ "vừa mọi mục" — khung mặc định lấy từ `MapDto.Geo`.

## Phương án (đề xuất)
1. **Hợp đồng `IMapApi`**: thêm `bool CanSaveGeoView { get; }` và
   `Task<MapDto> SaveGeoViewAsync(Guid mapId, long expectedRevision, double latitude, double longitude, double zoom, CancellationToken)` — trả bản đồ sau khi lưu.
   Lỗi: `MapResourceNotFoundException` (bản đồ không còn), `MapConflictException` (mới — bản đồ đã bị sửa nơi khác), `ServerNotSupportedException` (nguồn không hỗ trợ /
   không có quyền). `UnsupportedMapApi`: `CanSaveGeoView = false`, gọi ⇒ `ServerNotSupportedException`.
2. **`MapDto.Revision`** (`long`, mặc định 0) để gửi kèm khi lưu. **`MapGeoViewDto.Zoom` đổi `int` → `double`** (khớp Core; lưu được zoom lẻ) — C2.
3. **Dữ liệu mẫu** (`SampleMapApi`): `CanSaveGeoView = true`; lưu ⇒ cập nhật khung của bản đồ trong bộ nhớ, `Revision` + 1, `Version` danh mục + 1 (client khác nạp lại);
   kiểm: chỉ bản đồ GIS, toạ độ / zoom hợp lệ (zoom trong `[2, MaxZoom]`), revision khớp.
4. **Quyền (Q2 đã duyệt: chỉ người có quyền sửa bản đồ; người khác không thấy nút)** — client chưa có danh sách quyền ⇒ dùng `IMapApi.CanSaveGeoView`: nguồn thật
   (khi có API) trả theo quyền `map.edit` của phiên; Server vẫn kiểm lại khi ghi. **Fail-closed**: không biết ⇒ ẩn nút — C3.
5. **Giao diện**: nút **"Lưu khung đang xem làm mặc định"** (biểu tượng ghim) trong cột nút GIS, chỉ hiện khi bản đồ GIS + `CanSaveGeoView`. Bấm ⇒ **hỏi xác nhận**
   ("Khung mặc định của bản đồ X sẽ đổi cho mọi máy trạm") — C1 ⇒ lưu (nút khoá khi đang lưu) ⇒ báo "Đã lưu khung mặc định" / lỗi (xung đột ⇒ nạp lại danh mục,
   báo "Bản đồ vừa được sửa nơi khác — đã nạp lại, hãy lưu lại"). Sau khi lưu: nút vị trí coi khung mới là "khung mặc định" (đang ở Home).
6. Lưu khung **không** đổi nền (nền theo bản đồ vẫn sửa ở Server UI; chọn nền trên client vẫn theo máy — VMC-2) — C4.
7. Chữ mới VI + EN (resx client). Test Presentation (lệnh lưu, ẩn khi không quyền, xung đột, lỗi, khoá khi đang lưu), Fake (`SampleMapApi` lưu / kiểm),
   Desktop (nút hiện / ẩn, khung mới thành Home).

## Câu hỏi cho chủ dự án
| # | Câu hỏi | Đề xuất |
|---|---|---|
| C1 | Bấm lưu có hỏi xác nhận không? (VMSPro lưu ngay) | **Có hỏi** — khung mặc định dùng chung cho mọi máy trạm, lỡ tay khó thấy |
| C2 | Zoom lưu: giữ zoom lẻ (0,5) hay làm tròn số nguyên? | **Giữ zoom lẻ** — đổi `MapGeoViewDto.Zoom` sang `double` (Core đã là `double`) |
| C3 | Client chưa biết quyền: dùng `IMapApi.CanSaveGeoView` (nguồn quyết theo phiên) hay thêm danh sách quyền vào `UserSession` ngay? | **`CanSaveGeoView`** — nhỏ, đủ cho đợt này; danh sách quyền trong phiên làm cùng API đăng nhập thật (G1-A6) |
| C4 | Nút lưu có lưu luôn nền đang chọn trên client không? | **Không** — chỉ tâm + zoom (như kế hoạch); nền theo bản đồ sửa ở Server UI |

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Client.Sdk/IMapApi.cs`, `Contracts/MapContracts.cs`
- `src/Clients/CmsAlarmNext.Client.Sdk.Fake/SampleMapApi.cs`, `SampleMaps.cs`
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/Maps/*`
- `src/Clients/CmsAlarmNext.Desktop/Views/Operator/OperatorMapView.xaml(.cs)`, `Desktop/Maps/GeoMapView.cs` (đặt khung Home mới), `Desktop/Resources/Strings*.resx`,
  hộp xác nhận (dịch vụ hỏi ở `Desktop/Services/` nếu chưa có)
- Test: `tests/CmsAlarmNext.Desktop.Presentation.Tests`, `tests/CmsAlarmNext.Desktop.Tests` (tệp bản đồ)
- Tài liệu: phiếu này, `docs/Ke-hoach-ban-do-client-vmspro.md` (trạng thái), `docs/README.md`, `tiendotrienkhai.md`

## Không được
- Làm API bản đồ phía Server / Client Gateway (phiếu riêng); sửa Core / CSDL (Core đã đủ); sửa `CmsAlarmNext.MapView`; thêm gói; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Fail-closed (quy tắc chung): không rõ quyền ⇒ ẩn nút; Server vẫn phải kiểm `map.edit` khi ghi (ghi vào phiếu API Server).
- Xung đột: không ghi đè khi `Revision` lệch — báo và nạp lại, không tự thử lại.
- Đổi `Zoom` sang `double` chạm mọi chỗ dựng `MapGeoViewDto` (dữ liệu mẫu, test) và chỗ mở bản đồ GIS (`GeoMapView.Open`).
- Lưu xong danh mục đổi ⇒ `RefreshAsync` nạp lại; giữ khung nhìn đang xem (không nhảy về Home khi nạp lại cùng bản đồ).
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Desktop.Presentation, Desktop (và toàn solution); khoá resx VI / EN bằng nhau.
- Chưa kiểm được (ghi lại): lưu thật qua Server (chưa có API), quyền thật theo phiên; F5.

## Kết quả — người triển khai ghi
Claude, 2026-12-07 — xong mã; commit "VMC-3: …" (2026-12-09, theo yêu cầu chủ dự án).

- Hợp đồng: `IMapApi.CanSaveGeoView`, `SaveGeoViewAsync(mapId, expectedRevision, lat, lon, zoom)`, `MapConflictException`; `MapDto.Revision`;
  `MapGeoViewDto.Zoom` thành `double` (+ `MinZoom = 2`). `UnsupportedMapApi`: không cho lưu.
- Dữ liệu mẫu: `SampleMapApi` lưu trong bộ nhớ (kiểm GIS, toạ độ, zoom, revision), revision + 1, phiên bản danh mục + 1 (live báo ⇒ client khác nạp lại).
- Client: nút ghim trong cột nút GIS (ẩn khi nguồn không cho / không có hộp xác nhận — fail-closed), hỏi xác nhận (`IConfirmDialog`, hộp Có / Không mặc định Không),
  zoom kẹp trong `[2, MaxZoom]`, khoá nút khi đang lưu; xung đột / bản đồ mất / lỗi ⇒ nạp lại danh mục + thông báo, không tự ghi đè; lưu xong khung đang xem
  thành khung mặc định (nút vị trí). Khung mặc định đổi ở máy khác ⇒ cập nhật khi nạp lại, không dời khung đang xem.
- Kiểm: `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Desktop.Presentation 244, Desktop 51, Core 650, Infrastructure 329,
  MapView 121, DeviceGateway 63, Server.Ui 801); khoá resx VI / EN khớp.
- **Chưa kiểm:** lưu thật qua Server (chưa có API bản đồ Client Gateway — phiếu đó phải kiểm quyền `map.edit` và revision khi ghi, trả `CanSaveGeoView`
  theo phiên); F5 (nút ghim, hộp xác nhận, DPI 150 %).
