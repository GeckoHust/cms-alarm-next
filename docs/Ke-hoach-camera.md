# Kế hoạch — Module Camera (cấu hình + trạng thái + VMS Core)

> Ngày: 2026-11-23 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-24**. Phiếu: `tasks/CAM-01…07`.
> Tiến độ 2026-11-24: CAM-01…CAM-06 commit `27d0b5c`; CAM-07 commit `90d84ba`, hồ sơ review `reviews/2026-11-23-camera/`. Còn chờ: chủ dự án F5 (VMS Pro / camera thật), test PostgreSQL, Codex review.
> Bước 0 đã xong: DB-02 + GD-02f/g commit `6cb85c0` trên `main` (gồm bản sửa mã 23001).

## 1. Bối cảnh

Trang Camera của giao diện Server đang là trang khung (`PageCatalog.Cameras` → `PlannedPage` GD-04); chưa có bảng camera, chưa gọi VMS Pro.
Sau đợt này: quản lý camera (VMS Pro và trực tiếp) lưu CSDL, nhập từ VMS Pro, camera trực tiếp chạy qua VMS Core, thấy trạng thái kết nối.

**Chủ dự án chốt 2026-11-23**
1. Phạm vi **cấu hình + trạng thái**; nguồn **VMS Pro + RTSP trực tiếp**.
2. **Camera trực tiếp luôn đi qua VMSCoreServer như CMS cũ** (phần mềm không tự nối thẳng camera): mở RTSP ra LAN có chọn cổng, người xem xác thực bằng
   tài khoản camera, luồng **chính + phụ**.
3. Mật khẩu camera / máy chủ VMS lưu **như VMS Pro** (`SecurityHelper.EncryptPassword`): AES-256-CBC, IV ngẫu nhiên, tiền tố `ENC1:`, khoá cố định trong chương trình
   (bỏ phương án AES-GCM + khoá bọc DPAPI — không cần thiết).
4. Giữ hạn chế **một Core trong một phiên Windows** như CMS cũ.
5. Cho phép chép `vmscore` sang `<repo>\.run\vmscore` và chạy thử trên máy dev (loopback, cổng trống, nguồn RTSP giả).
6. **Commit DB-02 + GD-02f/g trước** khi code Camera.
7. **VMS Pro là một loại camera** trong ô Loại camera (cạnh Hikvision, Dahua…): chọn **máy chủ VMS đã lưu** (nút [+] thêm máy chủ) rồi chọn **một kênh** trong danh
   sách camera của VMS Pro; mỗi kênh là một camera. Có thêm lệnh **Thêm nhiều kênh từ VMS Pro** (tích chọn nhiều kênh).

**Không làm đợt này:** xem hình / chụp ảnh, PTZ, clip báo động (`startRecord`), gắn camera ↔ vùng / luật / bản đồ, dò ONVIF, API / WPF.

## 2. Điểm cần biết

1. **Mật khẩu như VMS Pro:** chuyển máy / khôi phục sao lưu không phải nhập lại. Đánh đổi: ai có chương trình (hoặc mã nguồn) và CSDL thì giải mã được — khoá nằm
   trong repo nên repo phải private, bản phát hành qua obfuscation. Khoá **sinh mới cho CMS Next**, không dùng lại khoá của VMS Pro. `dbconfig.json` giữ nguyên DPAPI.
2. **VMS Pro chỉ có HTTP** và ghi body `get_token` ra log Debug ⇒ dùng tài khoản VMS riêng cho CMS, chỉ quyền xem.
3. **Khác VMS Pro / CMS cũ, cố ý:** giải mã lỗi ⇒ "cần nhập lại mật khẩu" (VMS Pro trả chuỗi rỗng); hook trả **HA1** thay mật khẩu rõ và có mã bí mật trong đường dẫn hook; luồng đăng ký hỏng được **thử lại** (CMS cũ bỏ tới lần khởi động
   sau); Core lỗi ⇒ camera **Chưa rõ**, không tự về kết nối thẳng.
4. **Core kéo liên tục** cả luồng chính và phụ của mọi camera trực tiếp đang bật (như CMS cũ) ⇒ tốn băng thông dù chưa ai xem.
5. Cổng RTSP mở ra LAN cần luật tường lửa — việc của bộ cài; đợt này chỉ ghi hướng dẫn.
6. Excel không chứa mật khẩu; đặt tài khoản nhiều camera bằng Sửa hàng loạt.
7. **Lỗi có sẵn của DB-02** cần sửa trước (bước 0).
8. **VMS Core không kiểm secret với lời gọi từ 127.0.0.1** (đo 2026-11-24, CAM-04): chương trình khác chạy trên chính máy Server đọc được link nguồn kèm tài khoản camera qua
   `listStreamProxy`. Như CMS cũ / VMS Pro (cùng exe); máy Server chỉ nên chạy phần mềm tin cậy. Cổng API không mở ra LAN.

## 3. Căn cứ đã kiểm (VMSPro HEAD `31a6634d`, CMS cũ `cms_alarm_x64`)

| Điểm | Kết quả | Hệ quả |
|---|---|---|
| `CurrentState` VMS (`CameraController.cs:395,475,508`) | **-1** mất / vượt license · **0** đang khởi động · **1** có · **2** đang ghi | `0` ⇒ Chưa rõ; ghi chú CMS cũ "0 = mất" là sai |
| `get_recording_status` / `get_camera_list` | Chỉ camera user được xem; danh sách có `Enable`, `LicenseLimited`, codec, link RTSP, không có mật khẩu | Hỏi định kỳ bằng lệnh đầu; không đọc `LiveVideoUrl` |
| Phiên VMS | 403 sai tài khoản; 503 hết phiên; 401 mất token | Một token mỗi máy chủ, `X-Client-Type: CmsAlarmNext`, 401 ⇒ đăng nhập lại 1 lần |
| Exe Core | CMS cũ và VMSPro **cùng byte** (18/9) | Dùng số đo G0 của VMSPro (`Ke-hoach-Dung-lai-luong…` mục 8.1) |
| G0: `addStreamProxy` trùng | `-1 "This stream already exists"` **bất kể URL** | Sổ proxy trong RAM quyết định, theo `CoreRestartRules` |
| G0: lần kéo đầu hỏng | Core **xoá** proxy; đã lên rồi mới mất thì Core **tự kéo lại** | Hỏng ⇒ mình thử lại; đã lên ⇒ **không** thêm lại khi thấy vắng |
| G0: client hết giờ 10 s | Core vẫn giữ proxy tới ≈ 30 s | Kết quả "chưa rõ", không phải hỏng |
| G0: `delStreamProxy` | Luôn `code 0` | Không dùng để biết key có tồn tại |
| Máy dev | `V01CoreServer` (ViewPro.Central, phiên 0) giữ 8554 / 10248 | Chọn cổng tự động phải bỏ qua cổng bận |
| Mẫu RTSP | Hikvision `/PSIA/streaming/channels/{ch}0{1,2}`, Dahua `/cam/realmonitor?channel={ch}&subtype={0,1}` giống nhau ở CMS cũ và VMSPro; KBVISION: VMSPro dùng mẫu Dahua, CMS cũ dùng link XMeye có mật khẩu trong đường dẫn | KBVISION theo mẫu Dahua; không làm mẫu XMeye |
| PostgreSQL 18.6 | FK RESTRICT trả **23001**; `EfDeviceStore.cs:190` chỉ bắt 23505 / 23503 | Xoá site đang dùng ném lỗi thô. Chưa chạy để tái hiện |

## 4. Thiết kế

**Phân lớp** (luật ở Core, không viết trong `Demo/`)

| Nơi | Nội dung |
|---|---|
| `Core/Media/Model` | `Camera`, `VmsServer`, `CameraRules`, `RtspUrls`, `ProxyRules` (chuyển từ `CoreRestartRules` của VMSPro), `CameraStatusTracker` |
| `Core/Media/Ports`, `UseCases` | `ICameraStore`, `ISecretProtector`, `IVmsProApi`, `IVmsCore`, `ISiteDirectory`; `CameraCatalogService` (kiểm lại `cameras.manage`), `VmsImportPlanner` |
| `Infrastructure/Media`, `/Security` | `CameraEntities`, `EfCameraStore`, `VmsProApiClient`, `VmsCoreClient`, `DevicePasswordCipher` (`ENC1:`) |
| `Server/Media` | `VmsCoreProcess`, `VmsCoreHookServer`, `ChildProcessJob`, `DirectStreamManager`, `CameraStatusMonitor`, `CameraCatalog` (cầu nối Ui) |
| `Server.Ui` | `Data/Cameras.cs`, `Pages/CamerasPage.cs` + hộp thoại, `Cameras/CameraWorkbook.cs` |

**Ghi dữ liệu:** trạng thái bất biến → hàm thuần áp luật → so khác biệt → một giao dịch kèm `audit_log` → công bố. Xung đột `revision` / commit không rõ ⇒
đọc lại CSDL. Chưa nạp được ⇒ từ chối ghi. `--no-db` dùng nơi lưu trong bộ nhớ, **cùng luật**.

**Model:** `CameraType { VmsPro, Hikvision, Dahua (cả KBVISION), Uniview, UniviewNvr, CustomRtsp }` — một danh sách cho ô Loại camera. Kết nối theo loại:
`VmsProConnection(ServerId, ExternalId = id kênh trên VMS)` | `VendorConnection(Host, Port, Channel)` (link suy ra theo mẫu `Configuration.CreateVideoURL.cs`) |
`CustomRtspConnection(MainUrl, SubUrl?)`. Camera VMS Pro đi qua VMS Pro, không qua Core của CMS. Chống trùng theo **khoá luồng** SHA-256 (gồm query), không theo IP.
Link có `user:pass@` ⇒ tách vào ô riêng; mật khẩu trong query ⇒ từ chối. Mọi log dùng link đã che.

**CSDL — migration `Cameras`** (Up + Down, sau `Devices`): `vms_servers`, `cameras` (xoá mềm, `revision`, CHECK theo nguồn, unique partial, FK site / máy chủ
RESTRICT). Thông tin VMS / Core báo (codec, độ phân giải, trạng thái) chỉ ở bộ nhớ. Máy chủ VMS còn camera ⇒ không xoá; nhập lại camera đã xoá mềm ⇒ khôi phục.
Xoá site còn camera ⇒ `SiteNotEmpty` ở cả CSDL (23503 / 23001) và `--no-db` (hàm `siteInUse`).

**Bí mật:** cột mật khẩu lưu `ENC1:` + Base64(IV 16 byte + AES-256-CBC), rỗng = không có mật khẩu. Bộ nhớ và CSDL chỉ giữ bản mã; chỉ giải mã lúc gọi
VMS / đăng ký Core / trả hook; giao diện chỉ thấy `HasPassword`. Giá trị không có tiền tố hoặc giải mã lỗi ⇒ "cần nhập lại", không coi là trống. **Giữ mật khẩu cũ chỉ khi
host, cổng, tài khoản không đổi** (như `DatabaseSetupService.SameServerAndUser`).

**VMS Core** (làm lại từ `CMS/Video/CoreMediaServer.cs`, `VideoRelay.cs`)
- Chạy khi có ≥ 1 camera trực tiếp đang bật. Exe ở `{app}\vmscore` hoặc `--vmscore=`; chạy `-c` / `--log-dir` trỏ về thư mục dữ liệu (`.run` khi dev) để không ghi vào
  thư mục chương trình — nếu thử không được thì làm như CMS cũ. Job Object; chỉ dừng bản chạy đúng đường dẫn của mình.
- Cấu hình như CMS cũ: chỉ RTSP, API chỉ nhận loopback, secret ngẫu nhiên mỗi lần chạy, `apiDebug=0`. Cổng RTSP: cấu hình (bận ⇒ báo lỗi) hoặc tự chọn
  8554 → 8564 → …, bỏ qua cổng bận, máy có VMS Pro thì từ 8564. Lưu ở tệp cấu hình máy cạnh `dbconfig.json`.
- Luồng `cms/cam{guid}` và `cms/cam{guid}_sub`, kéo TCP; user / mật khẩu escape (kiểm ở bước thử).
- Giám sát 10 s, hỏng 3 lần ⇒ khởi động lại, backoff ≤ 60 s; thoát ngay và có mutex `VMSCoreServer` ⇒ báo "đang có VMS Core khác", gợi ý thêm camera vào VMS Pro.
- Core lên lại ⇒ đăng ký lại có nhịp 50 ms, ≤ 8 cùng lúc, camera đang online trước; thử lại luồng hỏng 60 s + jitter, ≤ 4; lỗi 401 ⇒ 10 phút (tránh khoá tài khoản camera).
- Hook loopback `on_rtsp_realm` / `on_rtsp_auth`: người xem từ chính máy ⇒ không hỏi; LAN ⇒ Digest bằng tài khoản camera (trả HA1). Camera lạ / đã tắt / không giải mã
  được mật khẩu ⇒ **từ chối**. Camera không có tài khoản ⇒ không hỏi, như CMS cũ.

**Trạng thái** (xét theo thứ tự; Chưa rõ luôn kèm lý do)

| Camera VMS Pro | Camera trực tiếp | Hiện |
|---|---|---|
| Tắt trong CMS | Tắt trong CMS | Đã tắt |
| Không gọi được VMS, 403, 503; vắng trong danh sách; `0`; license | Core không chạy; số liệu cũ > 30 s; vừa đăng ký < 15 s; kết quả thêm chưa rõ | Chưa rõ |
| VMS `Enable=false` | — | Đã tắt trên VMS |
| `1`, `2` | Có trong `getMediaList` kèm luồng video (hiện codec, độ phân giải) | Có kết nối |
| `-1` hai lần liên tiếp | Vắng 3 lần hỏi liên tiếp, hoặc Core trả lỗi rõ (sai tài khoản, sai link, từ chối) | Mất kết nối + lý do |

- VMS: 15 s + jitter, backoff ≤ 60 s; 403 ⇒ ngừng đăng nhập tới khi đổi cấu hình hoặc 30 phút. Core: hỏi 5 s; **lỗi lấy danh sách ≠ danh sách rỗng**.
- Kiểm tra kết nối camera trực tiếp: luồng tạm qua Core rồi luôn gỡ; Core không chạy hoặc quá 10 s ⇒ "chưa kiểm được". Kết quả gắn id + `revision`.
- `--no-db`, `--legacy-db`: camera mẫu, **không** mở socket, không chạy Core.

**Giao diện**
- Tab **Camera**: một danh sách chung (cột STT · Tên · Loại · Máy chủ VMS / địa chỉ · Kênh · Site · Codec · Trạng thái); tìm, chip trạng thái, lọc site / loại; Thêm, Sửa,
  Kiểm tra kết nối, Xoá; menu Khác: Thêm nhiều kênh từ VMS Pro, Sửa hàng loạt (site, bật / tắt, tài khoản / mật khẩu), Khôi phục, Excel, Chọn cột.
- **Hộp Thêm / Sửa camera**: ô **Loại camera** quyết định các ô còn lại.

  | Loại | Ô nhập |
  |---|---|
  | VMS Pro | Máy chủ VMS (danh sách đã lưu + [+]) · **Kênh**: ô chọn có tìm theo tên / IP, mỗi dòng tên · IP · trạng thái trên VMS; kênh đã có trong CMS hiện "đã thêm", không chọn được |
  | Hikvision, Dahua, Uniview, NVR Uniview | Địa chỉ · Cổng RTSP (554) · Kênh (số) · Tài khoản · Mật khẩu |
  | RTSP tự nhập | Link luồng chính · Link luồng phụ (tuỳ chọn) · Tài khoản · Mật khẩu |
  | Chung | Tên camera (VMS Pro: tự điền tên kênh, sửa được) · Site · Bật · Ghi chú |

  Danh sách kênh lấy khi chọn máy chủ (chạy nền, giữ 60 s, có nút làm mới); VMS không trả lời ⇒ báo lỗi ngay trong hộp, không chặn sửa camera đã có. Đổi loại camera khi sửa ⇒ hỏi xác nhận.
- **Thêm nhiều kênh từ VMS Pro**: chọn máy chủ → lưới có ô tích: Mới · Đã thêm · Trùng IP camera trực tiếp (cảnh báo hai kết nối) · Không còn trên VMS; chọn site chung; thêm nguyên khối.
- Tab **Máy chủ VMS Pro**: thêm / sửa / xoá / kiểm tra (đăng nhập + đếm kênh); số camera đang dùng. Tab **VMS Core**: trạng thái, cổng RTSP, số luồng, lỗi gần nhất, khởi động lại.
Dùng lại `UiGrid`, `FormGrid`, `StatusChip`, `TabHeader`, `SitePicker`, `UiIcons`, `DeviceDialogBase`, `ConnectionTestResult`. Không thêm gói NuGet.

## 5. Các bước

| Bước | Nội dung | Ước lượng |
|---|---|---|
| **0** | `EfDeviceStore` bắt thêm `RestrictViolation` (23001), ghi vào phiếu DB-02. **Dừng: chờ chủ dự án commit hoặc ra lệnh commit** DB-02 + GD-02f/g | nhỏ |
| **1** | `docs/Ke-hoach-camera.md` (nội dung này), phiếu `docs/tasks/CAM-01…07`; cập nhật `Ke-hoach-giao-dien-server.md`, `Lo-trinh-trien-khai.md` | nhỏ |
| **CAM-01** | Core/Media: model, luật, `CameraCatalogService`; `DevicePasswordCipher` | 13 tệp, 1 100 dòng |
| **CAM-02** | Migration, `EfCameraStore`, xoá site còn camera | 9 tệp, 900 dòng |
| **CAM-03** | `VmsProApiClient`, `VmsImportPlanner` (danh sách kênh cho ô Kênh và hộp thêm nhiều kênh) | 5 tệp, 600 dòng |
| **CAM-04** | VMS Core: **thử Core thật trước** (tham số, escape mật khẩu, Digest HA1, khởi động lại) rồi `VmsCoreProcess`, `VmsCoreClient`, hook, `ProxyRules`, `DirectStreamManager` | 14 tệp, 2 000 dòng |
| **CAM-05** | Trang Camera 3 tab, hộp Thêm / Sửa theo loại, Thêm nhiều kênh, nối `DemoEnvironment` / `Program`. **Dừng cho chủ dự án F5** | 17 tệp, 3 400 dòng |
| **CAM-06** | `CameraStatusTracker`, `CameraStatusMonitor` (VMS + Core) | 6 tệp, 900 dòng |
| **CAM-07** | Excel, vai trò Media ở Tổng quan, hồ sơ review `docs/reviews/2026-11-23-camera/` | 6 tệp, 700 dòng |

Mỗi phiếu tự build + test xanh, ghi Kết quả; không commit khi chưa được yêu cầu.

**Tệp có sẵn phải sửa:** `CmsDbContext.cs` + snapshot, `UiServices.cs`, `UiOperation.cs` + resx VI / EN, `PageCatalog.cs`, `MainForm.cs` (nhãn nguồn),
`UiPreferences.cs` (`Save` giữ phần Cameras), `SiteManagerDialog.cs` / `DevicesPage.cs` (đếm camera), `DeviceDialogs.cs` (tách nhỏ `RunAsync`), `DemoDeviceCatalog.cs`
(`siteInUse`), `DemoServerStatusSource.cs`, `DemoEnvironment.cs`, `Program.cs`, `launchSettings.json`, `Demo/README.md`; test `DatabaseTests.cs` (danh sách bảng; test Down / Up
giả định `Devices` là migration cuối), `PreferencesAndFormatTests.cs`.

## 6. Kiểm chứng

- `dotnet build CmsAlarmNext.sln` 0 cảnh báo, `dotnet test CmsAlarmNext.sln`, dùng `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).
- **Core:** luật, khoá luồng (Dahua khác kênh không trùng), escape / che link, sổ proxy (ca `CoreRestartRules.Tests`), bảng trạng thái, thiếu quyền / chưa nạp, đổi host giữ mật khẩu ⇒ từ chối.
- **Infrastructure / Server:** mã hoá `ENC1:` (hai lần mã hoá khác nhau, mật khẩu tự bắt đầu bằng `ENC1:` vẫn đúng, bản mã hỏng ⇒ báo lỗi chứ không trả rỗng), VMS giả (403 / 503 / 401 / JSON hỏng), Core giả (trùng, hết giờ, danh sách lỗi,
  khởi động lại), hook (sai mã đường dẫn, camera lạ, HA1); mật khẩu không có trong log / lỗi.
- **Core thật trên máy dev** (đã cho phép): `.run\vmscore` (chỉ exe + DLL, không chép `config.ini` / log), `listen_ip=127.0.0.1`, cổng trống, nguồn RTSP giả có Digest; xong dừng
  đúng tiến trình mình chạy. Không đụng `V01CoreServer`.
- **Ui:** dựng trang không mở socket, VI / EN, icon, Excel không có mật khẩu, ảnh harness.
- **PostgreSQL** (`cmsnext_test_a` bị xoá sạch): **hỏi trước khi chạy**.
- **Chủ dự án F5:** cập nhật lược đồ, máy chủ VMS thật, camera trực tiếp thật, xem `rtsp://` bằng VLC từ máy khác, rút mạng camera, tắt VMS Server (phải ra "Chưa rõ"), giết
  VMSCoreServer (luồng phải tự có lại). Claude không tự nối VMS / camera thật.
