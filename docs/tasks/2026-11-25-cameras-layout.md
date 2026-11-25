# Trang Camera — thanh thao tác và bộ lọc — 2026-11-25

Trạng thái: Đạt (Claude kiểm 2026-11-25)
Người triển khai: Codex
Người kiểm tra: Claude

## Bối cảnh / yêu cầu đã duyệt
Chủ dự án yêu cầu thực hiện đề xuất review giao diện Camera trong chat. Giữ nguyên bố cục DataGridView; đồng bộ thanh thao tác và bộ lọc với trang Thiết bị.

## Phạm vi
- src/Server/CmsAlarmNext.Server.Ui/Pages/CamerasPage.cs
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.en-US.resx
- tests/CmsAlarmNext.Server.Ui.Tests/CamerasLayoutTests.cs
- docs/tasks/2026-11-25-cameras-layout.md

## Tiêu chí / bẫy
- Gom Tìm kiếm, Site, Loại camera, Hiện đã xoá; bộ đếm trạng thái ở hàng riêng.
- Nút Thêm camera là nút chính, Xoá là nút phụ; hàng thao tác xuống dòng nếu thiếu chiều ngang; đo đủ chữ và icon cho nút thêm kênh VMS Pro.
- Giữ nguyên thứ tự, độ rộng tương đối, định dạng cột / hàng và hành vi nghiệp vụ của bảng.
- Kiểm chứng trên code: tooltip kiểm tra camera đang chọn, thông báo đang kiểm tra và tooltip lý do trạng thái đầy đủ đã có sẵn, giữ nguyên.
- Cột Kênh: VMS chưa có tên kênh → Chưa có dữ liệu; loại không dùng cột Kênh → Không áp dụng. Cột Hình chưa có codec / độ phân giải → Chưa có dữ liệu. Không suy diễn mất kết nối từ ô trống.
- Chữ mới chỉ dùng ở Server, có đủ VI/EN. Không đổi cách tính số liệu, lọc hoặc sắp xếp.
- Không chạm các thay đổi bản đồ, solution và project của công việc đang thực hiện song song.
- Không điều khiển camera / VMS thật, không sửa DB hoặc commit/push.

## Tự kiểm
- `dotnet build tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-restore -m:1 -p:UseSharedCompilation=false`
- `dotnet test tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-build --no-restore --filter "FullyQualifiedName~CamerasLayoutTests|FullyQualifiedName~CamerasPageTests|FullyQualifiedName~LocalizationTests|FullyQualifiedName~UiIconsTests"`
- `git diff --check`.

## Kết quả
- Build thành công, 0 warning / 0 error. 39/39 test đạt bằng dữ liệu mẫu trong bộ nhớ; chạy test ngoài sandbox để testhost kết nối được.
- Kiểm bố cục ở 1024×680 (VI/EN), 1280×900 (VI), 1920×900 (EN); đã xem ảnh render VI 1280 và EN 1024. Test kiểm nút / bộ lọc không tràn và cột Kênh / Hình không để trống.
- Ảnh tại `.run/cameras-preview` (gitignore); đặt CMS_UI_PREVIEW_DIR nếu muốn xuất lại khi chạy test.
- Chưa kiểm DPI cao hoặc camera / VMS thật. Chưa review độc lập bởi Claude. Checkout không có build.ps1 để chạy ChecksOnly.

## Kiểm tra — người kiểm tra ghi (Claude, 2026-11-25)
- Đúng phạm vi: diff chỉ chạm tệp được phép. `ChannelDisplay` / `DisplayMetadata` chỉ dùng ở `CellValueNeeded`; tìm kiếm, sắp xếp, nhập / xuất Excel vẫn đọc giá trị gốc ⇒ chữ "Chưa có dữ liệu" không lọt vào dữ liệu.
  VMS Pro chưa có tên kênh ⇒ "Chưa có dữ liệu", loại không dùng kênh ⇒ "Không áp dụng": đúng nguyên tắc "Chưa rõ" ≠ "không". Cả bộ test 1 407 đạt; quét 300 cỡ cửa sổ × VI / EN không tràn; đã xem ảnh VI 1280.
- C1 (P3 · thường): ở 1280 px cột Kênh hiện "Không áp dụ…" (cột giữ độ rộng cũ theo yêu cầu). Có thể thay bằng "—" kèm tooltip; không bắt buộc.
- Không kiểm được: DPI cao, camera / VMS thật.
- **Kết luận: Đạt.**

## Mốc commit — Codex
- Commit giao diện: 3485ada trên nhánh main, theo yêu cầu chủ dự án.
- Tự kiểm ngay trước commit: build thành công (0 warning / 0 error), 74/74 test liên quan đạt.
