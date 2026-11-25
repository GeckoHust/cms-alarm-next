# MAP-03 — Bộ vẽ bản đồ: project `MapView`, lớp vẽ GDI+, control `MapCanvas` — 2026-11-25

Trạng thái: Chờ kiểm tra (chủ dự án giao 2026-11-25; commit `95034ed` trên `main`)
Loại: Giao diện (bộ vẽ) + lõi sửa bản đồ
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 3.1, 3.2, 3.4, 3.6, 5, 8; phiếu MAP-01. CMS cũ (**chỉ đọc**): `MapControl*.cs`, `MapIconLibrary.cs`.

## Bối cảnh
Bộ vẽ viết một lần cho WinForms (Server) và WPF (sau này). `MapView` là `net10.0` thuần, **không tham chiếu Core** — WPF chỉ đi qua API, không được kéo Core theo. Chưa có trang (MAP-04, 05).

## Yêu cầu / tiêu chí nghiệm thu
1. `MapView`: khung nhìn (phóng theo con trỏ, dời, vừa khung, đổi cỡ), cảnh, bố cục, bấm chọn, hình học hàng rào, màu theo trạng thái, 14 icon vẽ bằng đường (như CMS cũ), bộ vẽ qua `IMapCanvas`. Không WinForms, WPF, gói ngoài.
2. Trạng thái không chỉ dựa vào màu: nét đứt = mất kết nối, "?" = chưa rõ, "!" = kích hoạt / báo động, gạch chéo = đã tắt. Báo động nháy hai pha, pha tắt vẫn thấy vị trí.
3. Cỡ icon, nhãn, độ dày hàng rào theo DPI và **không** đổi khi phóng; vị trí, lệch nhãn theo ảnh nền. Nhãn mặc định như CMS cũ (giữa dưới icon; dưới điểm giữa hàng rào).
4. Bấm chọn: nhãn > biểu tượng > đỉnh hàng rào đang chọn > đường; thứ nằm trên được trước. Bố cục dùng chung cho vẽ và bấm chọn.
5. Lõi sửa (`MapEditor`): đặt (một, nhiều theo lưới), dời (một, nhiều, phím), gỡ, icon, nhãn, hàng rào (vẽ, đỉnh, thêm / bớt điểm, dời), căn, giãn đều; hoàn tác / làm lại; kéo rồi Esc trở lại như cũ. Không kéo ra ngoài ảnh.
   Giới hạn khớp lõi (`MapRules`).
6. `MapCanvas` (WinForms): kéo nền, lăn chuột phóng, phím, rê / bấm / đúp / chuột phải báo sự kiện, nháy 500 ms chỉ vẽ lại vùng đang nháy, không báo động thì không có timer chạy.
7. Ảnh nền: mức 1/2 và 1/4 dựng ở nền; đang kéo vẽ nhanh, dừng tay 150 ms vẽ mịn. Không rò `Bitmap` / handle GDI khi đổi ảnh, đổi cỡ nhiều lần.
8. Đo lại: 1 000 biểu tượng có nhãn + 50 hàng rào, ảnh 4000 × 3000 và 8000 × 5000, 1080p và 4K, DPI 100 % và 150 %, có đẩy ra cửa sổ thật.

## Được sửa — CHỈ các tệp này
- Mới: `src/Shared/CmsAlarmNext.MapView/**`, `src/Server/CmsAlarmNext.Server.Ui/Maps/*`, `tests/CmsAlarmNext.MapView.Tests/**`, `tests/CmsAlarmNext.Server.Ui.Tests/MapCanvasTests.cs`
- Sửa: `CmsAlarmNext.sln`, `src/Server/CmsAlarmNext.Server.Ui/CmsAlarmNext.Server.Ui.csproj` (thêm tham chiếu)
- `docs/Ke-hoach-ban-do.md` — trạng thái và chỗ làm rõ; phiếu này — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách, kể cả các tệp giao diện Codex đang chờ kiểm tra; thêm gói NuGet; sửa `Strings*.resx` (chữ để MAP-04, 05); commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `MapView` không được tham chiếu Core ⇒ kiểu riêng; lớp nối ở `Server.Ui` đổi qua lại, test kiểm giới hạn hai bên khớp nhau.
- `ReaLTaiizor` tô lại nền control ⇒ `MapCanvas` tự vẽ toàn bộ, không dựa vào `BackColor`.
- `Bitmap` GDI+ không dùng được từ hai luồng cùng lúc ⇒ mức nhỏ dựng xong mới đưa cho luồng giao diện.
- Tệp `.cs` / `.csproj` / `.sln` CRLF. Build `--artifacts-path` thư mục tạm. Không chạy app thật, không chụp màn hình.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`; phá thử; ảnh vẽ ra tệp trong thư mục tạm để xem bằng mắt.

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách. Mới: `CmsAlarmNext.MapView` (10 tệp, 1 600 dòng), `Server.Ui/Maps` (3 tệp, 980 dòng), `CmsAlarmNext.MapView.Tests` (6 tệp), `MapCanvasTests.cs`.
  Sửa: `CmsAlarmNext.sln` (chỉ thêm 33 dòng), `CmsAlarmNext.Server.Ui.csproj` (một tham chiếu), `docs/Ke-hoach-ban-do.md`.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` Debug và Release: 0 cảnh báo, 0 lỗi. `dotnet test`: **1 407 / 1 407** (MapView 78, Core 517, Infrastructure 264, Server.Ui 548 — gồm test giao diện Codex chưa commit;
    MAP-03: 78 + 33). Không đặt biến CSDL ⇒ test PostgreSQL bỏ qua, MAP-03 không chạm CSDL.
  - **Phá thử 145 chỗ** trên bản chép ngoài repo. Lần đầu lọt 14: 10 chỗ thiếu test đã bổ sung và chạy lại đỏ; 1 chỗ là dòng thừa (`_pressed = null` khi nhấp đúp) đã bỏ. Còn 3 chỗ xanh, không phân biệt
    được bằng test: kiểm vùng rỗng (khung nhìn luôn phủ ảnh), giải phóng `_half`, giải phóng bộ đệm khi đóng control (GDI+ bitmap không tính vào số handle GDI).
  - Rò: mở 200 bản đồ, đổi cỡ, vẽ mịn ⇒ số handle GDI tăng không quá 20; 1 000 nhịp nháy trên cửa sổ thật ⇒ 20 → 20.
  - Xem bằng mắt ba ảnh vẽ ra tệp (100 % xem / sửa, 150 % xem): 11 trạng thái phân biệt được không cần màu, 15 icon (14 của CMS cũ + `map`), hàng rào, nhãn ẩn mờ khi sửa, vòng chọn, đỉnh, đường đang vẽ, khung chọn.
  - **Số đo** (Release; 1 000 biểu tượng có nhãn + 50 hàng rào 20 điểm; ảnh 4000 × 3000). Cửa sổ thật là cửa sổ trong suốt hoàn toàn, bấm xuyên qua, không lấy focus, 1920 × 1080, 96 DPI:

    | | Bộ nhớ 1080p, 100 % | Cửa sổ thật 1080p | Bộ nhớ 4K, 150 % |
    |---|---|---|---|
    | Đứng yên (nền đệm sẵn) | 14 ms | 20–23 ms | 35–41 ms |
    | Đang kéo / phóng (nền nhanh) | 15 ms | 23–25 ms | ≈ 41 ms |
    | Vẽ mịn nền khi dừng tay (một lần) | 17–30 ms | 35–44 ms | 70–93 ms |
    | Lần vẽ đầu (dựng hình đệm) | — | 67–177 ms | — |

    Nháy (cửa sổ thật): 3 biểu tượng ở 3 góc 3,9 ms (vẽ 44 / 1 050 mục), 20 biểu tượng rải rác 8–11 ms, 1 hàng rào 3,5–5 ms, 20 biểu tượng + 5 hàng rào 12–14 ms; máy đang tải nặng thì gấp đôi.
    Giải mã + mức nhỏ (luồng nền): 145–162 ms (4000 × 3000), 508–695 ms (8000 × 5000).
- Quyết định nhỏ khi làm:
  - Nền mịn co **Bilinear từ mức nhỏ gần nhất**, bỏ co chất lượng cao của kế hoạch 3.2 (HQ Bicubic tới 187 ms ở 4K).
  - Nháy vẽ theo **vùng thật** (`GetUpdateRgn`): `ClipRectangle` của WinForms chỉ là hình chữ nhật bao quanh, vài báo động ở các góc là thành gần cả khung.
  - Ảnh chụp điện thoại: `MapBackground` xoay theo hướng chụp (EXIF) ⇒ `Size` của nó mới là kích thước để đặt mục. `ImageHeader` (MAP-01) đọc kích thước **chưa xoay** — MAP-04 lấy kích thước từ `MapBackground`.
  - Bản đồ không có ảnh dùng khung quy ước. Phóng từ nửa mức vừa khung tới 8 lần (ảnh nhỏ: tới 4 lần vừa khung); không kéo mất bản đồ (luôn còn phủ ít nhất 3/4 khung).
  - `MarkSaved(bản đã gửi)` thay vì đánh dấu bản hiện tại: sửa tiếp trong lúc đang lưu vẫn là chưa lưu.
  - Hoàn tác giữ 200 bước. Kéo nhãn / đỉnh rồi trả về chỗ cũ không phải thay đổi (nhãn mặc định vẫn là mặc định).
- Chưa kiểm / lý do:
  - Màn hình 4K và DPI 150 % **thật** (máy dev chỉ có 1920 × 1200 và 1920 × 1080, 96 DPI) — mới đo và xem trong bộ nhớ; kéo cửa sổ qua màn hình khác DPI; Remote Desktop.
  - Thao tác chuột / bàn phím thật (test gửi thông điệp cửa sổ); card đồ hoạ yếu. Chờ F5 ở MAP-04 (chưa có trang dùng `MapCanvas`).
  - Lớp nối Core ↔ MapView, chữ hiển thị, dữ liệu thật: MAP-04, MAP-05. Vẽ phần sửa (chọn, đỉnh, đường đang vẽ) đã có ở `MapPainter` và test; `MapCanvas` nối thao tác sửa ở MAP-05.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
