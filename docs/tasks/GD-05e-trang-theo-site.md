# GD-05e — Trang Thiết bị / Camera / Luật / Bản đồ bám site đang làm việc — 2026-11-27

Trạng thái: Chờ kiểm tra — Claude làm xong 2026-11-27; commit `922636d` (2026-12-04) (chủ dự án giao "Làm GD-05e" cùng ngày; kế hoạch `docs/Ke-hoach-quan-ly-site.md` mục 2.8)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-quan-ly-site.md` mục 2.8; phiếu GD-05a (`SiteScope`), GD-05c.

## Bối cảnh
Chọn một site ở ô Site trên thanh trên (hoặc bấm "Mở bảng điều khiển" của thẻ site) thì các trang cấu hình theo site phải chỉ hiện dữ liệu của site đó.

## Yêu cầu / tiêu chí nghiệm thu
1. Thiết bị (tab Thiết bị và tab Kênh), Camera, Luật cảnh báo: site đang làm việc là một site / "Chưa có site" ⇒ ô lọc Site của trang chọn đúng mục đó và **khoá**;
   thêm mới mặc định site đó (trang lấy site mặc định từ ô lọc). "Tất cả site" ⇒ mở khoá, về "Tất cả", lọc tự do như trước. Một chiều: đổi ô lọc trong trang
   không đổi site đang làm việc.
2. "Bỏ lọc" của trang (Xem kênh, Đến thiết bị của kênh) không bỏ site đang làm việc.
3. Chip trạng thái đếm trong site đang làm việc ("Tất cả site" ⇒ như trước). Luật chưa tra được thiết bị vẫn đếm / hiện (như bộ lọc site có sẵn).
4. Bản đồ: cây chỉ còn nhóm "(Chung)" và nhóm của site đang làm việc ("Chưa có site" ⇒ chỉ "(Chung)"). Đổi site ⇒ bản đồ đang xem không phải của site đó thì mở
   bản đồ mở gần nhất của site, không có thì bản đồ gốc đầu của site, rồi bản đồ chung. Đang sửa bản đồ thì giữ bản đồ đang sửa.
5. Trang tạo sau khi đã chọn site cũng lọc ngay.

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Pages/SiteScopeBinding.cs`
- Sửa: `Server.Ui/Pages/DevicesPage.cs`, `CamerasPage.cs`, `RulesPanel.cs`, `MapPage.cs`, `MapTreePanel.cs`
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/SiteScopePagesTests.cs` (mới), `SiteScopeShellTests.cs`
- `docs/Ke-hoach-quan-ly-site.md` (trạng thái); phiếu này.

## Không được
- Sửa `Data/*` (GD-05b), luật lọc có sẵn của trang; thêm gói; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Ô lọc điền lại khi danh mục site đổi ⇒ phải áp lại site đang làm việc sau mỗi lần điền.
- Thuộc tính public của Control cần `DesignerSerializationVisibility` (WFO1000 là lỗi vì TreatWarningsAsErrors).
- Chủ dự án đang chạy Server khoá `bin` ⇒ build / test với `--artifacts-path` riêng.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Ảnh harness: cửa sổ chính chọn một site → trang Thiết bị, VI + EN.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới: `Pages/SiteScopeBinding.cs` (nối ô lọc site với `SiteScope`: `Apply` sau mỗi lần điền ô lọc, `Reset` thay cho "bỏ lọc", `Current` cho chip).
  - Sửa: `DevicesPage.cs` (hai ô lọc site; `Reset` ở Xem kênh / Đến thiết bị; chip theo site), `CamerasPage.cs`, `RulesPanel.cs` (ô lọc + chip theo site),
    `MapTreePanel.cs` (`Scope`, `InScope`: lọc nhóm theo site), `MapPage.cs` (nghe `Scope.Changed`, `FirstMap` / `Fits` ưu tiên bản đồ của site).
  - Test: `SiteScopePagesTests.cs` (mới, 5 test: Thiết bị — lọc / khoá / chip / "Chưa có site" / về Tất cả, trang tạo sau khi đã chọn site; Camera; Luật;
    Bản đồ — nhóm cây, chuyển bản đồ khi đổi site, về Tất cả), `SiteScopeShellTests.cs` (+2: chọn site trên thanh trên ⇒ trang Thiết bị lọc, VI + EN).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 666), chạy với `--artifacts-path` riêng.
  - Ảnh harness: chọn "Chi nhánh 2" ⇒ trang Thiết bị "Đang hiện 28 / 119", ô Site khoá ở "Chi nhánh 2".
- Chưa kiểm / lý do:
  - Tự chuyển bản đồ khi có báo động (`AutoJump`) vẫn nhảy tới bản đồ ngoài site đang làm việc (cố ý: không giấu báo động) — khi đó cây không tô bản đồ đó.
    Cần chủ dự án chốt nếu muốn khác.
  - Dòng "Đang hiện x / y" của trang Thiết bị vẫn lấy y = toàn hệ thống (hành vi có sẵn).
  - Ô lọc bị khoá chưa có chú thích vì sao khoá (tooltip không hiện trên control bị tắt).
  - Chưa xem trên cửa sổ thật (chủ dự án F5).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
