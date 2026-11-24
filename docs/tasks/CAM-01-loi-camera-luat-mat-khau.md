# CAM-01 — Lõi camera: model, luật, danh mục, mã hoá mật khẩu — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch 2026-11-24; Claude làm xong cùng ngày, commit `27d0b5c`)
Loại: Lõi (Core) + mã hoá
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 4 (Model, Ghi dữ liệu, Bí mật).

## Bối cảnh
Phiếu nền: luật camera nằm ở `Core/Media`, dùng chung cho CSDL và `--no-db`. Chưa có CSDL, VMS Pro, VMS Core, giao diện.

## Yêu cầu / tiêu chí nghiệm thu
1. `CameraType` một danh sách (VMS Pro, Hikvision, Dahua / KBVISION, Uniview, NVR Uniview, RTSP tự nhập); kết nối đúng kiểu theo loại.
2. `RtspUrls`: sinh link chính / phụ theo hãng; tách `user:pass@` khỏi link dán; từ chối mật khẩu trong query; chèn tài khoản có escape; che link khi ghi log.
3. Khoá luồng SHA-256: khác kênh Dahua (khác query) không trùng; host không phân biệt hoa / thường; cổng 554 và không ghi cổng là một.
4. `CameraCatalogService`: thêm / sửa / thêm nhiều / sửa hàng loạt / xoá mềm / khôi phục camera; thêm / sửa / xoá máy chủ VMS; nguyên khối; kiểm `cameras.manage` (fail-closed); chưa nạp ⇒ từ chối; `revision` cũ ⇒ báo; lỗi lưu ⇒ bộ nhớ không đổi và lần ghi sau đọc lại CSDL trước.
5. Giữ mật khẩu cũ chỉ khi mọi host:cổng của link mới nằm trong link cũ và tài khoản không đổi; ngược lại bắt nhập lại.
6. Thêm lại kênh VMS Pro đã xoá mềm ⇒ khôi phục camera cũ (giữ id). Máy chủ VMS còn camera chưa xoá ⇒ không xoá được; khôi phục camera của máy chủ đã xoá ⇒ chặn.
7. `DevicePasswordCipher`: `ENC1:` như VMS Pro, khoá riêng của CMS Next; giải mã lỗi báo lỗi, không trả rỗng. Mật khẩu rõ không xuất hiện trong `ToString` / nhật ký.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Media/**` (mới)
- `src/Server/CmsAlarmNext.Infrastructure/Security/DevicePasswordCipher.cs` (mới)
- `tests/CmsAlarmNext.Core.Tests/*Camera*.cs`, `RtspUrlsTests.cs`; `tests/CmsAlarmNext.Infrastructure.Tests/DevicePasswordCipherTests.cs` (mới)
- docs/tasks/CAM-01-loi-camera-luat-mat-khau.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `Model/` không phụ thuộc `Ports/`, `UseCases/`; Core không gói ngoài.
- `record` tự sinh `ToString` in mọi trường — kiểu mang mật khẩu phải tự che.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test: luật từng loại, khoá luồng, escape / tách / che link, quyền, nguyên khối, revision, giữ mật khẩu, khôi phục, máy chủ VMS, mã hoá.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa (đều mới, không đụng tệp có sẵn):
  - Core: `Media/Model/{Camera, CameraProblems, RtspUrls, CameraRules, CameraCatalogState}.cs`, `Media/Ports/CameraPorts.cs`,
    `Media/UseCases/CameraCatalogService.cs`.
  - Infrastructure: `Security/DevicePasswordCipher.cs` (khoá 32 byte sinh ngẫu nhiên, ghi thẳng vào tệp).
  - Test: `RtspUrlsTests`, `CameraRulesTests`, `CameraCatalogServiceTests` (Core.Tests), `DevicePasswordCipherTests` (Infrastructure.Tests).
- Quyết định nhỏ khi làm:
  - Link dán còn `user:pass@` thì báo lỗi, không tự bỏ tài khoản; mật khẩu có dấu `/` phải nhập ở ô riêng.
  - KBVISION theo mẫu Dahua (như VMS Pro); không làm mẫu XMeye của CMS cũ (mật khẩu nằm trong link).
  - Xoá máy chủ VMS bỏ luôn bản mã mật khẩu; thêm lại máy chủ cùng địa chỉ dùng lại bản ghi cũ để khôi phục được camera đã xoá.
  - Đổi tài khoản hàng loạt bắt buộc kèm mật khẩu (đặt mới hoặc xoá); không áp cho camera VMS Pro.
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 452/452 (Core 137, Infrastructure 84, Server.Ui 231). Phá thử 6 luật (quyền, revision, giữ mật khẩu
  khi đổi host, đọc lại sau lỗi lưu, tách tài khoản, kênh Dahua) — test đều đỏ, đã trả lại mã.
- Chưa kiểm / lý do: chưa có nơi lưu CSDL (CAM-02); Core có nhận mật khẩu escape trong link hay không — thử ở CAM-04.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
