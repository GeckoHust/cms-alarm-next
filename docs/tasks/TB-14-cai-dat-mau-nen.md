# TB-14 — Nút Cài đặt và chọn màu nền (mặc định Navy) — 2026-12-05

Trạng thái: Chờ kiểm tra (commit `14b58fd` — chờ chủ dự án xem F5 + Codex review). Chủ dự án duyệt 2026-12-05 theo đề xuất:
Q1 chuyển ngôn ngữ vào Cài đặt, Q2 chưa làm màu chủ đạo / cỡ chữ, Q3 xem trước + Hủy / Lưu.
Loại: Tính năng (giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`docs/Ke-hoach-client-truc-ban.md` mục 1.1, 2.4; phiếu `TB-01-wpf-nen-fluent.md`, `TB-02-khung-truc-ban.md`.
Mẫu tham khảo (chỉ đọc, repo khác): `D:\My Projects\VMSPro\VMS.Client\Services\ThemeManager.cs`, `Dialogs\ClientSettingsDialog.xaml`.

## Bối cảnh
Chủ dự án yêu cầu 2026-12-05: thêm nút **Cài đặt** như VMS Pro Client (bánh răng góc phải thanh tiêu đề → hộp "Cài đặt", tab "Giao diện"),
cho chọn **màu nền** của phần mềm, **mặc định Navy**. Phiếu chen giữa kế hoạch C1 (TB-03…TB-13 giữ nguyên số).

Khảo sát:
- VMS.Client có 5 bộ nền tối Navy / Charcoal / AMOLED / Slate / Plum (`ThemeManager.BaseThemePresets`), xem trước ngay khi chọn, Hủy trả lại, Lưu ghi tệp.
  Dùng **cùng mã màu** để các sản phẩm SilverSea trông thống nhất.
- WPF-UI 4.3.0 theme Dark (đọc từ `Wpf.Ui.dll`): đa số mặt nền là lớp trắng trong suốt phủ lên nền cửa sổ (`CardBackgroundFillColorDefaultBrush` `#0DFFFFFF`,
  `ControlFillColorDefaultBrush` `#0FFFFFFF`, `SubtleFill…`) ⇒ tự ăn theo nền mới. Chỉ ~20 brush nền **đặc** (`#FF202020`, `#FF2C2C2C`…) cần ghi đè.
- Client hiện dùng `{DynamicResource ApplicationBackgroundBrush}` cho cửa sổ và `CardBackgroundFillColorDefaultBrush` cho các khung — không có màu nền viết cứng.

## Bảng màu (giống VMS.Client)
| Khoá | Tên | Nền chính | Nền phụ (popup, tab chọn) | Thanh bên | Nền tối nhất | Viền |
|---|---|---|---|---|---|---|
| `navy` (mặc định) | Navy | `#1A1A2E` | `#16213E` | `#12122B` | `#0D0D1A` | `#2A2A4A` |
| `charcoal` | Charcoal | `#1C1C1C` | `#242424` | `#161616` | `#0E0E0E` | `#3A3A3A` |
| `amoled` | AMOLED | `#000000` | `#0A0A0A` | `#050505` | `#000000` | `#222222` |
| `slate` | Slate | `#1B2130` | `#222A3A` | `#151C28` | `#0E1420` | `#3A4258` |
| `plum` | Plum | `#1C1424` | `#261C36` | `#14101C` | `#0E0A16` | `#3A2A54` |

Ánh xạ sang khoá WPF-UI (ghi đè ở cấp trên cùng `Application.Resources`):
- Nền chính → `ApplicationBackgroundBrush`, `WindowBackground`, `SolidBackgroundFillColorBaseBrush`, `ContentDialogBackground`, `MessageBoxBackground`,
  `LoadingScreenBackground` (+ màu `ApplicationBackgroundColor`, `SolidBackgroundFillColorBase`).
- Nền phụ → `SolidBackgroundFillColorTertiaryBrush`, `SolidBackgroundFillColorQuarternaryBrush`, `ComboBoxDropDownBackground`, `ContextMenuBackground`,
  `FlyoutBackground`, `ToolTipBackground`, `SnackBarBackground`, `LayerOnMicaBaseAltFillColorTertiaryBrush`, `TabViewItemHeaderBackgroundSelected`,
  `ScrollBarTrackFillPointerOver`.
- Thanh bên → `SolidBackgroundFillColorSecondaryBrush`; nền tối nhất → `SolidBackgroundFillColorBaseAltBrush`; viền → `CardStrokeColorDefaultSolidBrush`.
- **Không đổi:** lớp trong suốt, màu chữ, màu nhấn (accent), màu trạng thái (Bình thường / Báo động / Sự cố / Tắt).

## Yêu cầu / tiêu chí nghiệm thu
1. Thanh tiêu đề, phía phải: nút bánh răng (`Settings24`), tooltip "Cài đặt" / "Settings"; hiện cả ở màn Đăng nhập.
2. Bấm ⇒ cửa sổ **Cài đặt** (modal, giữa cửa sổ chính, kéo được), tab **Giao diện** gồm hai khối dạng thẻ:
   - **Ngôn ngữ**: ô chọn Tiếng Việt / English (Q1);
   - **Giao diện nền**: 5 ô màu có tên (Navy, Charcoal, AMOLED, Slate, Plum), ô đang chọn có viền nổi bật, chú thích "Thay đổi áp dụng ngay".
   Chân cửa sổ: **Hủy**, **Lưu** (nút chính).
3. Chọn ô màu / ngôn ngữ ⇒ áp **ngay** cho mọi cửa sổ đang mở (cửa sổ chính, cửa sổ Cài đặt, danh sách thả xuống, tooltip) để xem trước.
4. **Hủy**, nút X, phím **Esc** ⇒ trả lại màu và ngôn ngữ như trước khi mở; không ghi tệp.
5. **Lưu** ⇒ ghi `%LocalAppData%\CMSAlarmNext\desktop.json` (trường `backgroundTheme`, `language`); khởi động lại vẫn giữ.
   Màu được áp **trước** khi hiện cửa sổ chính (không nháy xám rồi mới sang Navy).
6. Mặc định **Navy**: chưa có tệp, tệp cũ chưa có trường, hay giá trị lạ ⇒ Navy (giá trị lạ ghi log cảnh báo, không lỗi).
7. Màu trạng thái và chữ không đổi; đọc rõ trên cả 5 nền (kiểm bằng ảnh chụp).
8. Mọi chữ hiển thị VI + EN trong resx (tên bộ màu giữ nguyên tiếng Anh như VMS nhưng vẫn qua resx).

## Thiết kế
- **Presentation** (không biết WPF):
  - `Appearance/BackgroundThemes.cs`: bản ghi `BackgroundTheme` (khoá + 5 mã màu dạng chuỗi `#RRGGBB`), danh mục cố định, `Default` = Navy, `Find(key)` không phân biệt hoa/thường.
  - `Appearance/IThemeService.cs`: `Apply(BackgroundTheme)`; `Settings/ISettingsDialog.cs`: `bool? Show(SettingsViewModel)`.
  - `ClientPreferences.BackgroundTheme` (mặc định `navy`), `Normalize` đưa giá trị lạ về `navy`.
  - `Settings/SettingsViewModel.cs`: danh sách ô màu + ngôn ngữ, chọn ⇒ gọi `IThemeService` / `ILocalizer` ngay; `Save()` ghi tuỳ chọn một lần; `Cancel()` trả giá trị lúc mở.
  - `MainViewModel.OpenSettingsCommand` ⇒ tạo `SettingsViewModel`, gọi `ISettingsDialog`.
- **Desktop** (WPF):
  - `Services/ThemeService.cs`: chuyển mã màu ⇒ thay brush mới cho các khoá ở bảng ánh xạ (thay đối tượng, không sửa `Color` của brush có sẵn).
  - `Services/SettingsDialog.cs` + `Views/SettingsWindow.xaml(.cs)` (`ui:FluentWindow`, `Owner` = cửa sổ chính, `ShowDialog`, Esc = Hủy, X = Hủy).
  - `App.xaml.cs`: đăng ký DI; áp màu từ tuỳ chọn trước `MainWindow.Show()`.
  - `MainWindow.xaml`: nút bánh răng; bỏ cụm VI / EN khỏi thanh tiêu đề nếu Q1 = chuyển vào Cài đặt.

## Câu hỏi cho chủ dự án (phiếu ghi theo đề xuất)
- **Q1.** Ngôn ngữ: chuyển vào Cài đặt và **bỏ** nút VI / EN trên thanh tiêu đề như VMS (đề xuất — đổi ngôn ngữ hiếm, thanh tiêu đề gọn hơn),
  hay giữ cả hai chỗ?
- **Q2.** **Màu chủ đạo** (8 màu) và **Cỡ chữ** (4 mức) VMS có: đợt này **chưa làm** (đề xuất — phiếu sau), hay làm luôn?
- **Q3.** Xem trước ngay + Hủy / Lưu như VMS (đề xuất), hay chọn là lưu luôn không cần nút Lưu?

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Preferences.cs`, `MainViewModel.cs`
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Appearance/*` (mới), `Settings/*` (mới)
- `src/Clients/CmsAlarmNext.Desktop/App.xaml.cs`, `MainWindow.xaml`
- `src/Clients/CmsAlarmNext.Desktop/Services/ThemeService.cs`, `Services/SettingsDialog.cs` (mới)
- `src/Clients/CmsAlarmNext.Desktop/Views/SettingsWindow.xaml(.cs)` (mới)
- `src/Clients/CmsAlarmNext.Desktop/Resources/Strings.resx`, `Strings.en-US.resx`
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/` — `Fakes.cs`, `MainViewModelTests.cs`, `ShellInfrastructureTests.cs`, `SettingsTests.cs` (mới)
- `docs/Ke-hoach-client-truc-ban.md` (thêm dòng TB-14), `tiendotrienkhai.md`, phiếu này (Kết quả, trạng thái).

## Không được
- Thêm màu chủ đạo / cỡ chữ (Q2), đổi màu trạng thái, thêm gói NuGet, đụng Server UI hay `server-ui.json`.
- Gọi `ApplicationThemeManager.Apply` của WPF-UI hay `ThemeMode` của WPF (cảnh báo WPF0001 ⇒ build đỏ).
- Sửa repo VMSPro. Commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Khoá ở cấp trên cùng `Application.Resources` thắng khoá trong `MergedDictionaries` (theme WPF-UI) — ghi đè đúng cấp. Brush của theme có thể đã `Freeze`
  ⇒ luôn tạo brush mới.
- Template WPF-UI tham chiếu bằng `StaticResource` sẽ không đổi khi xem trước — vì vậy áp màu trước khi tạo cửa sổ; chỗ nào chỉ đổi sau khi mở lại thì ghi vào Kết quả.
- Đổi ngôn ngữ trong hộp rồi Hủy phải trả lại cả chữ trong VM (đi qua `ILocalizer.SetLanguage` như hiện nay).
- Gotcha 5: build / test với `--artifacts-path`; chụp riêng cửa sổ app (PrintWindow). `desktop.json` của chủ dự án đang có — sao lưu trước khi chạy thử, trả lại sau.
- Tệp mới CRLF (Gotcha 6).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` client + toàn sln xanh.
- Test mới: danh mục (Navy đầu và mặc định, khoá không trùng, mã màu hợp lệ, `Find` khoá lạ ⇒ null); tuỳ chọn (thiếu trường / giá trị lạ ⇒ `navy`, lưu rồi đọc lại);
  `SettingsViewModel` (chọn ⇒ áp ngay; Hủy ⇒ áp lại giá trị cũ, không ghi; Lưu ⇒ ghi một lần; đổi ngôn ngữ rồi Hủy ⇒ trả ngôn ngữ cũ);
  `MainViewModel` (lệnh mở Cài đặt gọi hộp thoại).
- Chạy app chế độ giả (Development + `Client:UseFakeApi=true`): mở Cài đặt từ màn Đăng nhập và màn trực ban; chụp 5 nền (cửa sổ chính + hộp Cài đặt);
  Hủy trả màu; Lưu + mở lại vẫn giữ; VI và EN; đóng app mã thoát 0, log không lỗi.

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách "Được sửa" + `src/Clients/CmsAlarmNext.Desktop/MainWindow.xaml.cs` (ngoài danh sách, xem phát hiện dưới).
  Mới: `Presentation/Appearance/BackgroundThemes.cs` (`BackgroundTheme`, `BackgroundThemes`, `IThemeService`),
  `Presentation/Settings/SettingsViewModel.cs` (`SettingsViewModel`, `SettingsOption<T>`, `ISettingsDialog`), `Desktop/Services/ThemeService.cs`,
  `Desktop/Services/SettingsDialog.cs`, `Desktop/Views/SettingsWindow.xaml(.cs)`, test `SettingsTests.cs`.
  `MainViewModel`: bỏ `SwitchLanguageCommand` (Q1), thêm `OpenSettingsCommand`; đóng hộp không qua Lưu ⇒ gọi `Cancel()` trả lại.
  `JsonPreferencesStore`: trường `backgroundTheme`; giá trị lạ (ngôn ngữ, bộ nền) ⇒ mặc định + báo `onError` (tham số exception thành nullable).
  Resx VI + EN: 17 khoá (`Shell_Settings`, `Settings_*`, `Language_*`, `Theme_*`).
- **Phát hiện:** `FluentWindow` của WPF-UI 4.3.0 gán cứng `Background` lúc tạo handle (`OnSourceInitialized` → `WindowBackdrop.RestoreContentBackground`
  chỉ đọc `window.Resources`, không thấy thì dùng `#202020`) ⇒ đè `DynamicResource` trong XAML, lần chạy đầu cửa sổ vẫn xám.
  Cách xử lý: `ThemeService.UseThemeBackground(window)` gọi sau `base.OnSourceInitialized` trong `MainWindow` và `SettingsWindow`.
  **Cửa sổ mới sau này (Tra cứu — TB-11…) phải gọi hàm này.**
- Đã kiểm / kết quả (2026-12-05, `--artifacts-path %TEMP%\cmsnext-tb14`):
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi.
  - `dotnet test CmsAlarmNext.sln`: client 113 (trước 92), MapView 78, Core 598, Infrastructure 285, DeviceGateway 63, Server.Ui 725 — đạt hết.
  - Chạy app thật chế độ giả (UI Automation + PrintWindow chỉ cửa sổ app): nền mặc định Navy cả ở màn Đăng nhập (tệp tuỳ chọn cũ chưa có trường);
    nút bánh răng mở Cài đặt; chọn lần lượt 5 nền ⇒ cửa sổ chính và hộp Cài đặt đổi ngay, màu điểm ảnh khớp bảng (`#1A1A2E`, `#1C1C1C`, `#000000`,
    `#1B2130`, `#1C1424`); đổi Tiếng Việt trong hộp ⇒ chữ đổi ngay; **Hủy** ⇒ trả Navy + English, tệp không đổi; **Lưu** Slate ⇒ tệp có
    `"backgroundTheme": "slate"`; mở lại app ⇒ Slate, hộp chọn sẵn Slate; chọn AMOLED rồi đóng bằng **X** ⇒ trả Slate, tệp không đổi.
    Mã thoát 0; log chỉ có cảnh báo dữ liệu giả như mong đợi. Màu trạng thái và chữ đọc rõ trên cả 5 nền (kể cả AMOLED).
  - `desktop.json` của chủ dự án sao lưu trước, trả lại nội dung cũ sau khi thử; `server-ui.json` không đổi.
- Commit: `14b58fd` (nhánh `main`, chưa push).
- Chưa kiểm / lý do:
  - Phím **Esc** (UI Automation không gửi phím; dùng `IsCancel` chuẩn của WPF — chủ dự án thử khi F5).
  - Ô nhập đang có tiêu điểm vẫn nền xám đậm (`TextControlBackgroundFocused` `#B31E1E1E` bán trong suốt của WPF-UI, không nằm trong bảng ánh xạ) — chấp nhận được,
    chưa đổi. Danh sách thả xuống / tooltip / menu đã ghi đè nhưng chưa chụp riêng.
  - 150 % DPI / hai màn hình (TB-13).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
