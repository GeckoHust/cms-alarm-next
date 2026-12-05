# DN-02 — Trang Người dùng: người dùng, vai trò, quyền — 2026-12-05

Trạng thái: Xong mã, commit `d22f038` — chờ chủ dự án xem (F5) + Codex review (chủ dự án duyệt phiếu + Q1–Q5 theo đề xuất 2026-12-05)
Loại: Tính năng + Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-dang-nhap.md` (mục 1 "DN-02", 3.2 luật quyền, 3.3 mật khẩu, 8 rủi ro), phiếu DN-01, `tiendotrienkhai.md`.

## Bối cảnh
DN-01 đã có lõi đăng nhập (`Core/Directory`), bảng `users`, `roles`, `role_permissions`, `user_roles`, `audit_log`, vai trò hệ thống **Quản trị**,
tài khoản `admin` mặc định, danh mục 12 quyền (`Permissions`), luật "luôn còn một quản trị hoạt động" (`AdministratorRules`, chưa dùng).
Trang **Người dùng** vẫn là `PlannedPage` ⇒ chưa tạo được người dùng thứ hai hay vai trò tuỳ chỉnh từ giao diện.
**Không cần migration**: bảng đã đủ cột.

## Thiết kế

### Lõi (`Core/Directory`)
- `Model/`: `UserDraft` (tên đăng nhập, tên hiển thị, danh sách vai trò), `RoleDraft` (tên, mô tả, tập quyền), `UserSummary`
  (tên, tên hiển thị, vai trò, vô hiệu, phải đổi mật khẩu, khoá đến, đăng nhập gần nhất), `RoleSummary` (tên, mô tả, hệ thống, quyền, số người dùng);
  `UserAdminRules`: kiểm tên đăng nhập (3–50 ký tự, chữ / số / `. _ - @`, không phân biệt hoa thường), tên hiển thị, tên vai trò trùng.
- `Ports/IUserAdminStore`: đọc danh sách; thêm / sửa / vô hiệu / kích hoạt / đặt lại mật khẩu / mở khoá / xoá người dùng; thêm / sửa / xoá vai trò.
  Mỗi lệnh ghi chạy trong **một giao dịch**, giữ khoá advisory chung với việc tạo quản trị mặc định, **kiểm lại luật "còn quản trị hoạt động" trên dữ liệu
  trong giao dịch** rồi mới commit (hai thao tác đồng thời không cùng bỏ được hai quản trị cuối).
- `UseCases/UserAdministrationService`: **kiểm lại quyền `users.manage`** của người thao tác (giao diện chỉ là lớp ngoài), kiểm luật, băm mật khẩu
  (`IPasswordHasher`, `PasswordPolicy`), ghi `audit_log` (`user_created`, `user_updated`, `user_disabled`, `user_enabled`, `user_password_reset`, `user_unlocked`,
  `user_deleted`, `role_created`, `role_updated`, `role_deleted`) — **không bao giờ ghi mật khẩu**. Lỗi CSDL ⇒ báo "không lưu được", không coi là thành công.

### Luật
1. Chỉ người có `users.manage` (Quản trị có sẵn) xem và sửa được trang. Chưa đăng nhập / thiếu quyền ⇒ trang hiện dòng hướng dẫn + nút đăng nhập, **không hiện danh sách**.
   *Đổi 2026-12-05 (chủ dự án): chưa đăng nhập ⇒ trang trống, bỏ chữ + nút đăng nhập trong trang (đăng nhập ở thanh tiêu đề); thiếu quyền ⇒ chỉ dòng `Users_Denied`.
   Sửa cùng đợt review HT-01 (`docs/reviews/2026-12-05-he-thong-ht01/ledger.md` S1.4).*
2. Luôn còn ít nhất một người dùng **đang hoạt động** có vai trò Quản trị (vô hiệu, xoá, bỏ vai trò đều kiểm).
3. Không tự vô hiệu / tự xoá chính mình; không tự bỏ quyền `users.manage` của mình (tránh tự khoá mình giữa phiên).
4. Tên đăng nhập **không đổi** sau khi tạo (nhật ký lưu theo tên); tên hiển thị, vai trò đổi được.
5. Tạo người dùng / đặt lại mật khẩu: quản trị gõ mật khẩu tạm (theo chính sách DN-01), người dùng **phải đổi ở lần đăng nhập đầu**; đặt lại mật khẩu cũng mở khoá.
6. Vai trò Quản trị: chỉ xem, không sửa / xoá. Vai trò tuỳ chỉnh đang gán cho người dùng ⇒ **không cho xoá** (báo số người đang dùng).
7. Đổi vai trò / vô hiệu một người đang đăng nhập ⇒ có hiệu lực từ lần đăng nhập sau (như kế hoạch DN-01 mục 8).

### Giao diện Server
- `Data/Users.cs`: `IUserCatalog` (đã nạp chưa, số phiên bản, danh sách người dùng / vai trò, các lệnh ghi trả kết quả có lý do); `UiServices` thêm `Users`.
- `Pages/UsersPage.cs` thay `PlannedPage`: hai tab **Người dùng** | **Vai trò** (kiểu tab của trang Thông báo), lưới cùng kiểu trang Site.
  - Người dùng: Tên đăng nhập, Tên hiển thị, Vai trò, Trạng thái (Hoạt động / Vô hiệu / Tạm khoá đến HH:mm / Phải đổi mật khẩu), Đăng nhập gần nhất.
    Nút: Thêm, Sửa (bấm đúp), Vô hiệu / Kích hoạt, Đặt lại mật khẩu, Mở khoá, Xoá (xác nhận).
  - Vai trò: Tên, Mô tả, Số quyền, Số người dùng. Nút: Thêm, Sửa, Xoá; Quản trị chỉ xem.
- Hộp `UserEditorDialog`, `RoleEditorDialog` (danh sách quyền có nhóm, tích chọn), `ResetPasswordDialog`.
- `UiOperation`: `UserAdd`, `UserEdit`, `UserDelete`, `UserResetPassword`, `RoleManage` — đều `users.manage`.
- Chữ VI + EN cho trang, hộp, thao tác, **tên 12 quyền và nhóm quyền**.

### Bản mẫu (chạy không `--db`)
Thay `DemoAdminAuthService` bằng **kho người dùng trong bộ nhớ** (cài cả `IIdentityStore` và `IUserAdminStore`) + `AuthenticationService` thật, có sẵn
`admin` / `demo-1234` (Quản trị, không buộc đổi mật khẩu) ⇒ người dùng tạo trong bản mẫu đăng nhập được, kiểm được quyền trên giao diện. Mất khi thoát.

## Được sửa — CHỈ các tệp này (dự kiến; cần thêm thì báo)
- Core: `Directory/Model/UserAdministration.cs` (mới), `Directory/Ports/IUserAdminStore.cs` (mới), `Directory/UseCases/UserAdministrationService.cs` (mới),
  `Directory/Ports/IAuditLog.cs` (mã hành động mới).
- Infrastructure: `Identity/EfUserAdminStore.cs` (mới).
- Server: `Identity/UserCatalog.cs` (mới, nối `IUserCatalog` ↔ UseCase, chạy trên thread pool), `Identity/MemoryIdentityStore.cs` (mới, bản mẫu),
  `Demo/DemoEnvironment.cs`, `Demo/DemoAdminAuthService.cs` (gỡ), `Demo/README.md`, `Program.cs`.
- Server.Ui: `Data/Users.cs` (mới), `Data/UiServices.cs`, `Pages/UsersPage.cs` + `Pages/UserDialogs.cs` (mới), `Shell/PageCatalog.cs`,
  `Security/UiOperation.cs`, `Resources/Strings.resx`, `Resources/Strings.en-US.resx`.
- Test: `tests/CmsAlarmNext.Core.Tests/UserAdministrationTests.cs` (mới), `tests/CmsAlarmNext.Infrastructure.Tests/` (test tích hợp kho — chỉ chạy khi đặt
  `CMSNEXT_TEST_DB`), `tests/CmsAlarmNext.Server.Ui.Tests/UsersPageTests.cs` (mới) + test cũ dùng `DemoAdminAuthService` / số trang "sẽ làm".
- `docs/Ke-hoach-dang-nhap.md` (ghi DN-02 xong), `tiendotrienkhai.md`, phiếu này.

## Không được
- Migration / đổi bảng; phạm vi người dùng theo site (để phiếu sau); trang Máy trạm đang kết nối (cần G1-A6); chính sách mật khẩu trên giao diện;
  thêm gói NuGet; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5 (bin bị khoá ⇒ `--artifacts-path`), Gotcha 6 (CRLF). Gotcha 1: cấu hình quyết định DI đọc trước `Build()`.
- Test tích hợp CSDL **xoá sạch** schema `public` của `cmsnext_test_a` — chỉ chạy CSDL đó; không chạy trên `cmsnext` / `cmsnext_local`.
- Băm mật khẩu ~0,2–0,5 s: không chạy trên luồng giao diện.
- Ô mật khẩu: xoá sau khi dùng, không đưa vào log / nhật ký / thông báo lỗi.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo, `dotnet test CmsAlarmNext.sln` đạt.
- Unit (kho trong bộ nhớ): thiếu quyền ⇒ từ chối ở lõi; quản trị cuối không vô hiệu / xoá / bỏ vai trò được; tự vô hiệu / xoá / bỏ `users.manage` bị chặn;
  tên đăng nhập trùng khác hoa thường bị chặn; mật khẩu vi phạm chính sách bị chặn; tạo / đặt lại ⇒ phải đổi mật khẩu lần đầu, mở khoá;
  vai trò đang dùng không xoá được; nhật ký không chứa mật khẩu; kho lỗi ⇒ "không lưu được".
- Tích hợp (`cmsnext_test_a`): hai lệnh đồng thời vô hiệu hai quản trị cuối ⇒ chỉ một lệnh thành công.
- Giao diện: chưa đăng nhập ⇒ không hiện danh sách; tạo người dùng vai trò tuỳ chỉnh (chỉ `devices.manage`) ⇒ đăng nhập người đó ⇒ trang Thiết bị sửa được,
  trang Luật bị từ chối; ảnh harness VI + EN (1024 / 1280).
- Chạy tay (chủ dự án F5) với `cmsnext_local`: thêm người dùng, đăng nhập lần đầu buộc đổi mật khẩu.

## Cần chủ dự án chốt
| # | Câu hỏi | Đề xuất |
|---|---|---|
| Q1 | Bản mẫu (không `--db`) có quản lý người dùng thật trong bộ nhớ (người tạo ra đăng nhập được) không? | **Có** — thử được quyền mà không cần CSDL |
| Q2 | Xoá hẳn người dùng hay chỉ vô hiệu hoá? | **Cho xoá hẳn** (xác nhận; trừ chính mình / quản trị cuối); nhật ký vẫn giữ tên đăng nhập |
| Q3 | Phạm vi theo site (người dùng chỉ thấy / thao tác site được gán) | **Để phiếu sau** (DN-03) — chạm mọi trang, cần thiết kế lọc fail-closed riêng |
| Q4 | Xem danh sách người dùng cần đăng nhập + quyền `users.manage`? | **Có** |
| Q5 | Mật khẩu ban đầu / đặt lại do quản trị gõ, buộc đổi ở lần đăng nhập đầu? | **Có** (không sinh ngẫu nhiên — chưa có kênh gửi mật khẩu cho người dùng) |

## Kết quả — người triển khai ghi
- Commit: `d22f038` (nhánh `main`, chưa push).
- Tệp đã sửa: đúng danh sách "Được sửa", thêm 5 tệp ngoài dự kiến (báo chủ dự án):
  - `Server.Ui/Localization/UserFormat.cs` (mới) — chữ / màu trạng thái, nhóm quyền, dòng lỗi (theo mẫu `ContactFormat`).
  - `Server/Demo/DemoIdentity.cs` (mới) — dựng đăng nhập + trang Người dùng của bản mẫu (thay `DemoAdminAuthService`).
  - `Server/Identity/ServerConsoleAuthService.cs` — `MirroringAuditLog` nhận `inner` null (bản mẫu chỉ đẩy lên trang Nhật ký), nhãn tiếng Việt cho 10 mã
    hành động mới, chi tiết có tiền tố đối tượng.
  - `Infrastructure/Audit/AuditLogEntity.cs` — tách `ToEntity` để kho người dùng ghi nhật ký trong cùng giao dịch.
  - `tests/CmsAlarmNext.Server.Ui.Tests/DemoTests.cs`, `CamerasPageTests.cs` — đổi sang tài khoản mẫu mới.
- Luật tự thêm (ngoài 7 luật đã duyệt): **chỉ người có vai trò Quản trị** mới sửa / vô hiệu / xoá / đặt lại mật khẩu / mở khoá tài khoản Quản trị và gán / bỏ
  vai trò Quản trị (`UserAdminProblem.AdministratorOnly`) — nếu không, người có `users.manage` đặt lại mật khẩu quản trị là chiếm được toàn quyền.
- Thiết kế ghi: `IUserAdminStore.ExecuteAsync` đọc lại toàn bộ người dùng / vai trò **trong giao dịch có khoá** (`pg_advisory_xact_lock`, chung khoá với việc tạo
  quản trị mặc định) → hàm luật thuần quyết định → áp một thay đổi + ghi `audit_log` → commit. Quyền `users.manage` của người thao tác đọc lại mỗi lần.
- Đã kiểm / kết quả (2026-12-05, `--artifacts-path` vì bin bị Server đang chạy khoá):
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo. `dotnet test CmsAlarmNext.sln`: đạt hết — MapView 78, Core 568, Infrastructure 280 (3 test tích hợp mới tự bỏ qua khi chưa đặt `CMSNEXT_TEST_DB`), DeviceGateway 63, Server.Ui 716.
  - Core `UserAdministrationTests` 38 test (thiếu quyền, quản trị cuối, tự khoá mình, `AdministratorOnly`, trùng tên khác hoa thường, chính sách mật khẩu,
    đặt lại ⇒ phải đổi + mở khoá, vai trò đang dùng, nhật ký không chứa mật khẩu, kho lỗi).
  - Server.Ui `UsersPageTests` 9 test: chưa đăng nhập / không có quyền ⇒ khoá, không nạp danh sách, đăng xuất ⇒ lưới trống; tạo vai trò chỉ
    `devices.manage` + người dùng ⇒ đăng nhập lần đầu buộc đổi mật khẩu ⇒ chỉ sửa được thiết bị (luật / người dùng / thoát bị từ chối); mật khẩu không khớp /
    vi phạm chính sách / tên sai luật hiện lý do, ô mật khẩu được xoá; vô hiệu (có hỏi) ⇒ không đăng nhập được, kích hoạt lại; sai mật khẩu nhiều lần ⇒ tạm khoá ⇒
    mở khoá; xoá (có hỏi); không tự xoá / vô hiệu mình; vai trò hệ thống / đang dùng không xoá được; nhóm quyền phủ đủ 12 quyền.
  - Ảnh harness VI + EN (1024 / 1280): trang khoá, tab Người dùng, tab Vai trò, 4 hộp thoại — đã xem; sửa cột bị cắt ở 1024 px.
- Chưa kiểm / lý do:
  - Test tích hợp PostgreSQL (`UserAdminStoreTests`: khứ hồi + nhật ký cùng giao dịch, hai quản trị vô hiệu nhau đồng thời, vai trò Quản trị không bị sửa) —
    chỉ chạy khi đặt `CMSNEXT_TEST_DB`, test xoá schema `public` của `cmsnext_test_a` ⇒ **chờ chủ dự án cho phép**.
  - Cửa sổ thật (F5) với `cmsnext_local`, DPI 125 / 150 % (harness vẽ ở 96 DPI).
  - Đổi vai trò / vô hiệu khi người đó đang đăng nhập: phiên hiện tại giữ quyền cũ tới khi đăng xuất (luật 7 — theo thiết kế, chưa kiểm theo thời gian thực).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
