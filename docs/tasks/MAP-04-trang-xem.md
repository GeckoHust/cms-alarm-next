# MAP-04 — Trang Bản đồ: xem, quản lý bản đồ và ảnh nền, dữ liệu mẫu — 2026-11-25

Trạng thái: 04a Chờ kiểm tra (chủ dự án giao "tiếp tục" 2026-11-25; chưa commit) · 04b Chờ chủ dự án F5 + kiểm tra (làm 2026-11-26 theo "tiếp tục thực hiện module bản đồ"; chưa commit)
Loại: 04a Nối dữ liệu (Server + hợp đồng giao diện) · 04b Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 3.1, 3.4, 3.5, 3.6, 4, 5; phiếu MAP-01, 02, 03; mẫu nối của luật: `Server/EventAlarm/AlarmCatalogs.cs`, `RuleCatalog.cs`, `RuleDirectories.cs`, `Demo/DemoRules.cs`.

## Bối cảnh
Lõi (MAP-01), nơi lưu CSDL (MAP-02), bộ vẽ (MAP-03) đã xong nhưng chưa nối với nhau. Ba phiếu bố cục của Codex (`2026-11-25-{mainform,devices,cameras}-layout.md`) chưa commit, đang giữ `Strings*.resx`, `MainForm*`,
`OverviewPage`, `DevicesPage`, `CamerasPage`, `InfoCard` ⇒ tách làm hai nửa:
- **04a** không chạm tệp nào ở trên, làm được ngay.
- **04b** (trang, hộp thoại, chữ) chỉ bắt đầu khi ba phiếu đó đã commit, hoặc chủ dự án cho phép làm chồng.

## Yêu cầu / tiêu chí nghiệm thu — 04a
1. `IMapCatalog` (hợp đồng giao diện): số phiên bản các danh mục trang dựa vào, trạng thái, tra tham chiếu, "Cần xem lại", ảnh chụp trạng thái sống, tải ảnh nền, báo động đang giữ, ghi qua lõi (kiểm lại `map.edit`). Không chứa luật.
2. Nối danh mục thiết bị / camera / site / luật vào lõi bản đồ. **Chưa nạp ⇒ Chưa rõ**, không bao giờ là "không có" hay "bình thường".
3. Trạng thái sống: một lượt vẽ dùng **một** ảnh chụp (không trộn hai nhịp); dựng lại chỉ khi phiên bản nguồn đổi.
4. `--no-db`: nơi lưu bộ nhớ theo đúng ràng buộc CSDL (kiểm `revision`, ảnh mồ côi bị gỡ); có bản đồ mẫu. `--legacy-db`: không có bản đồ mẫu. Có CSDL: `EfMapStore`, `EfMapImageStore`, nạp ở nền, lỗi thì báo và thử lại.
5. Site còn bản đồ ⇒ không xoá được (`SiteNotEmpty`) ở cả `--no-db`.
6. Lớp nối Core → `MapScene` (thuần, test được): trạng thái, icon, nhãn, hàng rào, số đếm liên kết; mục đang báo động nằm trên cùng.
7. Sở thích trang Bản đồ (bản đồ mở gần nhất, tự chuyển, hiện nhãn, thời gian giữ): lưu cùng tệp, ghi phần khác không mất.

## Yêu cầu / tiêu chí nghiệm thu — 04b
1. Trang theo `Ke-hoach-ban-do.md` 3.6 phần **Xem** và **Quản lý bản đồ**: cây có tìm, khung vẽ, đường dẫn, phóng, nhãn, dòng trạng thái, rê / bấm hiện thông tin, đúp liên kết để vào bản đồ con.
2. Thêm / sửa / xoá / đổi thứ tự bản đồ, chọn ảnh nền (đăng nhập, `map.edit`); ảnh hỏng / quá cỡ báo đúng lý do; phiên hết hạn khi lưu không mất dữ liệu đã nhập.
3. Ảnh nền tải ở nền, huỷ khi chuyển bản đồ; giữ ảnh đang mở và một ảnh gần nhất. Kích thước đặt mục lấy từ `MapBackground.Size` (đã xoay theo hướng chụp), không từ `ImageHeader`.
4. Không bản đồ / chưa nạp / không ảnh / CSDL chưa có Gateway đều có chữ giải thích. VI + EN đủ khoá.

## Được sửa — CHỈ các tệp này
- 04a mới: `Server.Ui/Data/Maps.cs`, `Server.Ui/Maps/MapSceneBuilder.cs`, `Server/Maps/{MapCatalogs,MapCatalog,MapDirectories,MemoryMapStore}.cs`, `Server/Demo/DemoMaps.cs`, `tests/…/Server.Ui.Tests/{MapCatalogsTests,MapSceneBuilderTests}.cs`
- 04a sửa: `Server.Ui/Data/UiServices.cs`, `Server.Ui/Preferences/UiPreferences.cs`, `Server/Demo/{DemoEnvironment.cs,README.md}`, `Server/Program.cs`
- 04b mới: `Server.Ui/Pages/{MapPage,MapTreePanel,MapDialogs}.cs`, `Server.Ui/Localization/MapFormat.cs`, test tương ứng
- 04b sửa: `Server.Ui/Shell/PageCatalog.cs`, `Server.Ui/Security/UiOperation.cs`, `Server.Ui/Resources/Strings*.resx`
- `docs/Ke-hoach-ban-do.md` (trạng thái, chỗ làm rõ); phiếu này.

## Không được
- Sửa tệp Codex đang giữ; thêm gói NuGet; sửa `Core/Maps`, `Infrastructure/Maps`, `MapView` (thiếu gì thì báo); tự phát báo động giả theo giờ; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `SiteInUseElsewhere` gọi **trong khoá** của danh mục thiết bị ⇒ chỉ đọc ảnh chụp, không gọi ngược.
- `NativeWindow` / `ToolTip` giữ tham chiếu control đã bỏ (lỗi D1 của phiếu Thiết bị) ⇒ 04b không `SetToolTip` cho control dựng lại nhiều lần; huỷ control con phải duyệt bản chép.
- Chạy CSDL mọi đầu vào / đầu ra là Chưa rõ (chưa có Gateway) — đúng thực tế, 04b phải có dòng giải thích.
- Dữ liệu mẫu: DI0, DI1 là NC mà giá trị mẫu là 0 ⇒ hiện "Đang kích hoạt" (theo chiều NO / NC của CMS cũ) — đúng luật; nếu cần mẫu yên hơn thì sửa `DemoDeviceCatalog` ở MAP-06.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` (`--artifacts-path` thư mục tạm, không đặt biến CSDL); phá thử. Không chạy app thật.
- 04b: ảnh harness VI / EN; dừng cho chủ dự án F5.

## Kết quả — người triển khai ghi
### 04a
- Tệp đã sửa: đúng danh sách. Mới 7 tệp mã + 2 tệp test; sửa `UiServices`, `UiPreferences`, `DemoEnvironment`, `Program`, `Demo/README.md`, `Ke-hoach-ban-do.md`. Không chạm `Core/Maps`, `Infrastructure/Maps`, `MapView` và tệp Codex đang giữ.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi; `dotnet test`: **1 441 / 1 441** (MapView 78, Core 517, Infrastructure 264, Server.Ui 582 — gồm test giao diện Codex chưa commit; 04a thêm 34). Không đặt biến CSDL.
  - Phá thử 72 chỗ trên bản chép: lọt 2 — thiếu test giữ phần Bản đồ khi ba trang kia có đủ (đã thêm, chạy lại đỏ), và một điều kiện thừa trong dữ liệu mẫu (đã bỏ).
  - Vẽ bản đồ mẫu ra ảnh tệp, xem "Tổng thể" và "Tầng 2": hàng rào, nhãn dời, liên kết có số đếm, "?", mất kết nối, đã tắt hiện đúng.
- Quyết định nhỏ:
  - `IMapCatalog.CreateStateView()` dùng **một** ảnh chụp trạng thái sống bất biến; hai nhịp dữ liệu không trộn trong một lượt vẽ. Ảnh chụp dựng lại chỉ khi một trong sáu phiên bản / cờ nguồn đổi.
  - Camera bật trong CMS nhưng tắt bên VMS Pro ⇒ "Đã tắt"; camera chưa kiểm ⇒ "Chưa rõ".
  - Mục đang báo động xếp trên cùng (không bị che, bấm trúng trước). Kênh chưa biết tên thì nhãn là mã kênh ("DI2"), không để trống, không bịa.
  - Icon tự thêm vừa bị xoá, khoá lạ ⇒ icon mặc định theo loại.
  - Bản đồ mẫu chỉ có khi thiết bị cũng là mẫu; `--legacy-db` và có CSDL thì không trộn.
- Chưa kiểm / lý do:
  - Chạy thật với CSDL `cmsnext` (cần "Cập nhật lược đồ" trước; chưa cập nhật thì nhật ký báo "Đọc danh mục bản đồ từ cmsnext (sẽ thử lại)", các trang khác không ảnh hưởng). Test PostgreSQL của nơi lưu: MAP-02.
  - Xoá kênh ⇒ đọc lại bản đồ, số mục trong hộp xoá: MAP-06. Chưa có trang nào dùng `IMapCatalog`.

### 04b
- Tệp đã sửa: đúng danh sách. Mới `Pages/{MapPage,MapTreePanel,MapDialogs}.cs` (khung thông tin `MapInfoPanel` nằm trong `MapPage.cs`), `Localization/MapFormat.cs`, `tests/…/MapPageTests.cs`; sửa
  `PageCatalog` (trang thật thay `PlannedPage`), `UiOperation` (`MapAdd`, `MapEdit`, `MapDelete` — quyền `map.edit`), `Strings.resx` + `Strings.en-US.resx` (97 khoá mỗi bên). Không chạm `Core/Maps`,
  `Infrastructure/Maps`, `MapView`, tệp của 04a.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi; `dotnet test`: **1 467 / 1 467** (MapView 78, Core 517, Infrastructure 264, Server.Ui 608 — 04b thêm 21 test trang + trang Bản đồ lọt vào test chữ VI / EN mọi trang).
    Không đặt biến CSDL. `build.ps1 -ChecksOnly`: **không chạy được** — repo tạo lại 2026-11-21 chưa có `build.ps1`; khoá VI / EN và tham số định dạng do `LocalizationTests` kiểm.
  - Phá thử 14 chỗ trên trang / hộp / cây / chữ: lọt 2 — nút Sửa khi danh mục chưa nạp mà còn bản đồ cũ, số luật khi danh mục luật chưa nạp (đã thêm test, phá lại: đỏ).
  - Ảnh harness (vẽ ẩn, không chạy app thật) VI / EN: "Tầng 1" có khung thông tin, "Toà A" (chỉ liên kết, không ảnh), "Kho (chưa có ảnh)", hộp Sửa bản đồ sau khi chọn ảnh khác tỉ lệ. Sửa theo ảnh:
    nút −/+ rộng 75 px, dòng chọn trên cây nền trắng, hộp bị che ô Ghi chú khi dòng cảnh báo ảnh hiện ra, cỡ ảnh nhỏ ghi "0 GB".
- Quyết định nhỏ:
  - Ảnh nền chưa giải mã xong thì **chưa đặt mục** (khung trống + "Đang tải ảnh nền…"): vị trí tính theo kích thước ảnh đã xoay, chỉ biết sau khi giải mã. Ảnh không mở được ⇒ mục trên nền trống + dòng báo;
    mở lại bản đồ thì thử lại. Giữ ảnh đang mở + một ảnh gần nhất; chuyển bản đồ huỷ lượt tải đang chạy.
  - Chỉ trạng thái sống / báo động đổi ⇒ không dựng lại cây (giữ chỗ cuộn), đường dẫn chỉ dựng lại khi tên / cấp đổi.
  - Dòng trạng thái đếm cả bản đồ con (như số trên cây) — bản đồ toà nhà chỉ có liên kết không ghi "0 mục".
  - Đổi thứ tự: nút Lên / Xuống trong các bản đồ cùng site, cùng cha. Thêm mới mặc định cùng site, cùng cha với bản đồ đang xem.
  - Rê chuột hiện loại, tên, trạng thái; **chưa có "lần đổi cuối"** — nguồn trạng thái sống chưa mang thời điểm (cần Device Gateway).
  - Chưa có nút "Sửa bản đồ" (MAP-05), "Tự chuyển khi báo động" và dải báo động (MAP-06).
- Chưa kiểm / lý do:
  - Chủ dự án F5 (`--no-db` và CSDL `cmsnext` đã "Cập nhật lược đồ"): kéo / phóng chuột thật, chọn ảnh thật qua hộp mở tệp, xoá bản đồ (hộp xác nhận), Lên / Xuống, đăng nhập khi phiên hết hạn,
    màn hình DPI 150 %. Test không mở được hộp xác nhận / đăng nhập thật nên đường xoá và đổi thứ tự trên trang chỉ kiểm qua lõi.
  - Dữ liệu mẫu: bản đồ "Toà A" thuộc site "Kho Hà Nội" nhưng thiết bị trên "Tầng 1" thuộc "CN Đà Nẵng" (site bản đồ và site thiết bị độc lập — đúng luật, mẫu hơi lạ; sửa ở MAP-06 nếu cần).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
