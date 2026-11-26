# Trang Thiết bị — thanh thao tác, bộ lọc, nhóm kênh — 2026-11-25

Trạng thái: Đã sửa D1, D2 — chờ kiểm tra lại (Claude sửa theo duyệt của chủ dự án 2026-11-26; bản sửa cuối chưa commit)
Người triển khai: Codex
Người kiểm tra: Claude

## Bối cảnh và phạm vi đã duyệt
Chủ dự án duyệt đề xuất giao diện trong chat, yêu cầu giữ nguyên bố cục trong DataGridView.

## Yêu cầu / tiêu chí nghiệm thu
- Giữ nguyên cột, thứ tự, độ rộng tương đối, màu, chiều cao hàng và hành vi của hai DataGridView.
- Gom tìm kiếm, Site, Mã hiệu và Hiện đã xoá; có nhãn rõ, chip trạng thái ở hàng riêng.
- Nút Thêm là nút chính; Xoá là nút phụ, giữ xác nhận và phân quyền cũ.
- Kênh của thiết bị được chia hai nhóm DI/DO, ô đều nhau và vẫn có trạng thái từng kênh.
- Cửa sổ nhỏ: cuộn phần kênh, không để phần chi tiết chiếm hết bảng thiết bị.

## Được sửa
- src/Server/CmsAlarmNext.Server.Ui/Pages/DevicesPage.cs
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.en-US.resx
- tests/CmsAlarmNext.Server.Ui.Tests/DevicesLayoutTests.cs
- docs/tasks/2026-11-25-devices-layout.md

## Không được
Đổi bố cục DataGridView, đổi nghiệp vụ lọc / phân quyền / ghi dữ liệu, tác động thiết bị hoặc DB thật, commit/push.

## Bẫy liên quan
- Bộ lọc hiện tại là Mã hiệu, không phải Chủng loại: dùng đúng nhãn, không đổi ý nghĩa bộ lọc.
- Nhịp cập nhật sống không dựng lại nhóm kênh nếu cấu trúc không đổi; thay đổi định danh DI/DO phải dựng lại đúng nhóm dù tổng số kênh bằng nhau.
- Tên kênh dài có tooltip đầy đủ; phần kênh giới hạn chiều cao và có thanh cuộn khi cần.
- Ba khóa Dev_FilterSearch / Dev_DetailInputs / Dev_DetailOutputs chỉ dùng cho trang Server, có đủ VI/EN.

## Tự kiểm
- `dotnet build tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-restore -m:1 -p:UseSharedCompilation=false`
- `dotnet test tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-build --no-restore --filter "FullyQualifiedName~DevicesLayoutTests|FullyQualifiedName~DevicesPageTests|FullyQualifiedName~DevicesPageCompletionTests|FullyQualifiedName~LocalizationTests|FullyQualifiedName~UiIconsTests"`
- `git diff --check`; kiểm diff không đổi phần dựng cột hoặc định dạng DataGridView.

## Kết quả
- Đã chỉnh thanh thao tác, bố cục bộ lọc và nhóm kênh, không đổi cấu hình hai DataGridView.
- Build thành công, 0 warning / 0 error; 38/38 test liên quan đạt với dữ liệu mẫu trong bộ nhớ.
- Đã xem ảnh render VI/EN; kiểm bố cục ở 1024×680, 1280×900 và 1920×900. Ảnh tại `.run/devices-preview` (gitignore).
- Test chạy ngoài sandbox do testhost không kết nối được trong sandbox như đã xác minh ở đợt MainForm.
- Chưa kiểm DPI cao, dữ liệu / thiết bị thật; chưa có review độc lập của Claude. Không có build.ps1 trong checkout để chạy ChecksOnly.

## Kiểm tra — người kiểm tra ghi (Claude, 2026-11-25)
- Đúng phạm vi: diff chỉ chạm tệp được phép; cột, thứ tự, định dạng hai DataGridView không đổi; lọc / phân quyền / ghi dữ liệu không đổi. Cả bộ test 1 407 đạt.
- Đo trên bản chép ngoài repo, so với HEAD `be11348`:

| Mã | Mức · khả năng | Kết luận (đã tái hiện) | Đề xuất |
|---|---|---|---|
| D1 | **P1** · thỉnh thoảng | **Rò cửa sổ con mỗi lần đổi thiết bị.** 200 lần chọn, đã ép GC: USER object 306 → **1 904** (HEAD: 231 → 231). Hạn 10 000 / tiến trình ⇒ khoảng 1 200 lần chọn là không tạo được cửa sổ, giao diện Server lỗi. Hai nguyên nhân: (a) `foreach (Control old in _detailChips.Controls) old.Dispose()` — Dispose tự gỡ khỏi danh sách đang duyệt nên **bỏ sót** nhóm DO (lỗi có sẵn ở HEAD, trước đây GC dọn được); (b) `_toolTip.SetToolTip(chip, …)` mới thêm **giữ tham chiếu** mọi chip cũ nên GC không dọn được nữa | Sửa: duyệt bản chép (`Controls.Cast<Control>().ToList()`), và `SetToolTip(chip, null)` cho từng chip trước khi bỏ. Đã thử: 226 → 224, tooltip còn giữ 19 control (không sửa b: 2 539). Thêm test đếm USER object |
| D2 | P2 · thường | Tên kênh dài **mất chữ "Mức"**: chip cố định 220 px, "DI0 Cửa cuốn kho nguyên liệu số 2 · Mức 1" cần 292 px, vẽ không có "…". Trước đây chip rộng theo chữ. Còn lại chỉ màu chấm ⇒ trái tiêu chí "vẫn có trạng thái từng kênh" | Sửa: độ rộng chung của nhóm = chip dài nhất (tối thiểu 220, tối đa bề ngang nhóm); vượt thì cắt **tên**, giữ "· Mức …" |
| D3 | P2 · hiếm | Đổi cỡ một bước (vd 1280×900 → 1024×680) lưới còn 25–81 px tới lần sắp xếp kế tiếp (đúng ra 154). Phóng to / thu nhỏ thông thường không gặp | Không bắt buộc; nếu sửa thì gọi lại `FitDetailHeight` sau khi bố cục xong (`BeginInvoke`) |
| D4 | P3 · thường | Thanh cuộn (trắng) của khung kênh luôn hiện, kể cả khi đủ chỗ (1900×1000) | Không bắt buộc |

- Ghi nhận, không phải lỗi: lưới thiết bị thấp đi (1280×800: 355 → 234 px; 1024×680: 203 → 154 px) vì thêm hàng nhãn lọc, hàng chip và hai nhóm kênh.
- **Kết luận: Cần sửa** D1 (bắt buộc), D2 (nên sửa). Chờ chủ dự án duyệt.

## Mốc commit — Codex
- Commit giao diện: 3485ada trên nhánh main, theo yêu cầu chủ dự án.
- Tự kiểm ngay trước commit: build thành công (0 warning / 0 error), 74/74 test liên quan đạt.

## Sửa sau kiểm tra — Claude (chủ dự án chọn "Claude sửa", 2026-11-25)
- **Lưu ý:** commit `3485ada` đã gồm bản sửa D1 / D2 / M1 của Claude **khi Claude chưa tự kiểm xong**. Kiểm lại phát hiện bản D2 trong commit đó làm **mọi ô kênh cao 0 (vô hình)**: `MaximumSize = new Size(rộng, 0)` —
  WinForms hiểu là "cao tối đa 0", không phải "không giới hạn". Test lúc đó chỉ kiểm bề rộng nên không bắt được. **Bản `3485ada` không dùng được ở khung kênh**; bản sửa dưới đây (chưa commit) khắc phục.
- D1: huỷ control con bằng bản chép danh sách, gỡ tooltip từng chip trước khi bỏ. Test: 40 lần đổi thiết bị ⇒ USER object tăng ≤ 30 (trước khi sửa: +318), chip cũ không còn ai giữ (WeakReference).
- D2: mỗi nhóm một bề rộng chung = chữ dài nhất với cả ba mức (Mức 0 / Mức 1 / Chưa rõ) ⇒ giá trị đổi không làm ô nhảy; tối thiểu 220 px, tối đa bề ngang nhóm. Tên dài hơn cả nhóm thì cắt **tên** (thêm "…"),
  luôn giữ "· Mức …"; tên đầy đủ ở tooltip, chỉ đặt lại khi chữ đổi. Đổi tên kênh ⇒ dựng lại nhóm. Ô cố định cả rộng lẫn cao.
  Test: tên 38 ký tự và 290 ký tự ở 1024 / 1280 / đổi cỡ; mọi ô thấy được (cao ≥ cỡ chữ), bằng nhau, không tràn, đủ chữ, kết thúc bằng mức tín hiệu.
- Đã xem ảnh 1024 và 1280 (tên thường và tên dài). Ở 1024 với tên rất dài mỗi hàng một ô (hai ô thiếu 7 px) — chấp nhận.
- Kết quả: build 0 cảnh báo; `dotnet test CmsAlarmNext.sln` **1 446 / 1 446**. Test mới đỏ trên bản cũ (D1: +318 USER object; D2: ô cắt chữ; ô cao 0) và xanh sau khi sửa.
  Phá thử 25 chỗ trên bản chép: lọt 4 lần đầu — thiếu kiểm mức "Chưa rõ" và tối thiểu 220 px (đã thêm test, chạy lại đỏ); hai chỗ chỉ có tác dụng khi phông / DPI đổi mà chữ không đổi, test không với tới.
- Tệp sửa lần này: `Pages/DevicesPage.cs`, `tests/…/DevicesLayoutTests.cs`, phiếu này. **Cần commit sớm** — `3485ada` đang có lỗi ô kênh vô hình.
- D3, D4 không sửa (không bắt buộc).
