# Tự review vòng 1 — Khung dự án CMS Alarm Next — 2026-11-20

Người review: **Claude** (tự rà, trước khi gửi Codex). Phạm vi: toàn bộ khung theo `scope.md` + tài liệu trong `docs/`,
thêm tiêu chí của chủ dự án: **chia giai đoạn, dễ triển khai, 2 tài khoản Claude làm song song được**.

Kết luận: 0 P0, 0 P1 · 5 P2 · 6 P3. Code khung chạy đúng tiêu chí mục 6; vấn đề chủ yếu ở **tính tái lập giữa hai máy / hai tài khoản**
và **tài liệu chưa đủ để người không có lịch sử trao đổi tự làm**. Đề xuất sửa gom vào phiếu `G0-R1` (xem `docs/Lo-trinh-trien-khai.md`).

### S1.1 [P2] Build không tái lập giữa hai máy / hai tài khoản
- Vị trí: `global.json` (`rollForward: latestFeature`), `Directory.Build.props` (`AnalysisLevel=latest`, `TreatWarningsAsErrors=true`).
- Kịch bản: máy B cài SDK 10.0.5xx (VS cập nhật) → bộ analyzer mới sinh cảnh báo mới → build máy B đỏ, máy A xanh với cùng mã nguồn.
- Khả năng: thỉnh thoảng (mỗi lần cập nhật VS/SDK).
- Đề xuất: `AnalysisLevel=10.0`, `rollForward=latestPatch`; CLAUDE.md ghi rõ dải SDK cần cài.

### S1.2 [P2] Test tích hợp đọc cấu hình máy thật
- Vị trí: `src/Server/CmsAlarmNext.Server/Program.cs` — luôn nạp `%ProgramData%\CMSAlarmNext\config\appsettings.json`.
- Kịch bản: từ giai đoạn 1, máy dev cũng cài Server bản thử (cấu hình có chuỗi kết nối CSDL, danh sách ADAM) → `WebApplicationFactory`
  dùng luôn cấu hình đó → test tích hợp ghi vào CSDL thử / mở kết nối tới ADAM thật. Hai luồng cùng một máy (D2) còn dùng chung thư mục
  này → cấu hình / log của luồng này lẫn sang luồng kia.
- Khả năng: thường (2 tài khoản cùng máy; máy dev cũng là máy thử cài đặt).
- Đề xuất: không nạp cấu hình máy khi môi trường là `Testing`; test tích hợp đặt `UseEnvironment("Testing")`; thêm test kiểm điều này.

### S1.3 [P2] Quy tắc chung của chủ dự án chỉ nằm trong hồ sơ người dùng
- Vị trí: `C:\Users\<user>\.claude\CLAUDE.md` (tiếng Việt, không tự commit/push, phân tích → chờ duyệt, không ghi CSDL khi chưa hỏi,
  Unknown ≠ thất bại, fail-closed, jitter/backoff, quy tắc C#…). Repo chỉ có phần quy trình Claude ↔ Codex.
- Kịch bản: tài khoản Claude thứ hai chạy với thư mục cấu hình Claude riêng → không đọc tệp này → có thể tự commit, ghi CSDL, trả lời tiếng Anh.
- Khả năng: thỉnh thoảng. Chủ dự án xác nhận 2 tài khoản **cùng một máy** (D2); nếu hai tài khoản dùng chung `C:\Users\<user>\.claude\`
  thì cả hai đọc được — nhưng chạy song song hai tài khoản thường cần thư mục cấu hình riêng (chưa xác minh cách anh chạy).
  Vẫn đề xuất sửa vì chi phí thấp và không phụ thuộc cách chạy.
- Đề xuất: chép quy tắc chung vào `docs/quy-tac-chung.md` và nạp từ `CLAUDE.md` bằng `@docs/quy-tac-chung.md`.

### S1.4 [P2] Tài liệu chồng chéo, khó dùng cho người không có lịch sử trao đổi
- Vị trí: `docs/` — 6 tài liệu thiết kế, nhiều mục "đã thay", kế hoạch GĐ0 còn mô tả thử nghiệm đã hoãn; chưa có tài liệu nói "làm gì tiếp theo".
- Kịch bản: tài khoản thứ hai đọc `Tu-van-CMS-Next-kien-truc.md` §3 (nay ở `docs/lich-su/`) (Edge tách riêng, MQTT) và làm theo phần đã bỏ.
- Khả năng: thỉnh thoảng.
- Đề xuất: `docs/Lo-trinh-trien-khai.md` là nguồn duy nhất về "làm gì, ai làm, theo thứ tự nào"; `docs/README.md` chỉ mục ghi rõ tài liệu
  hiện hành / lịch sử; chuyển tài liệu lịch sử vào `docs/lich-su/`.

### S1.5 [P3] `build.ps1` chưa làm 2 kiểm tra mà tài liệu đã hứa
- Vị trí: `build.ps1`; `docs/Cau-truc-du-an-cms-alarm-next.md` §5 (version thống nhất; kiểm khoá thiếu VI/EN).
- Kịch bản: thêm chữ vào `Strings.resx` mà quên `Strings.en-US.resx` → bản EN hiện chữ VI, build vẫn xanh.
- Đề xuất: thêm vào `build.ps1`: (1) `Version` trong `Directory.Build.props` = `version` trong `web/package.json`;
  (2) khoá resx VI = EN, khoá `web/locales/vi.json` = `en.json`.

### S1.6 [P3] Desktop chưa bắt lỗi toàn cục
- Vị trí: `src/Clients/CmsAlarmNext.Desktop/App.xaml.cs`.
- Kịch bản: lỗi chưa bắt ở giai đoạn 1 → app tắt không để lại log.
- Đề xuất: làm trong phiếu WPF đầu tiên (`G1-B4`): `DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException` + log tệp.

### S1.7 [P3] Server chỉ nghe `localhost:5080`, cổng/HTTPS chưa chốt
- Vị trí: `src/Server/CmsAlarmNext.Server/appsettings.json`.
- Kịch bản: cấu hình "Chuẩn" (máy trực khác máy chủ) không kết nối được. Hai luồng chạy Server cùng máy thì trùng cổng.
- Đề xuất: chốt cổng chính thức trước GĐ1 (quyết định D4 trong lộ trình); khi dev, luồng B chạy Server bằng `--urls http://localhost:5081`.

### S1.8 [P3] `LegacyDriverCatalog.GetAdam60xxChannels` tạo đối tượng driver cũ mỗi lần gọi
- Vị trí: `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Drivers.Legacy/LegacyDriverCatalog.cs`.
- Kịch bản: `IDeviceSource` không có `Dispose`; một số driver cũ tạo timer/luồng trong constructor (vd `UsbRelay` của bản cũ) — với `Adam60xx` chưa kiểm.
  Gọi lặp từ Server có thể rò tài nguyên.
- Đề xuất: **Không sửa — hiếm** (hiện chỉ `DeviceProbe --info` gọi một lần). Ghi chú trong phiếu `G3` (adapter driver cũ): tra số kênh bằng hồ sơ thiết bị, không tạo driver.

### S1.9 [P3] Một số luật kiến trúc đang "đúng rỗng"
- Vị trí: `tests/CmsAlarmNext.ArchitectureTests/DependencyRulesTests.cs`.
- Kịch bản: luật "Model không phụ thuộc UseCases/Ports" chưa có kiểu nào để kiểm; luật "vai trò không đọc bảng của nhau" chưa có cách kiểm.
- Đề xuất: phiếu `G1-A2` thêm kiểu thật + luật bảng theo vai trò (mỗi vai trò một nhóm cấu hình EF, test kiểm entity chỉ được map trong vai trò sở hữu).

### S1.10 [P3] Tên lớp vai trò trong tài liệu lệch code
- Vị trí: `docs/Cau-truc-Server-chi-tiet.md` §3 ghi `NotificationRole`; code là `NotificationIntegrationRole`.
- Đề xuất: sửa tài liệu theo code.

### S1.11 [P2] Sáu lớp vai trò nằm chung một tệp — hai luồng sẽ sửa cùng tệp
- Vị trí: `src/Server/CmsAlarmNext.Server/Roles/Roles.cs` chứa cả 6 lớp vai trò.
- Kịch bản: luồng A sửa `EventAlarmRole`, luồng B (phiếu tích hợp G1-I1) sửa `DeviceGatewayRole` cùng lúc → xung đột khi gộp nhánh,
  dễ mất thay đổi của một bên.
- Khả năng: thường (đúng kịch bản 2 luồng ở GĐ1).
- Đề xuất: tách mỗi vai trò một tệp `Roles/<TenVaiTro>Role.cs`; vai trò tự đăng ký nên `Program.cs` không cần sửa khi thêm dịch vụ.

## Kiểm chứng đã chạy / chưa kiểm
- Đã chạy: `.\build.ps1` (xanh), chạy Server/DeviceProbe/Desktop — xem `scope.md`. Xác minh lại từng vị trí ở trên bằng đọc tệp thật.
- Chưa kiểm: hành vi build với SDK 10.0.5xx (chưa có trên máy); chạy dạng Windows Service.

## Câu hỏi
- ~~Tài khoản Claude thứ hai chạy cùng máy hay máy khác?~~ — Chủ dự án trả lời 2026-11-20: **cùng một máy**. Lộ trình mục 3–4 đã cập nhật
  (2 worktree, tách cổng / CSDL thử / thư mục chạy dev, tài nguyên chỉ một luồng dùng).
