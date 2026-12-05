# Kế hoạch — Client WPF trực ban (giai đoạn C1: giám sát cảnh báo + khai thác dữ liệu)

> Ngày: 2026-12-05 · Trạng thái: **đã duyệt** (chủ dự án) · Người lập: Claude
> Phiếu: `tasks/TB-01-wpf-nen-fluent.md`, `tasks/TB-02-khung-truc-ban.md` (TB-03… viết khi bắt đầu).
> Căn cứ: ADR 0005 (client WPF, chỉ qua REST + SignalR), `Lo-trinh-trien-khai.md` (G1-B4, G1-B6), `Kich-ban-nghiep-vu-ban-cu.md`.

## 0. Bối cảnh

- Chủ dự án yêu cầu 2026-12-05: phát triển giao diện client WPF, **chia giai đoạn**. GĐ C1 chỉ **giám sát cảnh báo + khai thác dữ liệu**,
  chưa cấu hình. Tư vấn giao diện trước; tư vấn cách client lấy dữ liệu qua Server để dễ triển khai. Chủ dự án chọn **xem giao diện WPF thật**
  (chạy F5 với dữ liệu mẫu) thay cho mockup HTML.
- Hiện trạng khi lập kế hoạch:
  - Repo chưa có `src/Clients/`. Nền WPF G1-B4 (shell, đăng nhập giả, đổi VI/EN, log tệp, bắt lỗi toàn cục, theo dõi Server, 20 test) chỉ còn ở
    backup `cms-alarm-next.bak-20261121\src\Clients\` (khớp `lane/b` `035d6c4`).
  - Server là WinForms WinExe: **chưa có** ASP.NET Core / REST / SignalR / JWT; **chưa có** luồng sự kiện → vụ báo động (G1-A2 → G1-A4).
  - Dùng lại được: `src/Shared/CmsAlarmNext.MapView` (net10.0 thuần, WPF cài `IMapCanvas` bằng `DrawingContext`); quy tắc nhảy bản đồ
    `Core/Maps/Model/MapAlarms.cs` `MapJump.Choose` (client không tham chiếu Core ⇒ chép quy tắc + chép test); mẫu xuất Excel
    `Server.Ui/Cameras/CameraWorkbook.cs`. Ưu tiên báo động trong Core là **0–4** (`AlarmRule.cs` `MaxPriority`).
- Chủ dự án đã chọn: dữ liệu từ **API giả phía client**; thư viện **WPF-UI (Fluent, tối)**; bố cục **màn hình trực ban cố định**;
  GĐ C1 gồm **xử lý vụ báo động, tra cứu lịch sử + Excel, bản đồ trực ban, ARM/DISARM site**.

## 1. Tư vấn giao diện

### 1.1 Thư viện và phong cách
- **WPF-UI 4.3.0** (MIT, có bản `net10.0-windows`; 4.0–4.2.0 bị NuGet đánh dấu lỗi nặng — ghim đúng 4.3.0).
  Dùng: `FluentWindow` + `TitleBar`, theme **Dark**, `Card`, `ContentDialog` (xác nhận), `Snackbar` (thông báo ngắn), `InfoBar` (banner),
  `SymbolIcon` (icon Fluent — **không** dùng FontAwesome ở client). Mica chỉ có trên Windows 11 ⇒ phòng trực Windows 10 dùng nền đặc.
- **Màu trạng thái giữ nghĩa như Server UI**: Bình thường `#66BB6A`, Báo động `#EF5350`, Sự cố `#FFA726`, Tắt / không rõ `#78909C`.
  Màu luôn đi kèm icon + chữ (không chỉ dựa vào màu).

### 1.2 Màn hình trực ban cố định (cửa sổ chính)

```
┌ Thanh tiêu đề: CMS Alarm Next · ● Server · 3 mới · Tắt tiếng · [Tra cứu] · VI|EN · trucban1 · Đăng xuất ┐
├ SITE (280 px) ─────┬ GIỮA: tab Bản đồ | Vụ | Site ──────────┬ HÀNG ĐỢI (380 px) ──────────┤
│ tìm (bỏ dấu)       │ Bản đồ: trạng thái sống, nhấp nháy     │ [Báo động 3] [Sự cố 1]       │
│ ☐ chỉ site có BĐ   │ điểm báo động, tự chuyển bản đồ        │ ▌P4 10:21 Kho A · Cửa 1  Mới  │
│ ★ Local   ARM  ●   │ Vụ: chi tiết + dòng thời gian +        │ ▌P3 10:19 VP · Hồng ngoại     │
│ Kho A     ARM 2    │   Nhận / Trả / Đóng                    │   Đã nhận: trucban2           │
│ Văn phòng DISARM   │ Site: thiết bị, kết nối, ARM/DISARM    │ [Nhận] [Trả] [Đóng]           │
├ NHẬT KÝ SỰ KIỆN (thu gọn được, kéo giãn được) ────────────────────────────────────────────┤
```

- Báo động mới: dòng nhấp nháy đỏ, bộ đếm trên tiêu đề, âm thanh; **không cướp** vùng giữa khi đang xem chi tiết vụ — chỉ gắn dấu trên tab Bản đồ (Q6).
- Hàng đợi: sắp theo ưu tiên giảm dần rồi thời gian; tách **Báo động** (đỏ) / **Sự cố** (vàng); thao tác khoá theo dòng khi đang gửi.
- Chọn site ⇒ tab Site (tuỳ chọn lọc nhật ký theo site); nhấp điểm trên bản đồ ⇒ mở vụ.
- Mất kết nối Server: banner "Dữ liệu tạm dừng từ hh:mm:ss", hàng đợi và bản đồ xám, **khoá thao tác** (không giả vờ đang sống).
- Chế độ giả: chip **DEMO** + banner "DỮ LIỆU GIẢ" luôn hiện; chip mở cửa sổ điều khiển giả (chỉ khi dev).

### 1.3 Cửa sổ Tra cứu (khai thác dữ liệu)
- Cửa sổ riêng, kéo sang màn hình thứ hai được, nhớ vị trí; một bản duy nhất.
- Lọc: khoảng thời gian (mốc nhanh 24 h / 7 ngày / tuỳ chọn), site ("Tất cả" phải chọn rõ — rỗng = không dòng nào), loại, trạng thái, chữ.
- Tab Sự kiện / Vụ báo động; phân trang phía Server 100 dòng/trang; tìm mới huỷ tìm cũ; **Xuất Excel** có tiến độ + huỷ, trần 50 000 dòng.

### 1.4 Hộp thoại và trạng thái đặc biệt
- **Đóng vụ:** mã kết quả bắt buộc, ghi chú (bắt buộc với "Khác").
- **409:** "Vụ đã được trucban2 nhận" + làm mới dòng; không tự gửi lại.
- **Không rõ kết quả:** "Chưa rõ — đang kiểm tra"; đối soát lại; "Thử lại" dùng **cùng** `commandId`. ARM không rõ ⇒ huy hiệu "?" màu cam,
  không bao giờ hiện DISARM.
- **ARM/DISARM:** `ContentDialog` ghi rõ tên site + trạng thái đích, **nút mặc định là Huỷ**, không phím tắt một phím.
- **403:** báo thiếu quyền, **không** đăng xuất.

## 2. Tư vấn dữ liệu: client lấy dữ liệu qua Server

### 2.1 Triển khai máy trạm
- Máy trạm **chỉ cần địa chỉ Server**: một cổng (REST + SignalR/WebSocket). Không chuỗi kết nối, không mở cổng 5432, không driver PostgreSQL;
  chỉ Server nói chuyện với CSDL (Server lo migration, sao lưu — HT-03). Khác bản cũ (client đọc thẳng CSDL ⇒ mỗi máy cần mật khẩu DB, lệch phiên bản).
- Địa chỉ Server: nhập ở màn Đăng nhập (lưu tuỳ chọn) > tệp do bộ cài ghi `%ProgramData%\CMSAlarmNext\config\desktop.json` > `appsettings.json`.
- Máy trạm **không giữ dữ liệu bền**: đăng nhập / kết nối lại ⇒ lấy ảnh chụp mới rồi nhận luồng realtime; lịch sử hỏi khi cần. Cài lại máy không mất gì.
- Kiểm phiên bản lúc đăng nhập (`/api/v1/system/info`): lệch phiên bản API lớn ⇒ từ chối, báo cập nhật.

### 2.2 Cấu trúc project

```
src/Clients/CmsAlarmNext.Client.Sdk           net10.0  hợp đồng tạm (DTO + I*Api), cài đặt "Server chưa hỗ trợ" (mặc định)
src/Clients/CmsAlarmNext.Client.Sdk.Fake      net10.0  backend giả trong tiến trình (chỉ Desktop + test tham chiếu)
src/Clients/CmsAlarmNext.Desktop.Presentation net10.0  ViewModel, store, chính sách (âm thanh, nhảy bản đồ); tham chiếu Sdk (+ MapView, ClosedXML khi cần)
src/Clients/CmsAlarmNext.Desktop              net10.0-windows WPF + WPF-UI; đăng ký DI
tests/CmsAlarmNext.Desktop.Presentation.Tests   VM + store + kịch bản đầu-cuối với Sdk.Fake
tests/CmsAlarmNext.Desktop.Tests                net10.0-windows (từ TB-09: toán cung tròn, vẽ thử STA)
```

- Gói: `CommunityToolkit.Mvvm` 8.4.2, `Microsoft.Extensions.Hosting` 10.0.14 (cùng dải 10.0.14 đang ghim), `WPF-UI` 4.3.0.
- Backend giả bật khi **cả hai**: môi trường Development **và** `Client:UseFakeApi=true`; cờ bật ngoài Development ⇒ log cảnh báo,
  dùng "chưa hỗ trợ" (fail-closed).
- Phụ thuộc: `Desktop → Desktop.Presentation → Client.Sdk`; Presentation và Sdk không tham chiếu WPF, Core, Infrastructure, Server, DeviceGateway,
  `Client.Sdk.Fake` (test `DependencyTests` kiểm theo assembly tham chiếu — repo chưa có ArchitectureTests).

### 2.3 Hợp đồng Client.Sdk (tạm, theo thiết kế G1-A6)
- `ISessionApi` (đăng nhập / đăng xuất, `SessionInfo` có quyền + `SecurityVersion`, sự kiện `Ended`).
- `IMonitorFeed`: `GetSnapshotAsync` (site, trạng thái ARM + `Version`, vụ đang mở, sự kiện gần, trạng thái điểm, báo động bản đồ,
  danh mục mã kết quả, `Epoch` + `Sequence`) và `SubscribeAsync(epoch, afterSequence)` trả luồng `MonitorUpdate`
  (thay đổi: vụ, trạng thái site, sự kiện, điểm, bản đồ).
- `IIncidentApi`: Nhận / Trả / Đóng với `commandId` + `expectedVersion` ⇒
  `CommandResult{Succeeded | Conflict(+trạng thái hiện tại) | Rejected(mã lỗi) | Unknown | NotSent}`; `GetAsync`, dòng thời gian.
- `IArmApi.SetAsync(commandId, site, target, expectedVersion)`; `IHistoryApi` (sự kiện / vụ, lọc + con trỏ trang); `IMapApi` (danh mục bản đồ, ảnh, icon theo id).
- Quy ước: site Local = `Guid.Empty` (`SiteKey.Local`), bản đồ chung = `MapScope.Shared` (không dùng `null` cho hai nghĩa); thời gian UTC;
  enum dạng chuỗi; lỗi là **mã** (`permission_denied`, `not_owner`, `result_code_required`…) — client dịch qua resx `Error_<mã>`.
- TB-02 chỉ tạo phần DTO tối thiểu (site, trạng thái site, vụ, sự kiện) để dựng khung; TB-03 bổ sung interface.

### 2.4 Quản lý dữ liệu phía client
- `MonitorStore` (Presentation) là **nguồn sự thật duy nhất**, chỉ sửa trên luồng UI (qua `IUiDispatcher` — Presentation không biết WPF).
  Áp ảnh chụp + thay đổi theo `Sequence`: trùng / cũ ⇒ bỏ; hụt số hoặc đổi `Epoch` ⇒ lấy ảnh chụp lại; vụ "Version lớn hơn thắng"; vụ Đóng rời hàng đợi.
- `MonitorSync` (luồng nền): kết nối lại backoff 1→30 s ± jitter; trạng thái Đang kết nối → Trực tiếp → Đang kết nối lại (cam)
  → Mất kết nối (đỏ, sau **2 lần** lỗi liên tiếp).
- Kết quả lệnh cũng đi qua `Upsert` với cùng luật Version ⇒ thứ tự phản hồi HTTP / luồng realtime không quan trọng. Không cập nhật lạc quan.
- Lưu cục bộ: **chỉ** `%LocalAppData%\CMSAlarmNext\desktop.json` (ngôn ngữ, địa chỉ Server, vị trí cửa sổ, tuỳ chọn hiển thị), ghi nguyên tử,
  tệp hỏng ⇒ mặc định + log. **Không** CSDL cục bộ. Không đụng `server-ui.json` của Server UI.

### 2.5 Ánh xạ sang API thật (GĐ C2)

| SDK | API dự kiến |
|---|---|
| Đăng nhập | `POST /api/v1/auth/login`, `/refresh`, `/logout` (JWT + refresh) |
| Ảnh chụp / luồng | `GET /api/v1/monitor/snapshot` · SignalR `/hubs/monitor` stream `Subscribe(epoch, afterSequence)` |
| Nhận / Trả / Đóng | `POST /api/v1/incidents/{id}/acknowledge`, `/return`, `/close` → 200 / **409 + hiện tại** / 403 |
| ARM | `PUT /api/v1/sites/{site}/arm` (`expectedVersion` ⇄ `Revision` của Core) |
| Tra cứu, bản đồ | `GET /api/v1/history/events`, `/history/incidents` (lọc + `cursor`) · `GET /api/v1/maps`, `/maps/images/{id}` |

### 2.6 Backend giả (`Client.Sdk.Fake`)
- Dữ liệu cố định theo seed (mặc định 42): ~12 site tên tiếng Việt có dấu (★ Local đầu), một site luôn mất kết nối, một site nhiều báo động,
  tên rất dài; ADAM-6060 6 DI / 6 DO; 3 bản đồ (chung không ảnh, PNG, JPEG xoay EXIF); lịch sử 30 ngày.
- Sinh báo động mỗi ~20 s ± jitter, sự cố mất kết nối / hồi phục; độ trễ giả 100–400 ms; DTO đi qua JSON để giữ hợp đồng "đi dây" được.
- Mô phỏng qua `IFakeControl` (cửa sổ DEMO): trực ban khác ("trucban2") nhận trước ⇒ 409; ARM ra Không rõ; mất kết nối N s;
  hụt Sequence / khởi động lại; thu hồi phiên; lệnh kế tiếp bị 403; đổi độ trễ, phát báo động ngay. Lệnh trùng `commandId` ⇒ trả kết quả cũ.

## 3. Chia giai đoạn client

| GĐ | Nội dung | Điều kiện |
|---|---|---|
| **C1** | Giám sát + xử lý báo động, ARM/DISARM, bản đồ, tra cứu + Excel — trên **API giả** | — |
| C2 | Nối API thật (HTTP + SignalR, JWT), video camera (mpv) / bật camera theo báo động, đa màn hình nâng cao | Host API trong Server, G1-A4, G1-A6, D4 |
| C3 | Cấu hình (thiết bị, camera, luật…) dùng chung UseCase với Server UI (G1-B5) | Sau C2 |

## 4. Phiếu GĐ C1 (mỗi phiếu ½–1 phiên; tiền tố TB = Trực Ban)

| Phiếu | Nội dung | Tiêu chí / test chính |
|---|---|---|
| **TB-01** | Chuyển nền G1-B4 từ backup, đổi sang WPF-UI (FluentWindow, Dark), manifest PerMonitorV2, ô địa chỉ Server, lưu tuỳ chọn, chặn giả hai lớp; thêm 3 gói, vào sln | 20 test cũ + test lưu tuỳ chọn + test phụ thuộc + test khoá resx VI = EN; mở / đăng nhập giả / đổi ngôn ngữ / đóng mã 0 |
| **TB-02** | Khung trực ban xem được (F5) với **dữ liệu mẫu tĩnh**: DTO tối thiểu, `SampleWorld`, danh sách site, tab Vụ / Site / Bản đồ (khung chỗ), hàng đợi hai tab, nhật ký, thanh tiêu đề; nút thao tác hiện nhưng khoá | Test VM: tìm bỏ dấu, lọc, đếm, sắp xếp; chạy F5 thấy đủ vùng ở VI và EN |
| TB-03 | Hợp đồng Sdk v0 đầy đủ + thế giới giả theo seed, ảnh chụp, phiên; `LoginViewModel` chuyển sang `ISessionApi` | Cùng seed ⇒ cùng ảnh chụp; DTO qua JSON không mất; "chưa hỗ trợ" trả NotSupported |
| TB-04 | Luồng realtime giả, lệnh, mô phỏng (`IFakeControl`) | `FakeTimeProvider`: Sequence tăng; phát lại; hụt ⇒ đồng bộ lại; vòng đời nhận → trả → đóng; 409; trùng `commandId`; ARM Không rõ |
| TB-05 | `MonitorStore` + `MonitorSync` + `IUiDispatcher`; khung TB-02 chuyển sang store; chip DEMO + cửa sổ điều khiển giả | Hụt / đổi Epoch / trùng / đảo thứ tự; luật Version; 2 lần lỗi ⇒ Mất kết nối |
| TB-06 | Hàng đợi + chi tiết vụ + Nhận / Trả / Đóng (mã kết quả), 409, Không rõ, 403 | Khoá khi đang gửi; thử lại cùng `commandId`; đầu-cuối với xung đột giả |
| TB-07 | Nhật ký sự kiện realtime (vòng 500, dừng cuộn khi người dùng kéo lên) + âm thanh (`SoundPlayer`, WAV nhúng) + tắt tiếng | Chính sách âm thanh theo Q1; không có loa ⇒ log + chỉ báo, không sập |
| TB-08 | ARM / DISARM theo site, xác nhận, `expectedVersion`, quyền `arming.control` | Mỗi kết quả; Không rõ không thành DISARM; bắt buộc xác nhận |
| TB-09 | Mặt vẽ WPF cho MapView (`DrawingContext`, cache `DrawingGroup`, cung GDI+, ảnh xoay EXIF, nhấp nháy hai lớp) | Toán cung tròn; vẽ thử `RenderTargetBitmap`; so với Server UI |
| TB-10 | Bản đồ trực ban: dựng cảnh từ DTO, chép quy tắc `MapJump`, chọn bản đồ sâu nhất, tuỳ chọn "Tự chuyển" | Test dựng cảnh, quy tắc nhảy, chọn bản đồ |
| TB-11 | Cửa sổ Tra cứu (lọc, phân trang con trỏ, huỷ tìm cũ, chi tiết chỉ đọc) | Bộ lọc fail-closed; huỷ; phân trang với giả |
| TB-12 | Xuất Excel (ClosedXML theo mẫu `CameraWorkbook`), tiến độ + huỷ, trần 50 000 | Ghi rồi đọc lại tệp; tiêu đề VI và EN |
| TB-13 | Soát VI/EN, định dạng ngày theo ngôn ngữ, DPI / hai màn hình, thứ tự Tab, log | Kiểm tay; cập nhật kế hoạch |
| TB-14 | (chen thêm 2026-12-05) Nút Cài đặt như VMS Pro Client: ngôn ngữ + 5 bộ nền (Navy mặc định, Charcoal, AMOLED, Slate, Plum), xem trước, Hủy / Lưu | Danh mục, tuỳ chọn, `SettingsViewModel`; chụp 5 nền |
| TB-15 | (chen thêm 2026-12-05) Thu gọn vùng Site / Hàng đợi thành dải hẹp có bộ đếm báo động / sự cố; mở lại đúng bề rộng; không nhớ giữa các lần đăng nhập | VM `IsExpanded`, bộ đếm; chụp thu gọn / mở |

TB-01 hoàn tất G1-B4; TB-06…08 là G1-B6 chạy trên API giả. Mỗi phiếu: build/test với `--artifacts-path`, 0 cảnh báo, CRLF, VI + EN,
ghi Kết quả + `tiendotrienkhai.md`.

## 5. Bẫy chính

- WPF-UI: thử nhanh ở TB-01 trước khi dựng view; **không** dùng `ThemeMode` có sẵn của WPF (cảnh báo WPF0001 ⇒ build đỏ);
  mỗi cửa sổ cần chỗ đặt `ContentDialog`.
- Binding WPF định dạng ngày theo `FrameworkElement.Language` (mặc định en-US), không theo CurrentCulture ⇒ định dạng trong VM
  hoặc đặt lại `Language` khi đổi ngôn ngữ.
- `SoundPlayer`: chỉ WAV PCM, một âm một lúc; `MediaPlayer` cần dispatcher.
- MapView dùng `System.Drawing.Color/PointF` — đặt alias tránh trùng kiểu WPF; góc cung GDI+ theo chiều kim đồng hồ, quét > 180° cần `IsLargeArc`,
  360° tách hai đoạn.
- Backup `App.OnStartup` không gọi `_host.StartAsync()` ⇒ dịch vụ nền không chạy — khởi động rõ ràng.
- 401 ⇒ làm mới phiên một lần; 403 ≠ hết phiên; lỗi mạng không đăng xuất. Không rõ ≠ thất bại. 409 không tự gửi lại.
- `.gitattributes` chưa có `*.wav`, `*.jpeg` ⇒ thêm `binary` trước khi commit âm thanh / ảnh mẫu.
- Bin Server bị khoá (Gotcha 5) ⇒ `--artifacts-path`; chụp giao diện chỉ cửa sổ app (PrintWindow), không chụp cả màn hình.
- Chế độ thật (không giả): `ServerStatusViewModel` hỏi `/health/live` — Server hiện chưa có HTTP nên luôn báo "Mất kết nối"; đúng thực tế, không phải lỗi client.

## 6. Câu hỏi cho chủ dự án (không chặn TB-01 / TB-02; cần trước TB-06…TB-12)

1. Âm thanh (Q-D5): kêu tới khi có người Nhận (đề xuất) / theo thời gian nhấp nháy / cấu hình riêng? Tắt tiếng tới báo động mới kế tiếp (đề xuất)
   hay N phút? Có kêu khi mất kết nối?
2. Mã kết quả đóng vụ: danh sách cố định GĐ C1 (Báo động thật, Báo nhầm – thiết bị, Báo nhầm – người dùng, Thử nghiệm, Đã liên hệ khách,
   Khác – bắt buộc ghi chú)?
3. Ưu tiên 0–4 như Core (tài liệu bản cũ ghi 0–3)? Cùng ưu tiên: cũ trước (đề xuất)?
4. Đóng vụ có cần Nhận trước? Trả có bắt buộc ghi chú? Tiếp quản vụ người khác ở C1 (đề xuất: chưa)?
5. Sự cố có cùng vòng đời, mã kết quả, âm thanh như báo động?
6. Tự chuyển bản đồ có được chiếm vùng giữa khi đang xem chi tiết vụ (đề xuất: không, chỉ gắn dấu)?
7. Xác nhận cả ARM và DISARM hay chỉ DISARM? DISARM bắt buộc ghi chú?
8. Tra cứu: mặc định 24 h, tối đa 31 ngày, trần xuất 50 000 dòng?
9. Giờ hiển thị theo máy trạm hay theo múi giờ site?
10. Đăng nhập mỗi lần mở (đề xuất) hay nhớ phiên? Tự khoá khi rảnh ở C1?
11. (Cho C2) D4: HTTP trong LAN hay HTTPS chứng chỉ tự ký, client ghim dấu vân tay?
12. Cho sửa `CLAUDE.md` phần mô tả Server / build đang sai thực tế (Server "ASP.NET Core", `localhost:5080`, `build.ps1`, ArchitectureTests)?
    Người triển khai các phiếu TB: Claude (mặc định) hay giao Codex phiếu nào?
