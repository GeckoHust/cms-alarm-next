# CAM-04 — VMS Core: tiến trình, API, hook, đăng ký luồng — 2026-11-24

Trạng thái: Chờ kiểm tra (2026-11-24: xong mã + test, đã thử Core thật; commit `27d0b5c`)
Loại: Tích hợp tiến trình
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 3 (G0), mục 4 (VMS Core).

## Bối cảnh
Camera trực tiếp đi qua VMSCoreServer như CMS cũ. Chủ dự án cho phép chép `vmscore` sang `.run\vmscore` và chạy thử (loopback, cổng trống, nguồn giả).

## Yêu cầu / tiêu chí nghiệm thu
1. **Thử Core thật trước** (ghi kết quả vào phiếu): `-c` / `--log-dir`, nghe loopback, escape mật khẩu trong link, Digest bằng HA1 qua hook, khởi động lại, thoát khi có Core khác.
2. `VmsCoreProcess`: cấu hình như CMS cũ, Job Object, giám sát 10 s, backoff ≤ 60 s, chỉ dừng bản đúng đường dẫn của mình, cổng RTSP cấu hình / tự chọn bỏ qua cổng bận, báo rõ khi có Core khác trong phiên.
3. `VmsCoreClient` + `ProxyRules` (từ `CoreRestartRules` của VMSPro): phân loại phản hồi, sổ proxy, không thêm lại khi luồng chỉ vắng.
4. `VmsCoreHookServer`: loopback, mã bí mật trong đường dẫn, realm / auth trả HA1, camera lạ / tắt / không giải mã được ⇒ từ chối.
5. `DirectStreamManager`: luồng chính + phụ, đăng ký lại sau khi Core lên (50 ms, ≤ 8, online trước), thử lại 60 s + jitter (≤ 4), lỗi 401 ⇒ 10 phút; kiểm tra kết nối qua luồng tạm luôn gỡ.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Media/**` (cổng `IVmsCore`, `ProxyRules`)
- `src/Server/CmsAlarmNext.Infrastructure/Media/VmsCoreClient.cs`; `src/Server/CmsAlarmNext.Server/Media/*` (mới)
- `tests/*` (Core, Infrastructure, Server.Ui)
- docs/tasks/CAM-04-vms-core.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Không giết tiến trình theo tên; `V01CoreServer` của ViewPro.Central đang giữ 8554 / 10248.
- Không chép `config.ini` / log của CMS cũ (có secret).
- Lỗi lấy danh sách luồng ≠ danh sách rỗng.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Core giả: trùng, hết giờ, danh sách lỗi, khởi động lại; hook: sai mã đường dẫn, camera lạ, HA1.
- Core thật: chạy xong dừng đúng tiến trình mình khởi động.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa:
  - Core: `Media/Model/{VmsCoreModels, ProxyRules, CoreHookRules, DirectStreams, SecretValue}.cs` (mới; `SecretValue` chuyển từ `CameraCatalogService`),
    `Media/Ports/IVmsCoreApi.cs` (mới).
  - Infrastructure: `Media/VmsCoreClient.cs` (mới).
  - Server: `Media/{VmsCoreConfig, MediaConfigFile, ChildProcessJob, VmsCoreEnvironment, VmsCoreHost, VmsCoreHookServer, DirectStreamManager}.cs` (mới).
  - Test: `ProxyRulesTests`, `VmsCoreClientTests`, `VmsCoreHostTests` (+ hook, cấu hình, Job Object, kiểm cổng), `DirectStreamManagerTests`, `RealVmsCoreTests`.
  - Dev: chép 13 DLL + 4 exe sang `.run\vmscore` (159 MB, git bỏ qua; không chép `config.ini` / log / js).
- **Đổi so với kế hoạch (có bằng chứng):**
  - Không khởi động Core khi máy có tiến trình `VMS.Server` hoặc `VMSCoreServer` khác, **ở mọi phiên Windows** (CMS cũ chạy thử rồi mới biết bị mutex). Lý do: VMSPro
    `MediaServer.KillMediaServerAsync` (dòng 884) giết và `CoreJobObject.AttachRunning` gắn **mọi** tiến trình tên `VMSCoreServer`, không xét đường dẫn.
  - `on_publish` có hook luôn từ chối: để trống như CMS cũ thì ai tới được cổng RTSP cũng đẩy được luồng vào Core. Đã xác nhận trên Core thật: trống ⇒ ffmpeg đẩy được sau
    0,2 s; có hook ⇒ bị từ chối (`RealVmsCoreTests.Publishing_into_core_is_refused`).
  - Tên lớp: `VmsCoreHost` (kế hoạch ghi `VmsCoreProcess`). Cổng RTSP lưu ở `mediaconfig.json` cạnh `dbconfig.json`; tệp hỏng ⇒ báo lỗi, không tự chọn cổng khác.
  - Nối vào `Program` / `DemoEnvironment` và tham số `--vmscore=` làm ở CAM-05 (chưa có chỗ dùng).
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 635/635 (Core 179, Infrastructure 160, Server.Ui 296; test PostgreSQL và Core thật tự bỏ qua). Test luồng / Core chạy lặp 5 lần ổn
  định. Phá thử 16 chỗ: 15 chỗ test đỏ, 1 chỗ là thay đổi tương đương. Chạy `RealVmsCoreTests` khi VMS Pro đang chạy: tự từ chối, không khởi động gì, PID VMS Pro không đổi.
- **Core thật** (2026-11-24, chủ dự án tắt VMS Pro; loopback, cổng trống, nguồn RTSP giả): `RealVmsCoreTests` **11/11 đạt**; xong không còn tiến trình `VMSCoreServer` / `ffmpeg`,
  `.run\vmscore` vẫn 17 tệp. Chạy lại khi VMS Pro đã tắt:
  `$env:CMSNEXT_TEST_VMSCORE="<repo>\.run\vmscore"; dotnet test tests\CmsAlarmNext.Server.Ui.Tests --filter RealVmsCoreTests`.

  | Điểm thử | Kết quả | Hệ quả |
  |---|---|---|
  | `-c`, `--log-dir`, `listen_ip=127.0.0.1` | Chạy đúng; API mở sau ≈ 0,2 s; không ghi vào thư mục chương trình; chỉ nghe loopback | Giữ thiết kế |
  | Thân HTTP kiểu chunked (`PostAsJsonAsync`) | **Core không đọc được ⇒ không trả lời** (lần chạy đầu đỏ cả nhóm) | Sửa `VmsCoreClient` dùng `StringContent` (có `Content-Length`) + test chặn tái diễn |
  | Secret sai, gọi từ 127.0.0.1 | **Vẫn `code 0`**, gồm `listStreamProxy` (có link nguồn kèm tài khoản camera) | Không sửa được từ phía CMS — ghi rủi ro ở kế hoạch mục 2 |
  | Mật khẩu escape `%XX` (`p@ss:w/rd#1?%`, tiếng Việt) | Camera giả nhận đúng | Giữ `RtspUrls.WithCredentials` |
  | Sai mật khẩu / cổng đóng | Phân loại đúng `Unauthorized` / `Refused` (≈ 2 s) | Giữ |
  | Người xem LAN: Digest với HA1 trả từ hook | Đúng mật khẩu xem được, sai bị từ chối | Giữ |
  | `addStreamProxy` trùng tên, link khác | `-1 This stream already exists` (như G0) | Sổ proxy quyết định |
  | Nguồn đang lên rồi mất | Biến khỏi danh sách sau ≈ 15 s, proxy vẫn còn; nguồn có lại ⇒ Core tự lên lại | Không thêm lại khi chỉ thấy vắng |
  | `delStreamProxy` | Luôn `code 0`, kể cả key không có | Như G0 |
  | Giết Core | Phiên mới sau ≈ 5 s, luồng được đăng ký lại | Giữ |
- Chưa kiểm / lý do: camera thật, xem từ máy khác, tường lửa — chủ dự án F5 (CAM-05).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
