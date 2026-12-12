# Tiến độ triển khai — bàn giao giữa các tài khoản Claude

> Cập nhật lần cuối: **2026-12-12** · bởi: Claude (TAB-01 sửa lỗi thanh tab client V2 đã commit `0e8dade`; V2-04 Monitoring + Chi tiết trạm đã commit `256af6c` — chờ Claude review độc lập; V2-02 Alarm Center + Popup đã commit `b3f6d7e` — chờ kiểm UI; V2-03 Dashboard thống kê đã commit, chờ kiểm cửa sổ thật; CLN-01 gỡ client WPF cũ `CmsAlarmNext.Desktop`, backup tag `backup/desktop-client-v1` — đã commit; V2-01 chờ chủ dự án kiểm UI; MED-01a chờ quyết chỗ rò handle; VMC-2 phần Server chờ F5 + test PG; MAP-06, GIS-04, MAP-07 chờ F5; HT-03 vẫn chờ giao Codex)
> Tệp nạp tự động qua `CLAUDE.md`. Mục đích: tài khoản Claude nào mở repo cũng biết ngay **việc nào đang dở, dừng ở đâu, làm tiếp thế nào**.
> Chi tiết từng việc vẫn ở phiếu `docs/tasks/` và kế hoạch `docs/Ke-hoach-*.md` — **phiếu là nguồn chính**: tệp này lệch phiếu thì theo phiếu và sửa tệp này.
> Thứ tự việc / giai đoạn: `docs/Lo-trinh-trien-khai.md`.

## 1. Quy tắc cập nhật (mọi tài khoản)

Hai tài khoản dùng chung thư mục `D:\My Projects\Github\cms-alarm-next` ⇒ thấy ngay bản chưa commit của tệp này.
Tên tài khoản ghi như chủ dự án gọi (vd `Claude 1`, `Claude 2`); chưa có thì ghi `Claude`.

1. **Trước khi sửa code** cho một việc: thêm một khối vào mục 3 (mẫu ở dưới) — mã phiếu, tài khoản, nhánh, tệp sẽ sửa.
   Thấy tệp đã có trong khối của tài khoản khác ⇒ không sửa chồng, hỏi chủ dự án.
2. **Dừng giữa chừng** (hết hạn mức, hết phiên, chủ dự án chuyển tài khoản): cập nhật khối — đã xong gì, **bước tiếp theo**, tệp đang sửa chưa commit,
   lệnh tự kiểm đã / chưa chạy, câu hỏi đang chờ chủ dự án. Đủ để làm tiếp **không cần lịch sử trò chuyện**.
3. **Nhận việc dở**: đọc khối + phiếu, chạy `git status` / `git log` / `git diff` đối chiếu (tệp có thể đã khác ghi chép), đổi tên tài khoản trong khối rồi mới làm.
4. **Xong**: xoá khối khỏi mục 3, thêm dòng vào mục 5 kèm mã commit; vẫn ghi "Kết quả" trong phiếu như cũ; sửa dòng "Cập nhật lần cuối".
5. Ngắn: mỗi việc 1–7 dòng, không chép nội dung phiếu, không ghi lịch sử (đã có `git log`). Việc chủ dự án nghiệm thu "Đạt" thì xoá khỏi tệp.
6. Tệp này commit cùng việc đang làm (theo `CLAUDE.md` mục "Commit"), không cần commit riêng.

## 2. Trạng thái repo

- Nhánh `main`; **chưa push** — đi trước `origin/main` nhiều commit (chủ dự án tự push).
- Hồ sơ F5 "Server (CSDL cmsnext)" có `--no-device-gateway` (chủ dự án commit `3244788`; F5 không chạy Device Gateway, tránh treo dưới debugger — DG-02;
  bật lại khi có thiết bị thật). Đổi mặc định trong `Program.cs` (phương án B): chủ dự án chưa chọn.
- Worktree `.claude/worktrees/focused-chatelet-cfc8f9` (nhánh `claude/focused-chatelet-cfc8f9`, GD-05b) đã gộp vào `main` (`e3dc243`) — chỉ dọn khi chủ dự án đồng ý.
- Tài liệu có nhắc nhưng **chưa có trong repo**: `build.ps1`, `tests/CmsAlarmNext.ArchitectureTests` (việc G0-B). Client duy nhất: V2 `src/Clients/CMSAlarmNext.Client*` (client cũ gỡ 2026-12-11, CLN-01).
- 2026-12-05 tại `99e92df`: `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (MapView 78, Core 599, Infrastructure 285,
  DeviceGateway 63, Desktop.Presentation 117, Server.Ui 741). Bin Debug / Release thường bị Server của chủ dự án khoá ⇒ dùng `--artifacts-path` (CLAUDE.md, Gotcha 5).

## 3. Đang làm dở

### V2-05 — Notification Center đầy đủ (UI-02 Shell), Mock — khép P2
- Claude (tài khoản chính) · `main` · 2026-12-12. Phiếu `docs/tasks/2026-12-12-client-v2-p2-notifications.md` — Q1–Q6 duyệt theo đề xuất. **Xong mã, chưa commit.**
- Build solution 0 cảnh báo; Presentation 108, Services 33, UI 1 đạt; 16 ảnh `p2/30-notifications-*`. Đổi hợp đồng `IMonitoringService.Changed` (sự kiện có nội dung).
- Tệp: Presentation `NotificationModels`, `Modules/Notifications/*`, `MonitoringContracts`, `MonitoringModels`, `ClientViewModel`, `AlarmPopupManager`, `StationDetailViewModel`; Services `MockStationWorld`, `MockMonitoringService`;
  WPF `Shell/NotificationDrawer.*`, `MainWindow.xaml(.cs)`, resx; test `NotificationCenterTests`, `ClientTests`, `MonitoringTests`, `PreviewTests`; báo cáo `docs/client-v2/`.
- Chờ chủ dự án: kiểm UI / cửa sổ thật, yêu cầu commit; sau đó Codex review.

### V2-04C — Màu trạng thái trạm và Mock mặc định Giám sát
- Codex · main · 2026-12-12. **Chủ dự án đã duyệt giao diện và Mock mới; đã commit `5950f14`, chưa push.** Chờ Claude review độc lập.
- Đã có màu ARM/DISARM/ALARM/Unknown trên thẻ/danh sách/cây; chấm Offline xám. Mock mặc định ST-01 ARM, ST-02 DISARM, ST-03 ALARM, ST-04 Unknown/Offline; chỉ ST-03 có vụ mở khi khởi động.
- Build Solution 0 warning/error, 132 test đạt (98/33/1), 12 ảnh mặc định 23-*. Phiếu docs/tasks/2026-12-12-client-v2-monitoring-colors.md; ảnh thử 22-* chỉ là lịch sử trước khi sửa Mock mặc định.
- Bước tiếp: Claude review; chưa kiểm DPI thực/thiết bị thật. Giữ nguyên phần media ngoài phạm vi.
### TAB-01 — Sửa lỗi thanh tab client V2 (mất tab đang chọn, thanh cuộn đè chữ)
- Claude (tài khoản chính) · `main` · 2026-12-12 — chủ dự án duyệt trong chat, cho sửa trên working tree **không stage** (index đang giữ V2-04 của Codex).
- Nguyên nhân: bấm › ở tab cuối ⇒ `Items.Move(i, i)` ⇒ ListBox ghi `Selected = null` ⇒ màn "Không có quyền xem dữ liệu"; `HorizontalScrollBarVisibility=Auto` đè lên chữ tab.
- Đã sửa: `WorkspaceManager` (Move bỏ qua khi không dời, giữ chọn; `Selected` bỏ qua null khi còn tab), `MainWindow.xaml(.cs)` (ẩn thanh cuộn, cuộn tới tab chọn, con lăn cuộn ngang),
  resx (gợi ý ‹ › = "Dời tab đang chọn…"), `ClientTests`, `PreviewTests`. Build 0 cảnh báo; Presentation 90, Services 31, UI 1 đạt. Harness xuất lại 13 PNG.
- **Đã commit `0e8dade`** (sau hai commit V2-04 `256af6c`, `b2e5eef`). Chưa kiểm cửa sổ thật (con lăn chuột trên thanh tab).

### V2-04 — Monitoring Center (UI-05) + Chi tiết trạm (UI-06), Mock
- Codex · `main` · 2026-12-11. Chủ dự án duyệt Q1–Q6 và chuyển Codex triển khai. **UI đã duyệt; đã commit `256af6c` ngày 2026-12-12, chưa push; chờ Claude review độc lập.**
- Build Solution 0 warning/error; Presentation 89, Services 31 pass; WPF 1 pass; tổng 121 test, 0 fail/skip. 52 ảnh mới Dark/Light × VI/EN tại `docs/ui-preview/client-v2/p2/20-*`, `21-*`.
- Tệp: Monitoring/StationDetail, MockStationWorld/MockMonitoringService, điểm nối Home/Alarms/Workspace Caption, DI/UI/resx/test; không sửa Server/DB/SDK/media. Phiếu `docs/tasks/2026-12-11-client-v2-p2-monitoring.md`; báo cáo trong `docs/client-v2/`.
- Bước tiếp: Claude review độc lập. Notification Center đầy đủ tách V2-05. UI đã duyệt; chưa kiểm cửa sổ thật/DPI/thiết bị.

### V2-02 — Alarm Center (UI-07) + Popup (UI-08), Mock
- Claude (tài khoản chính) · `main` · 2026-12-11. Phiếu `docs/tasks/2026-12-11-client-v2-p2-alarm.md` — chủ dự án duyệt phạm vi + Q1–Q6 theo đề xuất.
- **Đã commit `b3f6d7e`.** Build solution 0 cảnh báo; Presentation 74, Services 25, UI 1 đạt; ảnh `docs/ui-preview/client-v2/p2/`. Kết quả chi tiết: mục 6 phiếu.
- Chờ chủ dự án: kiểm UI / cửa sổ thật (popup không lấy focus, drill từ Dashboard); sau đó Codex review.
- Tệp: Presentation `Contracts/AlarmContracts.cs`, `Models/AlarmModels.cs`, `Modules/Alarms/*`, `ClientViewModel`; Services `Mock/MockAlarmWorld.cs`, `MockAlarmService.cs`, `MockBackend.cs`;
  WPF `Modules/Alarms/*`, `Services/UiServices.cs`, `App.xaml.cs`, `Shell/MainWindow.xaml(.cs)`, resx; test Presentation / Services / UI.

### V2-03 — Dashboard V2 theo phong cách thống kê sự kiện
- Claude (tài khoản chính) · `main` · 2026-12-11. Mockup đã duyệt: `docs/ui-preview/client-v2/mockups/dashboard-thong-ke.html`.
- Phiếu `docs/tasks/2026-12-11-client-v2-dashboard-thong-ke.md` (Q1–Q5 duyệt theo đề xuất). **Đã commit** ("V2-03: …"). Build solution 0 cảnh báo; Presentation 49, Services 19, UI 1 đạt.
- Tệp: Dashboard (Presentation `DashboardViewModel`, `StatisticsProjection`; Models / Contracts), `MockBackend`, WPF `DashboardView`, `Shared/Charts/Charts.cs`, theme, resx, test, ảnh `04-dashboard-*`.
- Chờ chủ dự án: kiểm cửa sổ thật (nhấp drill, tooltip, hẹn giờ làm mới); sau đó Codex review.

### V2-01 — Client mới chạy Mock
- 2026-12-11 (Claude): gộp Camera + Xem camera thành một tab "Camera" (khoá `CameraViewer`; khoá cũ `Cameras` trong cấu hình đã lưu được đổi); xoá màn danh mục. Build 0 warning; Presentation 26 + Services 12 + UI 1 pass; đã commit ("V2-01: Gộp …"), chưa kiểm cửa sổ thật. Chi tiết: `docs/client-v2/IMPLEMENTATION_STATUS.md`.
- 2026-12-11: viewer theo CMS Alarm x64 đã có tree, kéo thả, zoom, fullscreen, lưu bố cục cục bộ theo tài khoản. Build 0 warning/error; 25 Presentation + 12 Services + 1 UI pass. Phiếu docs/tasks/2026-12-11-client-v2-camera-x64-ui.md; ảnh 07/08 cập nhật và 09 fullscreen. Dừng chờ chủ dự án kiểm UI/review Claude.
- 2026-12-11: bổ sung Camera/Xem camera Mock theo duyệt, lưới 1/4/9/16. Build 0 warning/error; 21 Presentation + 11 Services + 1 UI pass. Phiếu docs/tasks/2026-12-11-client-v2-camera-mock.md; ảnh 06/07/08 tại docs/ui-preview/client-v2/p1. Dừng chờ duyệt UI/review Claude.
- Bổ sung nút × từng tab theo duyệt: Home luôn giữ, tab ghim không đóng; build 0 warning/error, Presentation 18/18 và UI 1/1 pass. Ảnh 05-workspace-tabs Dark/Light VI/EN đã xuất, chờ kiểm UI.
- Bổ sung logo Login theo mẫu được duyệt: vector khiên/sáu nút, Dark/Light; build 0 warning/error, UI harness chạy lại 1/1 pass, ảnh Login đã cập nhật. Chờ chủ dự án kiểm hình.
- Codex · main · 2026-12-10; chủ dự án đã duyệt D1–D5, phiếu docs/tasks/2026-12-10-client-v2-p1.md.
- Đã tạo 3 project CMSAlarmNext.Client mới + 3 test và thêm Solution; Login/Shell/Home/Dashboard chạy Mock, Dark/Light VI/EN.
- Build 0 warning/error; Presentation 16/16, Services 10/10, UI harness 1/1; 16 ảnh chính + 3 ảnh layout ở docs/ui-preview/client-v2/p1.
- Đã commit 85a696c trên main theo yêu cầu chủ dự án; chưa push; chưa kiểm DPI thực/hai màn hình/soak. Hồ sơ tự kiểm và cách chạy: docs/client-v2/TEST_REPORT.md, IMPLEMENTATION_STATUS.md.
- DỪNG chờ chủ dự án kiểm UI; scope/ledger đã sẵn cho Claude review độc lập. Không sửa Server/DB/Client cũ/package chung.
### CLN-01 — Gỡ client WPF cũ (`CmsAlarmNext.Desktop`), chuyển hẳn sang client V2
- Tài khoản / nhánh / bắt đầu: Claude (tài khoản chính) · `main` · 2026-12-11 — chủ dự án duyệt trong chat
- Backup: tag `backup/desktop-client-v1` (= `70847a1`) + `D:\My Projects\Github\cms-alarm-next.backup-desktop-20261211.zip` (kèm phần PA3 chưa commit + patch)
- Đã gỡ khỏi solution và xoá: `Desktop`, `Desktop.Presentation`, `Client.Sdk.Fake`, `Desktop.Tests`, `Desktop.Presentation.Tests`; tệp PA3 ở gốc / phiếu / review PA3.
  Giữ `Client.Sdk` (hợp đồng API cho V2 ở P5), `Shared/MapView` (Server.Ui dùng). Bỏ gói `WPF-UI`, `GMap.NET.WinPresentation`.
- Bỏ khỏi tệp này các việc chỉ thuộc client cũ: PA3, TQ-01, TQ-01b, VMC-1, VMC-3, phần client VMC-2, TB-*, GIS-05a/b (xem tag backup).
- Đã commit (commit "CLN-01: …", gồm cả phiếu V2-02). Build solution 0 cảnh báo, toàn bộ test đạt (2026-12-11).
- Bước tiếp theo: V2-02 đã xong mã (khối V2-02 ở trên).

### VMC-2 — Nguồn nền GIS (phần Server còn hiệu lực; phần client đã gỡ cùng client cũ)
- Phiếu: `docs/tasks/VMC-2-nguon-nen.md` — 2b (Core, migration `GeoBasemaps`, Server UI) đã commit `6d7095b`
- Chờ chủ dự án: xem F5 Server UI ô "Nền bản đồ"; chạy test PG migration `GeoBasemaps` trên `cmsnext_test_a`; sau đó Codex review

Mẫu khối:

```markdown
### <Mã phiếu> — <tên ngắn>
- Tài khoản / nhánh / bắt đầu: Claude 1 · `main` · 2026-12-05
- Phiếu / kế hoạch: `docs/tasks/<...>.md`
- Tệp đang sửa: `...`
- Đã xong: ...
- Bước tiếp theo: ...
- Chưa commit / chưa kiểm: ...
- Chờ chủ dự án: ...
```

## 4. Chờ chủ dự án

| Việc | Phiếu |
|---|---|
| Xem trên cửa sổ thật (F5) | **VMC-2** (Server UI: ô "Nền bản đồ"); **GIS-04** (Server UI "Toàn quốc": site có huy hiệu ARM, nhấp đúp mở mặt bằng); **MAP-07** (nón góc nhìn camera, tay cầm xoay khi sửa); **MAP-06** (Server UI, dữ liệu mẫu `--no-db`: chuột phải đầu vào → "Thử báo động"; xoá kênh / camera đang có trên bản đồ); DN-02, HT-01, CAM-05, LCB-05, MAP-04b, MAP-05; **V2-01** (client V2 chạy Mock — `docs/client-v2/IMPLEMENTATION_STATUS.md`) |
| Nói rõ "nút vị trí ba trạng thái" (kế hoạch GIS 4.5 — máy Server không có GPS) | GIS-03 |
| Trả lời câu hỏi mục 6 kế hoạch client trực ban (âm thanh, mã kết quả đóng vụ, ưu tiên, ARM…) | `Ke-hoach-client-truc-ban.md` |
| Giao Codex "Làm theo docs/tasks/HT-03-csdl-sao-luu.md" (Claude chạy `codex exec` được nếu chủ dự án bảo) | HT-03 |
| Duyệt cách xử lý K1–K10 (thiết kế giao diện Luật của Codex) | LCB-05a |
| Quyết M2 (bố cục cửa sổ chính) | `2026-11-25-mainform-layout.md` |
| Chạy test tích hợp PostgreSQL (`cmsnext_test_a`, test xoá schema `public`) | DN-02, HT-01, CAM-02, DB-02, **GIS-02** (migration `GeoMaps`, cả Down), **MAP-07** (migration `CameraViews`, CHECK, Down; `DatabaseTests` đã thêm `_GeoMaps`), **GIS-04** (migration `SiteItems`, CHECK, RESTRICT, Down), **VMC-2** (migration `GeoBasemaps`, CHECK, Down; bản đồ GIS cũ ⇒ `google_map`) |
| Xác nhận các mục [Cần hỏi] kịch bản bản cũ | G1-D |
| Quyết định còn mở (cổng / HTTPS, bàn thử ADAM, SiteProcessor…) | `docs/Lo-trinh-trien-khai.md` mục 9 |
| Push `main` | — |

## 5. Xong mã — chờ Codex review

Chỉ `docs/reviews/2026-11-21-csdl-nen/` đã có `codex-v1.md`; các nhóm dưới chưa có vòng Codex nào. Quy trình: `docs/reviews/README.md`.

| Nhóm | Phiếu | Commit | Hồ sơ review |
|---|---|---|---|
| Trang Hệ thống (`Ke-hoach-he-thong.md`) | HT-01 — Codex làm, **Claude đã review** (không cần vòng Codex) | `5b917a1` | `2026-12-05-he-thong-ht01/` |
| Hộp đăng nhập nổi (`docs/tasks/2026-12-05-login-modal.md`) | LOGIN-MODAL — Codex làm, **Claude đã review + sửa 4 P3** (không cần vòng Codex); chủ dự án đã xem F5 | `26b4074` | `2026-12-05-login-modal/` |
| Trang Người dùng (`Ke-hoach-dang-nhap.md`) | DN-02 (+ bỏ chữ / nút đăng nhập trong trang ở `5b917a1`) | `d22f038` | chưa tạo |
| Quản lý theo site (`Ke-hoach-quan-ly-site.md`) | GD-05a…h, GD-05j, GD-05k (GD-05i là công cụ dữ liệu thử, xong) | `922636d` … `7c56117` | chưa tạo |
| Device Gateway (`Ke-hoach-device-gateway.md`) | DG-01, DG-02 — đã chạy thật ADAM 192.168.0.168 (chỉ đọc) | `f080609`, `c3648b7` | chưa tạo |
| Bản đồ (`Ke-hoach-ban-do.md`, `Ke-hoach-ban-do-gis.md`) | MAP-01…05; MAP-06 (báo động, số mục ở hộp xoá); GIS-01 (lõi GIS); GIS-02; GIS-03a, GIS-03b (sửa / bố trí GIS, hộp "Cài đặt nền GIS"; có sửa lõi `MapWarnings`); MAP-07 (hướng camera); GIS-04 (mục Site, ARM) | `01ea9b6` … `a277d10`, `99e92df`; GIS-01 `4889bd4`; GIS-02 `a64dbff`; GIS-03a `d4ae072`; GIS-03b `1dad193`; MAP-07 `c8dc85f`; GIS-04 `17ce708` | MAP-06: `2026-12-05-map06/` (chưa có vòng Codex) |
| Luật cảnh báo, danh bạ (`Ke-hoach-luat-canh-bao.md`) | LCB-01…05 | `7faf3ec` … `72f3799` | `2026-11-24-giao-dien-luat-canh-bao/` |
| Camera (`Ke-hoach-camera.md`) | CAM-01…07 | `27d0b5c`, `90d84ba`, `47f86ff` | `2026-11-23-camera/` |
| Giao diện Thiết bị, bố cục | GD-02b…g; `2026-11-25-devices-layout` D1 / D2 (phiếu ghi "chưa commit" — đã commit `29a48a0`); `mainform-layout` M1 | `fb97d12`, `1aa88fe`, `6cb85c0`, `3485ada`, `29a48a0` | `2026-11-21-gd02-thiet-bi/`, `2026-11-22-bo-ma-thiet-bi/` |
| Đăng nhập, CSDL | DN-01, DB-01, DB-02, GD-01b | `4e48d31`, `6cb85c0`, `a732bb5` | `2026-11-22-dang-nhap-csdl/`, `2026-11-22-thanh-tieu-de/` |
| Phiếu repo cũ (`lane/a`, `lane/b`) | G1-00, G1-01, G1-B1, G1-B2 (đã chuyển vào repo bằng DG-01); G1-B4 (chưa chuyển); G1-D (tài liệu) | — | — |

## 6. Việc tiếp theo

**Hướng ưu tiên (chủ dự án chốt 2026-12-05, `docs/Lo-trinh-trien-khai.md` D8):** **tạm dừng kết nối thiết bị thật** — không làm tiếp driver /
Device Gateway, không chạy với ADAM thật, tới khi chủ dự án có thiết bị. **Tập trung hoàn thiện giao diện và các tính năng khác**; chỗ cần tín hiệu
thiết bị thì dùng nguồn mẫu / driver giả.

**Chủ dự án chọn 2026-12-05 (làm theo thứ tự):**
1. ~~DN-02 — trang Người dùng~~ — xong mã 2026-12-05, commit `d22f038`; chờ chủ dự án xem (F5) + Codex review; phiếu `docs/tasks/DN-02-trang-nguoi-dung.md`.
2. **Luồng sự kiện** — nguồn mẫu / driver giả → sự kiện → vụ báo động, ARM theo site tác động luật (G1-A2 → G1-A3 → G1-A4). Cần kế hoạch riêng.
   Hai việc ít chạm chung tệp (DN-02: trang Người dùng + Directory; luồng sự kiện: EventAlarm + vai trò Server) ⇒ có thể chia cho hai tài khoản khi đã duyệt.
3. **Module Hệ thống** (chủ dự án yêu cầu 2026-12-05, giao Codex) — kế hoạch `docs/Ke-hoach-he-thong.md` **đã duyệt 2026-12-05** (Q1–Q7 theo đề xuất).
   Phiếu làm **tuần tự** (cùng sửa `SystemPage.cs`, resx, `Core/Settings`): ~~HT-01 (Codex)~~ xong `5b917a1`, Claude đã review → **HT-03 (Codex)** → HT-02 (Claude).
   Claude review phiếu của Codex. Codex chạy được từ phiên Claude: `codex.exe exec` trong thư mục cài Codex Desktop (không có trong PATH).
   Khi Codex đang làm một phiếu: tài khoản Claude **không sửa** tệp trong mục "Được sửa" của phiếu đó. HT-04 (Dọn dữ liệu) sau G1-A2.
4. **Bản đồ đợt 2 — mặt bằng + GIS** (chủ dự án yêu cầu và duyệt 2026-12-05, nền GIS dùng **GMap.NET**, tham khảo bản đồ VMSPro.Client) — kế hoạch
   `docs/Ke-hoach-ban-do-gis.md`. Thứ tự: ~~MAP-06~~ (`99e92df`, chờ F5) → ~~GIS-01~~ (`4889bd4`) → ~~GIS-02~~ → ~~GIS-03~~ (03a `d4ae072`, 03b `1dad193`) → ~~MAP-07~~ (`c8dc85f`) → ~~GIS-04~~ (`17ce708`) → ~~TB-09~~ (`8c41c2f`) → ~~TB-10~~ (`b7992ff`) → ~~GIS-05a~~ (`8eff041`) → ~~GIS-05b~~ (đã commit) → **bản đồ client theo VMSPro.Client** (chủ dự án yêu cầu 2026-12-06: giao diện + thao tác như VMSPro, giữ bộ vẽ chung; lấy nền Google / OSM + tìm Nominatim; lưu khung mặc định, tải trước / offline, Ctrl + kéo chọn vùng — kế hoạch `docs/Ke-hoach-ban-do-client-vmspro.md` đã duyệt; ~~VMC-1~~ (commit "VMC-1: …") → ~~VMC-2~~ (`6d7095b`) → ~~VMC-3~~ (commit "VMC-3: …")).
   MAP-06 / GIS-03 / MAP-07 / GIS-04 sửa resx Server UI ⇒ không làm song song khi Codex đang làm HT-03.

Việc ứng viên khác (chưa chọn):
- Giao diện Server — trang còn là "sẽ làm": **Bản quyền** (GD-04), tab **Email / SMS / Zalo** của trang Thông báo (chỉ cấu hình, không gửi thật).
- Giao diện: nút chính (`UiTheme.StylePrimary`) khi tắt vẫn nền xanh, trông như đang bật — review HT-01 S1.3, chủ dự án duyệt làm phiếu riêng.
- Tính năng: hộp **Thử luật** (LCB-06); luồng sự kiện → vụ báo động với nguồn mẫu (G1-A2 → G1-A4; G1-A4 dựng `RuleContext` từ `IArmStateStore`
  để ARM theo site tác động luật); nguồn thật cho sự cố / máy trạm / dịch vụ (đang "—" khi chạy CSDL); test tự động cho `LocalSeed`.
- Chất lượng: Codex review các nhóm ở mục 5 → sửa P0 / P1; G0-B `build.ps1` + `ArchitectureTests`.
- Tạm dừng (D8): thử Device Gateway / driver với ADAM thật, G1-B3 (72 giờ), G1-E2E.
