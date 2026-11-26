# MAP-05 — Trang Bản đồ: chế độ Sửa (đặt mục, thuộc tính, hàng rào, thư viện icon, hoàn tác, lưu) — 2026-11-26

Trạng thái: Chờ chủ dự án F5 + kiểm tra (chủ dự án giao "triển khai tiếp" 2026-11-26, chọn làm luôn không chờ F5 của MAP-04; commit `a277d10`)
Loại: Giao diện + lớp nối
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 3.3, 3.6 phần **Sửa**, **Hàng rào**, **Lưu / Huỷ**, **Cần xem lại**; phiếu MAP-03 (lõi sửa `MapEditor`, `HitTester`, vẽ chế độ sửa), MAP-04.

## Bối cảnh
MAP-03 đã có lõi sửa thuần (`MapEditor`: chọn, đặt, dời, kéo, nhãn, hàng rào, căn, hoàn tác) và vẽ phần sửa (`PaintOptions`, `ToolOverlay`), chưa nối chuột / phím. MAP-04 có trang xem.
MAP-05 nối chúng thành chế độ Sửa ngay trên bản đồ.

## Yêu cầu / tiêu chí nghiệm thu
1. Nút **Sửa bản đồ** (đăng nhập, `map.edit`) ⇒ khung vẽ chuyển chế độ sửa: mục đã xoá hiện "×", nhãn ẩn hiện mờ; khung phải hai tab **Chưa đặt lên bản đồ** và **Thuộc tính**; nút Lưu, Huỷ, Hoàn tác, Làm lại.
2. **Chưa đặt**: DI / DO / camera / bản đồ khác chưa có trên bản đồ này; lọc theo site (mặc định site của bản đồ), tìm, chọn nhiều; kéo thả lên khung vẽ hoặc "Đặt các mục đã chọn" (theo lưới quanh giữa khung).
   Danh mục chưa nạp ⇒ ghi rõ, không hiện danh sách rỗng như "không còn gì". Thiết bị / camera đã xoá không vào danh sách.
3. Khung vẽ khi sửa: bấm chọn, Ctrl+bấm thêm / bớt, kéo nền trống = khung chọn (Shift / Ctrl: thêm), kéo mục / nhãn / đỉnh hàng rào; nhấp đúp lên đường hàng rào = thêm đỉnh, chuột phải đỉnh = bỏ đỉnh;
   kéo nền bằng chuột giữa hoặc Space + kéo; lăn chuột phóng. Phím: mũi tên dời (Shift: bước lớn), Delete gỡ khỏi bản đồ, Ctrl+Z / Ctrl+Y, Ctrl+A, Esc huỷ kéo / vẽ / bỏ chọn.
4. **Hàng rào** (chỉ DI): chọn đúng một DI → "Vẽ hàng rào"; nhấp thêm điểm, đúp / Enter xong, chuột phải bỏ điểm cuối, Esc huỷ. Thuộc tính: độ dày, bỏ hàng rào.
5. **Thuộc tính** (theo các mục đang chọn): icon (có sẵn + tự thêm, "Mặc định"), cỡ icon, ẩn nhãn, cỡ chữ nhãn, đặt lại vị trí nhãn, căn trái / giữa / phải / trên / giữa / dưới, giãn đều ngang / dọc.
6. **Lưu** = cả bản đồ qua `IMapCatalog.SaveAsync` kèm `revision`. Phiên hết hạn khi bấm Lưu ⇒ đăng nhập lại; huỷ đăng nhập ⇒ **không mất thay đổi**. Bản đồ vừa bị sửa ở nơi khác (`ModifiedElsewhere`)
   ⇒ báo, cho **Tải lại** (bỏ thay đổi) hoặc **ở lại** (giữ thay đổi), không ghi đè im lặng. Lỗi theo mục (vd đối tượng không còn) nêu tên mục.
7. **Huỷ**, đổi bản đồ, thoát chế độ sửa khi còn thay đổi ⇒ hỏi. Chuyển sang trang khác không mất thay đổi (trang giữ nguyên chế độ sửa). Trong lúc sửa, trạng thái sống vẫn cập nhật
   nhưng **không** ghi đè bản đang sửa.
8. **Cần xem lại** (chỉ khi sửa): danh sách từ `IMapCatalog.Review` (mục trỏ đối tượng đã xoá / không còn, hàng rào chưa có luật nhấp nháy, bản đồ không ảnh); "chưa kiểm hết" khi danh mục chưa nạp.
   Bấm dòng ⇒ chọn mục.
9. **Thư viện icon**: thêm PNG (≤ 128 px, kiểm trước khi gửi), xoá (đang dùng ⇒ nêu số chỗ; xoá rồi về icon mặc định). Cần `map.edit`.
10. Kích thước đặt mục lấy từ ảnh đã giải mã; chưa tải xong ảnh ⇒ chưa vào được chế độ sửa (nút tắt, ghi lý do).
11. VI + EN đủ khoá.

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Maps/{MapEditBridge,MapEditInput}.cs`, `Server.Ui/Pages/{MapEditPanel,MapIconLibraryDialog}.cs`, `tests/…/Server.Ui.Tests/{MapEditBridgeTests,MapEditPageTests}.cs`
- Sửa: `Server.Ui/Maps/MapCanvas.cs`, `Server.Ui/Pages/MapPage.cs`, `Server.Ui/Localization/MapFormat.cs`, `Server.Ui/Security/UiOperation.cs`, `Server.Ui/Resources/Strings*.resx`,
  `tests/…/MapCanvasTests.cs`, `tests/…/MapPageTests.cs`
- `docs/Ke-hoach-ban-do.md` (trạng thái); phiếu này.

## Không được
- Sửa `Core/Maps`, `Infrastructure/Maps`, `MapView` (thiếu gì thì báo); sửa `MainForm`; thêm gói NuGet; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `MapEditor.MarkSaved(bản đã gửi)`, không phải bản hiện tại: sửa tiếp trong lúc đang lưu vẫn là chưa lưu (MAP-03).
- Kéo rồi mất chuột (hộp thoại bật lên) ⇒ `CancelDrag`, không coi là thả.
- `ToolTip` / control con dựng lại nhiều lần: huỷ trên bản chép, không `SetToolTip` cho control dựng lại (lỗi D1 trang Thiết bị).
- Bản đang sửa giữ `MapItem` gốc của trường lõi không sửa ở giao diện — chuyển ngược không làm mất dữ liệu.
- Chạy CSDL mọi đầu vào / đầu ra là Chưa rõ — không phải lỗi.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` (`--artifacts-path` thư mục tạm); phá thử; ảnh harness VI / EN. Không chạy app thật.
- Dừng cho chủ dự án F5 (MAP-04 + MAP-05).

## Bổ sung — Thêm bản đồ con nhanh (chủ dự án duyệt 2026-11-26)
1. Chuột phải bản đồ trên cây → "Thêm bản đồ con"; nút "Thêm bản đồ con" cạnh "Thêm bản đồ" (theo bản đồ đang xem). Hộp Thêm bản đồ điền sẵn cha + site của bản đồ đó.
2. Ô tích "Đặt liên kết lên bản đồ cha" (mặc định bật; chỉ khi thêm mới và có chọn cha). Lưu xong bản đồ con ⇒ lần lưu thứ hai vào bản đồ cha (theo `revision`) thêm mục liên kết ở chỗ trống gần giữa ảnh.
3. Lần lưu thứ hai lỗi (cha vừa bị sửa ở nơi khác, thiếu quyền, lỗi hạ tầng…) ⇒ bản đồ con vẫn còn, trang báo rõ để đặt liên kết tay trong Sửa bản đồ. Không sửa Core (không có thao tác gộp nguyên khối).
4. Đang sửa bản đồ thì không mở được (như các nút quản lý khác).
- Được sửa thêm: `Pages/{MapTreePanel,MapDialogs}.cs`, `tests/…/MapPageTests.cs` (ngoài các tệp đã liệt kê).

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách. Mới `Maps/{MapEditBridge,MapEditInput}.cs`, `Pages/{MapEditPanel,MapIconLibraryDialog}.cs`, `tests/…/{MapEditBridgeTests,MapEditPageTests}.cs`; sửa `MapCanvas`
  (chế độ sửa, kéo thả), `MapPage` (vào / thoát sửa, Lưu, Huỷ, thư viện icon), `UiOperation` (`MapLayout`, `MapIcons`), `Strings*.resx` (63 khoá mỗi bên; đổi chữ `Op_MapEdit` thành "Thông tin bản đồ" /
  "Map details" để không trùng nút "Sửa bản đồ"), `MapCanvasTests`, `MapPageTests` (lớp giả dùng chung + cổng chặn tải ảnh). Không chạm `Core/Maps`, `Infrastructure/Maps`, `MapView`, `MainForm`.
  `MapFormat.cs` không cần sửa.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi; `dotnet test`: **1 492 / 1 492** (MapView 78, Core 517, Infrastructure 264, Server.Ui 633 — MAP-05 thêm 25, gồm phần bổ sung). Không đặt biến CSDL.
  - Phá thử 31 chỗ (lưu, xung đột, hỏi khi bỏ, điều kiện vào sửa, lớp nối, chuột / phím, khung phải, thư viện icon): lọt 4 — ghi đúng bản đã gửi khi sửa tiếp lúc đang lưu, nút Lưu khi đang vẽ
    hàng rào, chuột phải bỏ đỉnh, bước dời khi đã phóng. Đã thêm 3 test (cổng chặn lưu ở lớp giả), phá lại: cả 4 đỏ.
  - Ảnh harness (vẽ ẩn, không chạy app thật) VI / EN: tab "Chưa đặt" sau khi đặt hai mục, tab "Thuộc tính" với hai đầu vào đang chọn. Sửa theo ảnh: bảng thuộc tính lệch hàng (dòng đầu bị chồng),
    nút Lưu khi tắt vẫn tô màu nút chính, dòng trạng thái khi sửa còn đếm theo bản đã lưu.
  - Test lộ hai chỗ chỉ thấy khi chưa có handle: `ListView.SelectedItems` luôn rỗng khi danh sách chưa hiện lần nào ⇒ duyệt `Items` theo `Selected` (danh sách "Chưa đặt", thư viện icon).
    Hai test "đang tải ảnh" trước đây phụ thuộc tốc độ máy (ảnh mẫu có thể giải mã xong trước khi kiểm) ⇒ thêm cổng chặn tải ảnh ở lớp giả.
- Quyết định nhỏ:
  - Lưu thành công thì **thoát** chế độ sửa (như form cũ); sửa tiếp trong lúc đang lưu thì ở lại, vẫn là "chưa lưu".
  - `ModifiedElsewhere` / bản đồ đã bị xoá: hỏi "tải bản mới và bỏ thay đổi?" — Không = ở lại, giữ thay đổi. Lỗi không rõ đã lưu hay chưa (ngoại lệ) ⇒ giữ thay đổi, đọc lại; nếu thật ra đã lưu,
    lần lưu sau sẽ báo "nơi khác đã sửa" (không ghi đè).
  - Đang sửa: danh mục / trạng thái đổi không đè bản đang sửa; bản đồ bị xoá ở nơi khác thì không tự chuyển (lưu sẽ báo). Ảnh nền giữ theo lúc bắt đầu sửa.
  - Rời trang không hỏi: trang giữ nguyên chế độ sửa và thay đổi (không cần sửa `MainForm`). **Thoát cả chương trình** khi còn thay đổi chưa lưu thì mất — chưa có chỗ hỏi (cần `MainForm`).
  - Đặt nhiều mục: theo lưới quanh giữa khung (kéo thả: quanh điểm thả), bước ≈ 2,5 lần cỡ icon trên màn hình.
  - Nút căn / giãn đều chỉ có icon: chữ để ở tên truy cập, không đặt tooltip (bẫy D1).
  - Nút "Sửa bản đồ" để kiểu nút phụ, không đổi kiểu theo bật / tắt (xem rủi ro GDI+ dưới). Nút Lưu vẫn đổi kiểu (chỉ bật / tắt khi đang sửa).
  - Thêm bản đồ con: tiêu đề hộp "Thêm bản đồ con"; liên kết đặt ở ô trống gần giữa ảnh nhất trên lưới 6 % (không chồng mục có sẵn; kín hết thì đặt giữa ảnh). Lần lưu thứ hai
    dùng `revision` trang đang giữ — cha vừa bị sửa ở nơi khác thì báo, không ghi đè.
- **Rủi ro mở — GDI+ "Object is currently in use elsewhere":** test chuyển bản đồ 200 lần lỗi chập chờn (≈ 5 / 12 lần chạy) khi đo lại thanh nút đầu trang (`ButtonBaseAdapter.CommonLayout` → `Image.Width`)
  trong lúc luồng nền giải mã ảnh nền. Đã dò: không còn luồng giải mã ⇒ hết lỗi; tách riêng (một luồng giải mã liên tục + đo nút có icon) ⇒ không tái hiện; bỏ giải phóng ảnh icon cũ ở `UiIcons` ⇒
  vẫn lỗi; lúc lỗi, ảnh mọi nút đọc lại đều bình thường (tranh chấp thoáng qua). **Chưa tìm ra đối tượng dùng chung.** Giảm thiểu: chỉ đặt `Visible` thanh nút khi chế độ đổi (cờ riêng — `Visible`
  đọc ra false khi trang chưa hiện) ⇒ 0 / 12 lần lỗi. Khi chạy thật thanh nút vẫn đo lại lúc đổi cỡ cửa sổ nên **chưa loại trừ** được; đề xuất phiếu riêng dò tiếp (P2, hiếm).
- Bổ sung — Thêm bản đồ con: 4 test mới (chỗ trống + chỉ thêm một lần, lưu liên kết / huỷ đăng nhập / cha bị sửa ở nơi khác, ô tích chỉ khi thêm mới có cha, menu cây). Phá thử 8 chỗ: lọt 1
  (ô tích khi không chọn cha) ⇒ thêm test, phá lại đỏ. Ảnh harness VI / EN: hộp "Thêm bản đồ con" (cha + site điền sẵn, ô tích bật), thanh nút có "Thêm bản đồ con".
- Chưa kiểm / lý do:
  - Thanh nút đầu trang giờ 9 nút, không xuống dòng: màn hình 1024 px có thể chật — cần xem khi F5.
  - Menu chuột phải trên cây (`ContextMenuStrip`) không vẽ được bằng harness — test gọi lệnh của menu trực tiếp.
  - Chủ dự án F5 (MAP-04 + MAP-05): kéo thả từ danh sách bằng chuột thật, Ctrl / Shift + bấm / kéo (test không giả được phím bổ trợ — `Control.ModifierKeys` đọc bàn phím thật), Ctrl+Z / Ctrl+Y /
    Ctrl+A (cùng lý do; nút Hoàn tác / Làm lại có test), Space + kéo, chuột giữa, hộp chọn tệp icon thật, DPI 150 %.
  - CSDL `cmsnext`: lưu bản đồ có mục / hàng rào qua `EfMapStore` (test PostgreSQL ở MAP-02 đã có cho nơi lưu).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
