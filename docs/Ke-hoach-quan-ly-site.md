# Kế hoạch — Giao diện Server quản lý theo Site (kiểu web admin VMS Pro)

> Ngày: 2026-11-27 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-27; đã làm GD-05a…j, commit trên `main` (2026-12-04), chờ Codex review**.
> Phiếu: `tasks/GD-05a…GD-05j`. Tiến độ: mục 3.
> Căn cứ: ảnh web admin VMS Pro (Tổng quan hệ thống: thẻ từng máy chủ, "Mở bảng điều khiển"; menu "Cấu hình theo server" / "Cấu hình chung";
> ô chọn server ở thanh trên), `Ke-hoach-giao-dien-server.md` mục 17 (site một cấp, GD-02f), `Ke-hoach-luat-canh-bao.md` mục 3.4 (ARM theo site).

## 1. Bối cảnh

Chủ dự án muốn giao diện Server giống web admin VMS Pro: trang **Tổng quan hệ thống** hiện thẻ từng **site**, bấm vào site để cấu hình / quản lý
mọi thứ của site đó. Thay "máy chủ VMS" bằng "site".

Hiện trạng (khảo sát 2026-11-27):
- `Shell/MainForm.cs`: `MaterialDrawer` + `TabControl`, menu phẳng 10 mục (`Shell/PageCatalog.cs`), không có tiêu đề nhóm.
- Site một cấp (GD-02f): `DeviceSite`, `IDeviceCatalog.GetSites / CreateSiteAsync / UpdateSiteAsync / DeleteSiteAsync`; quản lý chỉ qua hộp
  `Pages/SiteManagerDialog.cs` mở từ trang Thiết bị.
- Thiết bị, Camera, Luật (`RulesPanel`) mỗi trang có ô lọc site riêng; Bản đồ (`MapTreePanel`) nhóm cây theo site.
- ARM: chỉ có model `Core/EventAlarm/Model/ArmStates.cs` (`ArmGroup(SiteId?)`, mặc định `Unknown`); chưa có kho lưu, lệnh, giao diện.
  `RuleContext` chưa được dựng ở đâu (luồng sự kiện G1-A4 chưa có).
- Báo động: `MapAlarmBoard` giữ báo động đang nháy theo đầu vào; `AlarmSummary` chỉ có số tổng.

**Chủ dự án chốt 2026-11-27**

| # | Chốt | Hệ quả |
|---|---|---|
| 1 | Bố cục như web admin VMS Pro | Tổng quan = thẻ site; menu hai nhóm; ô chọn site trên dải đầu |
| 2 | **Tự vẽ menu trái** có tiêu đề nhóm | Thay `MaterialDrawer` bằng `NavMenu` |
| 3 | **Làm luôn ARM / DISARM và báo động theo site** | Thêm kho ARM (CSDL + bộ nhớ), lệnh có quyền + xác nhận + nhật ký. Trước đây để G1-A5 — nay kéo lên |
| 4 | Site **một cấp** | Không đổi luật tên / xoá / Excel của GD-02f |

## 2. Phương án

### 2.1 Phạm vi site đang làm việc — `Shell/SiteScope.cs`
- `SiteScope.Current`: Tất cả site / Chưa có site / một site (Guid); sự kiện `Changed`. Đưa vào `PageContext`.
- Site đang chọn bị xoá ⇒ về "Tất cả site". Nhớ lựa chọn gần nhất trong `UiPreferences` (lỗi lưu chỉ ghi log).

### 2.2 Khung cửa sổ — `NavMenu`, `PageCatalog`, `MainForm`
- `Controls/NavMenu.cs` tự vẽ (Dock Left): tiêu đề nhóm, icon FontAwesome, mục đang chọn tô accent, cuộn khi thiếu chỗ. `TabControl` vẫn chứa trang.
- `PageDefinition.Group`: System / Site / General. Thứ tự:
  - **Tổng quan hệ thống**
  - **Cấu hình theo site:** Bảng điều khiển, Bản đồ, Thiết bị, Camera, Luật cảnh báo
  - **Cấu hình chung:** Site, Thông báo, Người dùng, Hệ thống, Giấy phép, Nhật ký
- Dải trên: ô chọn Site (danh sách cố định, nạp lại khi `IDeviceCatalog.ConfigurationVersion` đổi).

### 2.3 ARM / DISARM theo site
- Core `EventAlarm`: port `IArmStateStore`, use case `ArmControlService.SetAsync(group, target, expectedRevision, actor)`.
  Chỉ ghi `Armed` / `Disarmed`, không bao giờ ghi `Unknown`; chưa nạp / đọc lỗi ⇒ `Unknown` (không coi là DISARM); revision cũ ⇒ `ModifiedElsewhere`;
  mọi lệnh ghi nhật ký thao tác.
- Infrastructure: bảng `arm_states` (khoá nhóm: site id hoặc "chưa có site"; `state`, `revision`, `changed_at timestamptz`, `changed_by`), migration Up/Down.
  Xoá site ⇒ dòng ARM của site đó bị xoá theo.
- Server: `--no-db` dùng kho bộ nhớ (mẫu); có CSDL dùng EF store, nạp vào bộ đệm ở nền.
- Giao diện: `IArmControl` (đọc bộ đệm, không đọc CSDL trên luồng giao diện). Quyền `UiOperation.Arm` / `Disarm` (`arming.control`), hộp xác nhận nêu tên site.
- **Giới hạn:** trạng thái ARM lưu và hiển thị được nhưng **chưa tác động luật** cho tới khi G1-A4 dựng `RuleContext` từ `IArmStateStore`.

### 2.4 Báo động theo site
- Đếm "đang báo" theo site từ `MapAlarmBoard` (đầu vào → kênh → thiết bị → site). Chữ hiển thị ghi rõ là đang báo (bảng nháy), chưa phải vụ báo động
  có vòng đời (G1-A4).

### 2.5 Trang Tổng quan hệ thống
- Hàng ô số: số site, thiết bị kết nối / tổng, mất kết nối, camera / mất kết nối, đang báo, site đang ARM.
- Lưới thẻ site (tự xuống dòng) theo tên, thêm thẻ "(Chưa có site)" nếu có đối tượng: chấm trạng thái, tên, mô tả, ARM, thiết bị kết nối / mất / tắt,
  camera, bản đồ, luật, đang báo; nút **Mở bảng điều khiển →** (đặt `SiteScope` + chuyển trang). Phần máy chủ / vai trò / CSDL giữ ở cuối trang.
- Chỉ dựng lại thẻ khi version dữ liệu đổi.

### 2.6 Bảng điều khiển site (mới)
- Tên site, ARM / DISARM, sửa tên / mô tả; ô số của site; thiết bị mất kết nối; đầu vào đang báo; lối tắt sang Bản đồ / Thiết bị / Camera / Luật.
- `SiteScope` = Tất cả ⇒ hướng dẫn chọn site + danh sách site rút gọn.

### 2.7 Trang Site (mới, thay hộp Quản lý site)
- Lưới: Tên, Mô tả, ARM, Thiết bị, Camera, Bản đồ, Luật, Đang báo. Thêm / Sửa / Xoá (dùng lại `SiteEditDialog`, luật `SiteNotEmpty`), ARM / DISARM nhiều site
  (xác nhận một lần, báo kết quả từng site), Mở bảng điều khiển. Menu "Quản lý site…" ở trang Thiết bị chuyển sang trang Site.

### 2.8 Trang theo site bám `SiteScope`
- Site cụ thể: ô lọc site của trang khoá theo site, thêm mới mặc định site đó. "Tất cả site": như hiện nay. Một chiều: lọc trong trang không đổi `SiteScope`.
- Bản đồ: cây chỉ hiện nhóm của site + nhóm "(Chung)".

### 2.9 Chữ
- Khoá VI + EN trong `Strings.resx` / `Strings.en-US.resx`. Giao diện Server chỉ dùng resx (không có chữ dùng chung với web / mobile).

## 3. Phiếu

| Phiếu | Nội dung | Phụ thuộc | Tiến độ (2026-12-04) |
|---|---|---|---|
| GD-05a | `SiteScope`, `NavMenu`, nhóm menu, ô chọn site | — | Xong, commit `922636d`; chờ review |
| GD-05b | ARM theo site: port, use case, bảng `arm_states`, kho bộ nhớ, `IArmControl` | — | Xong, commit `9643520`, gộp `e3dc243`; chờ review |
| GD-05c | Tổng quan hệ thống (thẻ site) + báo động theo site | GD-05a, GD-05b | Xong, `922636d` + ARM trên thẻ `c8bced4`; chờ review |
| GD-05d | Bảng điều khiển site + trang Site | GD-05a, GD-05b | Xong, `1fce941`; chờ review |
| GD-05e | Thiết bị / Camera / Luật / Bản đồ bám `SiteScope` | GD-05a | Xong, `922636d`; chờ review |
| GD-05f | Site Local mặc định (`SiteId` null = Local ★) — thêm 2026-11-27 | GD-05a | Xong, `922636d`; chờ review |
| GD-05g | Đổi tên / mô tả Local (lưu `system_info`), chặn tên "Local" — thêm 2026-11-27 | GD-05f | Xong, `922636d`; chờ review |
| GD-05h | Server chỉ có Local: tỉ lệ không cắt, ẩn ô chọn site, nhóm bản đồ tên Local — thêm 2026-12-04 | GD-05f | Xong, `922636d`; chờ review |
| GD-05i | Công cụ `LocalSeed` + CSDL thử `cmsnext_local` (dữ liệu mẫu dồn về Local) — thêm 2026-12-04 | GD-05b, GD-05f | Xong, `e0788bd` |
| GD-05j | Soát giao diện khi chạy với CSDL thật: bỏ số mẫu, ô chưa rõ, báo Gateway tắt — thêm 2026-12-04 | GD-05d | Xong, `5f79d77`; chờ review |
| GD-05k | Ô số theo mẫu VMS Pro: số ngay dưới nhãn, màu nổi bật — thêm 2026-12-04 | GD-05c, GD-05d | Xong, `7c56117`; chờ review |

**Còn lại:** Codex review các phiếu; ARM chưa tác động luật (chờ G1-A4 dựng `RuleContext`); chưa thử Device Gateway bật với ADAM thật;
nguồn thật cho sự cố / máy trạm / dịch vụ (đang hiện "—" / chưa rõ khi chạy CSDL); công cụ `LocalSeed` chưa có test tự động.

Mỗi phiếu: build 0 cảnh báo, test, ảnh harness VI + EN, rồi Codex review theo `reviews/README.md`.

## 4. Kiểm thử chung
- `dotnet build CmsAlarmNext.sln`, `dotnet test CmsAlarmNext.sln`, `.\build.ps1 -ChecksOnly`.
- Ảnh harness: cửa sổ ẩn, `DrawToBitmap`, tệp sở thích riêng, `--no-db`; không bấm đổi ngôn ngữ trên máy chủ dự án.
- Chưa kiểm được: ARM tác động luật thật (G1-A4); thiết bị ADAM thật; xem bằng mắt trên cửa sổ thật (chủ dự án F5).
