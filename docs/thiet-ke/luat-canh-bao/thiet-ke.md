# Luật cảnh báo — thiết kế để duyệt (LCB-05a)

Ngày 2026-11-24 · Codex · Chờ Claude kiểm và chủ dự án duyệt. Đây là đặc tả đề xuất, không phải xác nhận chức năng đã triển khai. Bản vẽ: [mockup.html](mockup.html), mở trực tiếp, không cần máy chủ.

## 1. Căn cứ và quy ước

Đã đối chiếu AGENTS.md, CLAUDE.md, quy tắc chung, lộ trình, README phiếu; kế hoạch luật mục 1–3, 6; toàn bộ LCB-05 và scope giao diện; kế hoạch giao diện Server mục 2, 4, 5; KB-27…32, 43, 48 và L-06/08/12. Khi tài liệu kịch bản cũ khác quyết định mới (ưu tiên 0–3, rearm, bản đồ), theo kế hoạch luật đã duyệt và phiếu LCB-05a.
Nguồn chính: `Core/EventAlarm/Model/{AlarmRule,ArmStates,RuleDecision,RuleEngine,RuleProblems,RuleRules,RuleWarnings,RuleCatalogState}.cs`; kiểm thêm `UseCases/RuleCatalogService.cs`. Đường dẫn đều dưới `src/Server/CmsAlarmNext.Core/`.
Nguồn kiểu UI: `Server.Ui/Theme/UiTheme.cs`, `Controls/*.cs`, `Pages/{CamerasPage,ContactsPanel,ContactDialogs,CameraEditorDialog,VmsChannelControls,DeviceDialogs}.cs`; ảnh mốc 1–7 trong hồ sơ review. Form cũ đọc từ `cms_alarm_x64/CMS/Device Properties/AlarmProperty.cs`, Designer/resx và `CMS/frmCopyAlarmTo.cs`.
Trong các bảng, “VI / EN” là hai chuỗi cần bản địa hoá, `{n}`, `{name}`, `{site}`, `{limit}` là tham số. Tên dữ liệu người dùng không dịch. Không thêm khoá resx trong phiếu thiết kế này.
Mọi danh sách nhận diện bằng id (DI/DO bằng DeviceId + Index), không dùng tên làm khoá. Không lấy số thứ tự dòng làm id.

### Kiểu chung và kích thước

| Thành phần | Quy định |
|---|---|
| Màu lấy nguyên UiTheme | Trang #323232; thẻ #3e3e3e; ô #484848; đầu bảng #263238; chọn/chip #37474f; kẻ #505050; chữ #eceff1; phụ #b0bec5; nhấn #81d4fa; tốt #66bb6a; lỗi #ef5350; chú ý #ffa726; tắt #78909c |
| Chữ/control | Segoe UI 9.75 pt; tiêu đề nhóm 9 pt; TabHeader 10.5 pt. UiGrid, FormGrid, SectionLine, IntBox, DarkComboBox, StatusChip, UiMenus, SitePicker, DeviceDialogBase; ghép Label/TextBox/CheckBox/RadioButton/Panel sẵn có. Không cần control mới hoặc gói mới |
| Khung | Trang 1280 × 760, menu trái 232 px tại 100%; lề nội dung 16 px. Lệnh và tìm tách hàng; bộ lọc được xuống hàng. Không ép tất cả nút và ô tìm vào một dòng |
| Lưới | FitRowHeight trước khi tạo dòng; mục tiêu 28 px ở 100%, 42 px ở 150%; VirtualMode, không tự đo 20 000 dòng. Cột co theo vùng; tên rút gọn có dấu … và tooltip đầy đủ; Enter mở chi tiết chỉ đọc, không chỉ dựa vào hover |
| 150% | Cỡ chữ/khoảng cách ×1.5 trong cùng viewport 1280 × 760; menu thu gọn 64 px, biểu tượng có tooltip và tên truy cập; cột phụ chuyển xuống chi tiết. Hộp vừa vùng làm việc (tối đa rộng 1180, cao 680 px vật lý), thân cuộn dọc, tiêu đề/footer cố định. Không thu nhỏ toàn ảnh để giả lập DPI |
| Hộp | M3–5 820 × 620, M6–8/M12/M13 900 × 640; M9–11 660 × 460 ở 100%, kéo giãn. Khi nhỏ dùng một cặp nhãn–ô mỗi hàng, không cắt nhãn/lỗi. Huỷ trái Lưu trong footer bên phải |
| Phản hồi | Chấm + chữ Bật/Tắt; tam giác + chữ cảnh báo; dấu ? + chữ chưa kiểm. Không dùng màu làm thông tin duy nhất. Luật bật không có nghĩa đang bảo vệ |
| Dải cố định | “Chỉ cấu hình và mô phỏng; chưa xử lý tín hiệu thật, gửi tin, bật output, phát âm thanh hay hình.” / “Configuration and simulation only; live signals, messages, outputs, sound and video are not active.” hiện ở M1–M8, M12–M13 |

### Hành vi chung G (áp dụng mọi màn, các ngoại lệ có trong ma trận §5)

G1. Xem tự do. Nút ghi vẫn đọc rõ khi thiếu quyền/chọn sai; bấm báo lý do, không làm gì. Chỉ disable khi bận, cùng ngoại lệ an toàn M10 khi chưa biết ảnh hưởng. Kiểm quyền lại khi ghi: M3–9 `rules.manage`, M10 `devices.manage`, M11 `cameras.manage`; thêm người ở M5 cần `notifications.manage` riêng. Quyền không rõ ⇒ từ chối.
G2. Khi bận: “Đang xử lý…” / “Processing…”, khoá thao tác ghi trùng; thân vẫn đọc được. Không đóng hộp trong lúc chưa xác định kết quả. Không báo thành công trước xác nhận lưu; lỗi chắc chắn giữ bản nháp và cho thử lại thủ công.
G3. Phiên được xác minh đã hết khi lưu: “Phiên đã hết hạn. Đăng nhập lại để tiếp tục; dữ liệu nhập vẫn được giữ.” / “Session expired. Sign in again to continue; your edits are preserved.” Không tự gửi lại sau đăng nhập; kiểm phiên/quyền và người dùng bấm Lưu lần nữa. 401/403 đơn lẻ không tự kết luận hết phiên.
G4. Revision lệch: “Luật vừa được sửa ở nơi khác. Dữ liệu của bạn chưa được lưu.” / “This rule was modified elsewhere. Your edits have not been saved.” Giữ bản nháp; Tải bản mới / Reload latest hỏi Bỏ thay đổi? / Discard changes? mặc định Không / No. Không tự ghi đè. Vừa xoá: “Luật không còn tồn tại; không thể lưu lại.” / “This rule no longer exists and cannot be saved.” Chỉ Đóng / Close, nội dung còn đọc và sao chép được, không biến thành tạo mới.
G5. Mất kết nối khi ghi, chưa biết kết quả: “Chưa xác định đã lưu hay chưa. Đang đọc lại; không gửi lại yêu cầu.” / “Save outcome is unknown. Reloading to verify; do not resubmit.” Giữ hộp, chỉ cho Đọc lại / Reload; đối soát id/revision/nội dung và toàn bộ lô trước khi kết luận. Chưa đối soát được thì vẫn Unknown, không nói thất bại hoặc chưa tạo gì. Chi tiết hợp đồng cần chốt Q2.
G6. Lỗi tại ô: viền đỏ + dòng chữ, tab có “! {n} lỗi” / “! {n} errors”; danh sách lỗi cuối thân bấm/Enter tới ô kể cả tab ẩn. Lưu đưa focus tới lỗi đầu theo thứ tự tab Chung → Hành động → Người nhận. IntBox hiện tại kẹp giá trị khi rời ô: phải báo “Đã điều chỉnh về {value}” / “Adjusted to {value}”, không âm thầm dùng giá trị cũ; ô rỗng hoặc văn bản sai bị chặn trước khi lấy Value.
G7. Esc/Huỷ/X: nếu bẩn hỏi Bỏ thay đổi? / Discard changes?, mặc định Không / No; nếu không bẩn đóng. Ctrl+S = lưu tại M3–5; Enter = lưu trừ trong ghi chú nhiều dòng, tìm, combo mở, lưới hoặc ô đang lỗi. Ctrl+Tab đổi tab, Shift+Tab ngược; Space tích; mũi tên di chuyển trong lưới. Delete chỉ mở hộp xoá khi focus lưới trang. M9–11 chặn Enter kể cả focus nút xoá; Space hoặc click mới xác nhận. Không gắn AcceptButton cho xoá.
G8. Dữ liệu tham chiếu chưa nạp không tự xoá lựa chọn. Giữ id và nhãn “chưa đọc được”, không thay thành rỗng. Khi nguồn nạp lại, tính lại cảnh báo và tên, không làm mất bản nháp. Lỗi tải có Thử đọc lại / Retry loading, không polling vô hạn từ hộp.

## 2. M1–M2: trang Luật cảnh báo / Alarm rules

### M1 — Luật / Rules

Bố cục: TabHeader → dải giới hạn đợt này → lệnh → chip → lọc/tìm → UiGrid → chi tiết dòng chọn (gập được) → trạng thái đáy. Tab thứ hai M2 luôn có mặt. Không có Hiện đã xoá/Khôi phục vì luật xoá hẳn.

| Ô/nhãn VI / EN | Control, giới hạn và mặc định | Hành vi / trạng thái |
|---|---|---|
| Thêm luật / Add rule; Sửa / Edit; Thử luật / Test rule | Nút; không chọn mặc định | Thêm M3; Sửa/Thử cần đúng 1 dòng, sai báo “Chọn đúng một luật.” / “Select exactly one rule.” |
| Xoá / Delete; Khác / More | Nút đỏ viền, menu | Xoá ≥1 → M9. Khác: Sao chép sang đầu vào khác… / Copy to other inputs… → M7; Bật / Enable; Tắt / Disable; Sửa hàng loạt… / Bulk edit… → M8; Chọn cột / Choose columns |
| Tất cả / All; Đang bật / Enabled; Đã tắt / Disabled; Cần xem lại / Needs review; Chưa kiểm hết / Not fully checked | StatusChip, một chip được chọn, mặc định Tất cả | Đếm theo lọc Site/thiết bị/ưu tiên/tìm nhưng trước chip; Cần xem lại đếm mỗi luật một lần kể cả tắt; Chưa kiểm hết đếm Complete=false. Hai nhóm có thể giao nhau, không cộng thành tổng. Chưa nạp luật hiển thị ? thay 0 |
| Site; Thiết bị / Device; Ưu tiên / Priority | SitePicker; DarkComboBox; DarkComboBox: Tất cả / All, 0…4 | Mặc định tất cả; Site có Chưa có site / No site. Thiết bị phụ thuộc Site, đổi Site reset lọc thiết bị không hợp lệ và báo. Chưa nạp thiết bị không kết luận luật nằm ngoài lọc, hiện chưa áp được lọc |
| Tìm luật… / Search rules… | TextBox, 200 ký tự, rỗng | Trễ 300 ms; tìm tên luật/thiết bị/kênh/ghi chú/tên camera/người nhận, không tìm địa chỉ cá nhân. Nếu nguồn tên thiếu báo “Kết quả tìm chưa đầy đủ.” / “Search results are incomplete.” |
| Lưới | STT / No.; Đầu vào / Input; Tên luật / Rule name; Ưu tiên / Priority; Điều kiện / Condition; Có hiệu lực / Active time; Hành động / Actions; Trạng thái / State | Tỷ trọng 4/19/20/7/10/12/12/16. Ẩn sẵn Site, Nghỉ tối thiểu / Minimum interval, Ghi chú / Note. 150% giữ STT/Đầu vào/Tên/Ưu tiên/Trạng thái, phần còn lại ở chi tiết; nhớ cấu hình cột riêng từng cỡ |
| Chi tiết / Details; Ẩn chi tiết / Hide details | Nút + Label xuống dòng, tối đa 1/3 thân, cuộn dọc | Hiện nguyên tên 200 ký tự, đầu vào, thứ tự luật cùng DI, mọi hành động và mọi cảnh báo; không giới hạn 1 lý do. Không chọn hoặc chọn nhiều: hướng dẫn chọn 1, không giữ chi tiết dòng cũ |
| Đang hiện {x}/{y} luật · Đã chọn {n} / Showing {x}/{y} rules · {n} selected | Label | y là tổng sau lọc không kể chip; nếu chưa nạp ghi “Chưa đọc được luật” thay số |

Mặc định sắp theo đầu vào rồi ưu tiên giảm, tên chuẩn hoá rồi id. STT chỉ là số dòng, không phải thứ tự thi hành toàn hệ thống. Chi tiết ghi “Cùng đầu vào: ưu tiên cao trước, rồi tên, rồi id; mỗi luật chạy riêng.” / “For this input: higher priority first, then name, then ID; each rule runs separately.” Khi đổi sắp xếp, thứ tự chạy vẫn nằm trong chi tiết. Không tự kết luận hai luật trùng nghiệp vụ.
Không hành động: “Chỉ ghi báo động (khi nối xử lý thật)” / “Record alarm only (when live processing is connected)”; hợp lệ, không cảnh báo. Cảnh báo đầu dòng + số còn lại; có thể đồng thời “▲ Cần xem lại · ? chưa kiểm được hết”. Không dùng “Bình thường” khi Complete=false.
Phím: Ctrl+N, F2, Ctrl+F, Ctrl+Shift+C sao chép, Delete mở M9, Enter xem chi tiết. Tab: hai tab → lệnh trái sang phải → chip → Site → thiết bị → ưu tiên → tìm → lưới → Chi tiết; trạng thái không nhận Tab.

### M2 — Đầu vào chưa có luật ({n}) / Inputs without rules ({n})

Bố cục giữ khung M1; lệnh Tạo luật… / Create rules… → M6, Xoá chọn / Clear selection; Site, Thiết bị, Tìm đầu vào… / Search inputs… (200, rỗng) → lưới → số đã chọn. Không có lệnh xoá kênh ở tab này.
Lưới checkbox, Thiết bị / Device, Kênh / Channel, Tên kênh / Channel name, Site, Tiếp điểm / Contact (NO/NC), Trạng thái thiết bị / Device state. Chỉ DI chưa có bất kỳ luật nào (luật tắt cũng tính đã có); bỏ thiết bị đã xoá, thiết bị tắt vẫn hiện kèm chữ Đã tắt / Disabled. Kênh đếm từ 0, không gõ chỉ số tuỳ ý.
Mặc định không tích dòng; Site/thiết bị tất cả. Chọn tất cả đang hiện / Select all visible chỉ tích kết quả lọc; giữ lựa chọn ẩn với “Đã chọn {n}, ngoài bộ lọc {k}” / “{n} selected, {k} outside filters” và Chỉ hiện đã chọn / Show selected only. Không tự tích sau khi đổi lọc. Nút Tạo khi chưa chọn báo Chọn ít nhất một đầu vào / Select at least one input.
Nếu đã nạp đủ và không có dòng: “Mọi đầu vào hiện có đã có luật. Luật có thể đang tắt hoặc cần xem lại.” / “All existing inputs have rules. Those rules may be disabled or need review.” Có nút Về danh sách luật / Back to rules. DI đã có luật muốn thêm luật nữa dùng M1 Thêm, không bị cấm.
Phím Ctrl+F tìm, Space tích dòng, Ctrl+N mở M6 với lựa chọn, Esc bỏ tìm khi focus tìm. Tab: tab → Tạo → Xoá chọn → Site → thiết bị → tìm → chọn tất cả → chỉ hiện đã chọn → lưới.

## 3. M3–M5: hộp luật / Rule editor

Ba TabHeader Chung / General, Hành động ({n}) / Actions ({n}), Người nhận ({n}) / Recipients ({n}); n hành động = số nhóm bật (map, sound, camera, preset, tour, output), không cộng người nhận lần nữa. Footer Huỷ / Cancel, Lưu / Save; banner luôn thấy. Sửa nạp nguyên bản lưu, không ghi lại mặc định. M3–5 cùng một bản nháp; chuyển tab không lưu.

### M3 — Chung / General

| Ô VI / EN — trường nguồn | Control; giới hạn; mặc định | Phụ thuộc, hành vi |
|---|---|---|
| Tên * / Name * — AlarmRuleDraft.Name | TextBox 200; bắt buộc sau Trim; đếm {n}/200; mới rỗng tới khi chọn DI | Gợi ý qua SuggestName: AL_<tên kênh>, trùng thêm thiết bị rồi (2)…; cắt để đủ 200 không cắt đôi surrogate. Không đổi gợi ý nếu người dùng đã gõ; duy nhất không phân biệt hoa/thường |
| Ưu tiên / Priority — AlarmRuleDraft.Priority | DarkComboBox 0–4; mặc định 0 | 0 — thấp nhất / lowest, 1, 2, 3, 4 — cao nhất / highest; không cho gõ |
| Đang bật / Enabled — AlarmRuleDraft.Enabled | CheckBox true | Bỏ tích hiện “Luật tắt sẽ không chạy.” / “A disabled rule will not run.” Không xoá cảnh báo |
| Thiết bị * / Device *; Kênh DI * / DI channel * — AlarmRuleDraft.Input | DarkComboBox gõ để tìm, chọn id; chỉ DI thực có, Index ≥0; mới chưa chọn | Tìm không tự chấp nhận chuỗi chưa khớp. Chọn thiết bị bỏ DI cũ; không tự chọn DI đầu. Hiện địa chỉ thiết bị để phân biệt tên; không hiển thị bí mật |
| Nhóm ARM / ARM group | Label theo Site thiết bị; không nhập | “Theo Site: {site}” / “For site: {site}”; “Nhóm Chưa có site” / “No site group”; thiếu danh mục là chưa rõ nhóm, không biến thành No site. Đổi thiết bị hiển thị nhóm cũ → mới ngay |
| Điều kiện / Condition — AlarmRuleDraft.Condition | Radio Khi ARM / When armed (mặc định), Luôn báo / Always | Hướng dẫn thường trực: “Luôn báo chỉ bỏ qua DISARM; vẫn xét bật/tắt, khung giờ, bỏ qua đầu vào, lần đọc nền và nghỉ tối thiểu.” / “Always only bypasses DISARM; enabled state, active time, input bypass, baseline and minimum interval still apply.” |
| Có hiệu lực / Active time — AlarmRuleDraft.Active | Radio Cả ngày / All day (mặc định), Từ–đến / Time window | Cả ngày đặt From=To=null; giờ ẩn khỏi Tab và mờ, không xoá giờ nháp khi chuyển qua lại |
| Từ / From; Đến / To — ActiveTime.From, ActiveTime.To | TextBox nền tối HH:mm:ss, đúng 8 ký tự; 00:00:00–23:59:59; lần chọn khung đầu 22:00:00–06:00:00 | Không nhận thiếu 1 đầu hoặc bằng nhau; lỗi tại cả cặp. Qua đêm hiển thị “Tới {time} hôm sau, tính trọn giây cuối.” / “Until {time} next day, including the final second.” Khung thường cũng gồm trọn giây cuối |
| Nghỉ tối thiểu (giây) / Minimum interval (seconds) — AlarmRuleDraft.RearmSeconds | IntBox 1–100, mặc định 5 | “Phải quá {n} giây từ lần chạy trước; lần bị bỏ qua không kéo dài thời gian.” / “More than {n} seconds since the last run; skipped events do not extend the interval.” |
| Ghi chú / Note — AlarmRuleDraft.Note | TextBox nhiều dòng, 1000 ký tự, rỗng | Đếm {n}/1000, Enter xuống dòng. Không tự cắt dữ liệu đã có vượt giới hạn: báo lỗi để sửa |

Ngay dưới DI: “Đầu vào có {n} luật khác” / “This input has {n} other rules” và Xem / View mở chi tiết chỉ đọc, không bỏ bản nháp. Không cấm tạo luật thứ hai. Dưới khung giờ ghi múi giờ Server và “Chỉ xét khi tín hiệu chuyển trạng thái; bật luật/ARM/đến giờ không tự báo cho tín hiệu đã bất thường.” / “Evaluated on signal transitions only; enabling, arming or entering the time window does not trigger an already abnormal input.”
ActiveTime.AllDay, IsAllDay, IsValid, ToSeconds, Contains là giá trị suy ra/hàm, không thêm ô; hiển thị qua radio, lỗi khung và giờ chính xác giây. InputRef.DeviceId/Index gắn vào hai ô chọn, không có textbox Guid.
Tab: tab → Tên → ưu tiên → bật → thiết bị → DI → Xem luật cùng DI → điều kiện → chế độ giờ → Từ → Đến → nghỉ → ghi chú → Huỷ → Lưu. Trạng thái chung §5; nguồn thiết bị thiếu giữ đầu vào cũ chỉ đọc, mới không thể chọn.

### M4 — Hành động / Actions (AlarmRuleDraft.Actions)

| Ô VI / EN — trường RuleActions | Control; giới hạn; mặc định | Phụ thuộc / hành vi |
|---|---|---|
| Nhấp nháy và nhảy tới bản đồ / Flash and open map — FlashMap | CheckBox false | Không tích sẵn, kể cả theo form cũ; chỉ lưu cấu hình đợt này |
| Phát âm thanh / Play sound — PlaySound | CheckBox false | Chữ “Chọn tệp và phát âm thanh: đợt sau.” / “File selection and playback: a later phase.” Không nút nghe thử |
| Camera: hiện hình, chụp ảnh, ghi clip / Cameras: display, snapshot and record — Cameras | UiGrid id duy nhất, 0–4, rỗng | Tên / Name, Loại / Type, Kiểm tra / Review; Thêm camera… / Add cameras… → M13a; Bỏ / Remove chỉ gỡ khỏi nháp. Bấm thêm khi đủ 4 vẫn báo rõ, không nút mất chữ |
| Gọi preset / Go to preset — Preset | CheckBox false + IntBox 1–20, nháp 1; lưu null nếu không tích | Áp cùng số cho mọi camera chọn; không tự kiểm khả năng PTZ. Không có camera thì giá trị chỉ đọc kèm lý do, click tích báo Chọn camera trước / Select a camera first |
| Chạy tour / Run tour — Tour | CheckBox false + IntBox 1–8, nháp 1; null nếu không tích | Có thể tích đồng thời preset và tour theo model, không tự ép radio; thứ tự thực thi thật để Q3. Bỏ camera cuối khi còn PTZ báo CameraRequired, không âm thầm gỡ PTZ |
| Output / Outputs — Outputs | UiGrid DO duy nhất, rỗng; lõi không đặt trần số lượng | Thiết bị / Device, Kênh / Channel, Tên / Name, Site, Kiểm tra / Review; Thêm output… / Add outputs… → M13b; Bỏ / Remove. Cho chọn khác thiết bị/Site, thiết bị tắt có cảnh báo |
| Thời gian tác động tối thiểu (giây) / Minimum output duration (seconds) — OutputMinSeconds | IntBox 30–86400, 60 | Không output: chỉ đọc kèm “Chọn output để áp dụng” / “Select outputs to apply”; luôn giữ giá trị hợp lệ vì lõi vẫn kiểm khi danh sách rỗng |
| Giữ đến khi hết tín hiệu / Hold until input returns to normal — KeepOutputUntilNormal | CheckBox false | Không output: chỉ đọc cùng lý do; áp cho tất cả DO. “Hai tuỳ chọn output chỉ lưu; điều khiển thật từ G1-A5.” / “Both output options are stored only; live control starts in G1-A5.” |
| Người nhận — Recipients | Không ô trùng tại đây | Bảng riêng M5; Actions là nhóm bao gồm cả Recipients |

Giải thích output khi có DO: hết thời gian tối thiểu và đầu vào hiện đã bình thường mới hết yêu cầu giữ; nhiều luật giữ cùng DO thì một luật hết giữ không có nghĩa DO tắt. Đợt này không xác nhận tác động vật lý. Ô thư mục ảnh chỉ là dòng “Vị trí lưu ảnh: chờ quyết định” / “Image storage location: pending decision”, không giả có cấu hình đã lưu (Q1).
Tab: tab → map → sound → lưới camera → Thêm → Bỏ → preset checkbox → số → tour checkbox → số → lưới DO → Thêm → Bỏ → số giây → giữ → Huỷ → Lưu. Bỏ khi chưa chọn báo Chọn mục cần bỏ / Select an item to remove; Delete trong lưới con chỉ gỡ nháp và không xoá danh mục.

### M5 — Người nhận / Recipients

| Ô VI / EN — trường | Control; giới hạn; mặc định | Hành vi |
|---|---|---|
| Người nhận / Recipient — RuleRecipient.ContactId | UiGrid tên, duy nhất theo id; RuleActions.Recipients rỗng; lõi không đặt trần | Thêm từ danh bạ… / Add from contacts… → M13c; Bỏ / Remove chỉ gỡ khỏi luật |
| Email — RuleRecipient.Email | Checkbox từng dòng + Có địa chỉ / Address available hoặc Chưa có địa chỉ / Address missing | Thêm người tích nếu HasEmail=true; vẫn cho tích khi thiếu, lưu được nhưng cảnh báo |
| SMS — RuleRecipient.Sms | Checkbox + Có số / Phone available hoặc Chưa có số / Phone missing | Mặc định theo HasPhone; thiếu số không giả checkbox disabled |
| Zalo — RuleRecipient.Zalo | Checkbox + Có ID / ID available hoặc Chưa có ID / ID missing | Mặc định theo HasZalo; không dùng [–] để vừa có nghĩa thiếu địa chỉ vừa có nghĩa không thể chọn |
| Kiểm tra / Review | Label từng dòng | Đang tắt trong danh bạ / Disabled in contacts; Đã xoá / Deleted; Chưa đọc được danh bạ / Contacts unavailable. Không hiện ghi chú danh bạ vì có thể chứa địa chỉ cá nhân |
| Người mới… / New contact… | Nút phụ | Kiểm notifications.manage trước mở ContactDialog có sẵn và trước lưu; huỷ không đổi luật. Người vừa tạo chỉ thêm vào nháp sau khi đọc lại thành công; lưu người không đồng nghĩa đã lưu luật |

RuleRecipient.HasChannel suy ra: phải có ≥1 Email/Sms/Zalo mỗi dòng, bỏ cả ba báo “Chọn ít nhất một kênh gửi hoặc bỏ người này khỏi luật.” / “Select at least one delivery channel or remove this recipient.” Không tự xoá dòng. Nếu danh bạ chưa biết cờ địa chỉ thì không tự tích mặc định, giữ mọi tích cũ.
Người tắt vẫn chọn được có cảnh báo. Người đã xoá không thêm mới; tham chiếu xoá mềm có từ trước giữ được theo lõi, kèm Cần xem lại; thực sự không tìm thấy bị RecipientNotFound khi lưu. Không mang địa chỉ vào tooltip, tìm kiếm, nhãn truy cập, HTML hay log của trang luật; quyền notifications.manage chỉ mở hộp Danh bạ riêng.
Tab: tab → lưới (mũi tên tới dòng/cột, Space đổi checkbox) → Thêm → Bỏ → Người mới → Huỷ → Lưu. Dải “Chưa gửi tin; kênh gửi sẽ làm sau.” / “No messages are sent; delivery channels come later.” luôn thấy.

## 4. M6–M13: các luồng còn lại

### M6 — Tạo cho nhiều đầu vào / Create for multiple inputs

Bố cục mẫu AddVmsChannelsDialog: đầu “Sẽ tạo {n} luật” / “Create {n} rules”, tab Đầu vào / Inputs (xem trước), Chung/Hành động/Người nhận tái dùng M3–5; footer Huỷ, Tạo {n} luật / Create {n} rules. Lựa chọn lấy từ M2; không bắt làm 200 hộp.
Ô: Site/Thiết bị (mặc định theo M2), Tìm (200/rỗng), Chỉ hiện đã chọn (false), Chọn tất cả đang hiện, Bỏ chọn; UiGrid checkbox + Thiết bị/Kênh/Site/Tên luật sẽ đặt / Proposed rule name/Kết quả / Result. Tên chỉ đọc do lõi tự đặt; trường Tên và Đầu vào của mẫu ẩn, không giả cho sửa từng tên mà API không nhận. Mặc định mẫu theo M3–5. Có lỗi theo dòng: giữ toàn bộ lựa chọn, hiện “Có lỗi; chưa tạo luật nào.” / “Validation failed; no rules were created.” chỉ khi kết quả chắc chắn bị từ chối.
Tên tính trước bằng cùng SuggestName, theo thứ tự cố định DeviceId rồi Index, giữ suffix trong 200; trước ghi đọc lại tên/danh sách. Nếu dự kiến đổi tên hoặc một DI đã có luật, yêu cầu xem lại bảng mới; không lặng lẽ đổi tên sau bấm tạo. Nguyên khối, 1 dòng lỗi ⇒ không tạo dòng nào. 200 dòng dùng lưới ảo, không giới hạn 200 nếu lõi không có trần; không hứa thời gian lưu chưa đo.
Tab: các tab → lọc Site → thiết bị → tìm → chỉ đã chọn → chọn tất cả → bỏ chọn → lưới → Huỷ → Tạo. Phím Ctrl+F, Space; Enter trong tìm không tạo; Esc theo G7. Xem trước cuối phải hiện số lựa chọn ngoài bộ lọc, thiết bị tắt và nhóm Site đích.

### M7 — Sao chép sang đầu vào khác / Copy to other inputs

Bố cục M6 nhưng đầu hộp có tên nguồn đầy đủ, revision, DI nguồn và “Dùng cấu hình đã lưu; camera, output và người nhận giữ nguyên.” / “Uses saved settings; cameras, outputs and recipients remain unchanged.” Không sao chép bản nháp chưa lưu.
Ô: lọc Site=Site nguồn, Thiết bị=thiết bị nguồn, Tìm= rỗng/200; nút Mọi thiết bị / All devices chuyển phạm vi rõ bằng dòng “Phạm vi: mọi thiết bị” / “Scope: all devices”, không tự tích; checkbox chỉ đã chọn; chọn tất cả đang hiện/bỏ chọn; lưới và tên như M6. Đích chỉ DI chưa có luật, loại DI nguồn. Không DI hợp lệ hiện “Không có đầu vào chưa có luật trong bộ lọc.” / “No inputs without rules match the filters.”
Sao chép {n} luật / Copy {n} rules; tất cả nguyên khối. Giữ Enabled từ nguồn kể cả nguồn tắt, hiển thị “Luật mới sẽ tắt” / “New rules will be disabled”. ARM tính theo Site đích, không sao chép Site/ARM nguồn. Camera/DO vẫn có thể thuộc Site nguồn, nêu rõ trong tóm tắt để người dùng kiểm.
Nguồn thay đổi trước lúc ghi: dừng, tải bản nguồn mới và cho xem lại; nguồn xoá: không tạo. Hợp đồng hiện CopyAsync không có expectedRevision, cần Q2 trước khi tuyên bố chống race đã xong. Tab/phím như M6, thêm nút Mọi thiết bị sau lọc thiết bị.

### M8 — Sửa hàng loạt / Bulk edit

Bố cục: “Đổi cho {n} luật” / “Update {n} rules”, tên 5 đầu + Xem tất cả / View all (UiGrid chỉ đọc); FormGrid các CheckField; dưới là xem trước khác biệt theo luật, footer Huỷ/Áp dụng / Apply.
Các checkbox “Đổi…” / “Change…” mặc định false; bỏ tích là giữ nguyên, không phải đặt false/null. Bật / Enabled (giá trị true), Ưu tiên / Priority (0–4,0), Điều kiện / Condition (WhenArmed), Nghỉ tối thiểu / Minimum interval (1–100,5), Có hiệu lực / Active time (AllDay; khung 22–06 với cùng lỗi M3). Ô giá trị chỉ đọc/mờ khi chưa tích, nhãn vẫn rõ; không dùng trạng thái chung giả nếu các luật đang khác nhau.
Thêm người nhận / Add recipients, Bớt người nhận / Remove recipients: mỗi nhóm checkbox false + nút chọn M13c, danh sách rỗng. Thêm có checkbox kênh theo M5; bớt chọn id từ hợp người đang dùng trong lô, không cần địa chỉ. Thứ tự lõi bỏ trước, thêm sau; cùng người ở hai danh sách thì hiện “Sẽ thêm lại với các kênh đã chọn” / “Will be added back with the selected channels”. Thêm người đã có gộp OR kênh, không thay kênh cũ; muốn thay dùng bỏ rồi thêm.
Không tích trường nào: “Chọn ít nhất một trường cần đổi.” / “Select at least one field to change.” Không đổi Tên/đầu vào/camera/DO trong hộp này. Lỗi ở một luật ⇒ cả lô không lưu; xem trước {tên luật, trường, cũ → mới, lỗi}. Giữ nguyên phần không chọn. Hợp đồng concurrency Q2 áp dụng.
Tab: Xem tất cả → từng checkbox đổi và giá trị theo thứ tự trên → nhóm thêm → nhóm bớt → lưới xem trước → Huỷ → Áp dụng. Enter tại lưới không áp dụng; Ctrl+S áp dụng, Esc G7.

### M9 — Xoá luật / Delete rules

Bố cục cảnh báo “Xoá hẳn {n} luật? Không khôi phục được.” / “Permanently delete {n} rules? This cannot be undone.” Hiện 5 tên và “và {k} luật khác” / “and {k} more rules”, Xem tất cả mở danh sách cuộn đủ; luôn nêu số DI sẽ không còn luật sau xoá (không đếm DI vẫn còn luật khác), không gọi đó là bảo vệ đang hoạt động.
Không ô nhập. Nút Tắt thay vì xoá / Disable instead → cập nhật Enabled=false cho đúng tập đã chọn; Huỷ / Cancel; Xoá {n} luật / Delete {n} rules đỏ đặc. Mặc định focus Huỷ. Kiểm lại id và ảnh hưởng trước ghi, thay đổi tập/phiên bản thì hiện lại xác nhận; không tự giảm số rồi xoá phần còn lại.
Tab Xem tất cả → Tắt thay vì xoá → Huỷ → Xoá. Esc huỷ; Delete không xác nhận; Enter không xoá. Đã xoá khi hộp còn mở báo số mục không còn, yêu cầu tải lại. Quyền rules.manage cả hai lệnh ghi.

### M10 — Xoá kênh / Delete channels

Bố cục hộp sẵn có, thêm hai nhóm UiGrid đọc được bằng bàn phím: “Luật bị xoá hẳn ({n})” / “Rules permanently deleted ({n})” và “Luật còn lại mất output ({m})” / “Surviving rules losing outputs ({m})”. Liệt kê tên luật, DI của luật, DO bị gỡ; một luật có cả DI bị xoá và DO bị gỡ chỉ tính nhóm xoá, không đếm hai lần. Số m là luật duy nhất còn sống, không phải số DO.
Không ô sửa; danh sách kênh 5 tên + Xem tất cả; ghi “Thêm lại kênh không khôi phục luật.” / “Recreating a channel does not restore its rules.” Danh mục luật chưa nạp: hai số ?, “Chưa đọc được danh mục luật — chưa cho xoá kênh.” / “Rule catalog unavailable — channel deletion is blocked.” Nút xoá disabled có lý do rõ và Thử đọc lại. Thiếu thiết bị cũng chặn vì không biết tập kênh.
Huỷ, Xoá {n} kênh / Delete {n} channels. `devices.manage` đủ theo L4 dù không rules.manage; không thêm điều kiện trái chốt. Tải lại ảnh hưởng ngay trước xác nhận, nếu đổi phải xem lại. Tab Xem tất cả → lưới luật bị xoá → lưới mất DO → Thử đọc lại (chỉ khi cần) → Huỷ → Xoá; Esc huỷ, Enter tuyệt đối không xoá.

### M11 — Xoá camera / Delete cameras

Giữ hộp xoá camera hiện có: tên, số camera, Xem tất cả; thêm “{n} luật đang dùng sẽ cần xem lại; luật được giữ nguyên.” / “{n} rules using these cameras will need review; the rules are preserved.” Xoá mềm, không nói luật/camera đã được gỡ khỏi hành động. Nếu n=0 chỉ được hiển thị sau đọc thành công; nguồn luật chưa biết ghi ? và đề xuất chặn xác nhận tới khi biết ảnh hưởng (Q4).
Không ô nhập. Huỷ, Tắt thay vì xoá / Disable instead, Xoá {n} camera / Delete {n} cameras; cả tắt và xoá cần cameras.manage và đều nêu luật sẽ cần xem lại. Chọn mặc định Huỷ. Tham chiếu camera giữ để khôi phục có thể dùng lại, không tự sửa các luật.
Tab Xem tất cả → danh sách luật ảnh hưởng → Tắt thay vì xoá → Huỷ → Xoá. Esc huỷ, Enter không xoá. Vừa đổi/vừa xoá: tải lại ảnh hưởng và yêu cầu xác nhận lại, không đổi âm thầm.

### M12 — Thử luật / Test rule

Bố cục đầu hộp “CHỈ MÔ PHỎNG — dùng bản đã lưu, không gửi và không điều khiển gì.” / “SIMULATION ONLY — uses saved rules; no messages or device control.” Hai nhóm dữ liệu giả lập, lưới kết quả, chi tiết kết quả, nút Đóng. Không có nút lưu hoặc nút thử thiết bị.

| Ô VI / EN | Control; giới hạn; mặc định | Hành vi |
|---|---|---|
| Đầu vào / Input | DarkComboBox tìm DI, id; điền DI của dòng M1 | Chọn DI khác được; chỉ danh mục đã nạp; luật thử gồm mọi luật cùng DI |
| Tín hiệu / Signal | Radio Bất thường / Abnormal, Bình thường / Normal; mặc định bất thường | Checkbox Lần đọc nền / Baseline reading, false; ánh xạ đủ 4 SignalKind ở §6 |
| ARM giả lập / Simulated ARM | DarkComboBox Unknown/Armed/Disarmed; mặc định Unknown | Nhãn nhóm Site rõ ràng, không lấy trạng thái nút ARM mẫu đầu app làm thật |
| Đầu vào đang bỏ qua / Input bypassed | Checkbox false | Chỉ đổi bối cảnh thử, không sửa cấu hình thiết bị |
| Thời điểm (giờ Server) / Time (server local time) | TextBox yyyy-MM-dd HH:mm:ss, 19 ký tự, ngày hợp lệ 0001–9999 trong phạm vi chuyển DateTimeOffset được; mặc định giờ Server vừa đọc | Bây giờ / Now cập nhật; hiện TimeZoneInfo.Id và offset tại thời điểm. Không dùng giờ trình duyệt làm giờ Server. Nếu không đọc được múi giờ/giờ thì chưa tính. Giờ DST trùng/khuyết cần Q5 |
| Lần chạy trước / Last run | Radio Chưa có / None (mặc định); Cách đây / Seconds ago + IntBox 0–2147483647 (nháp 3) | Mặc định áp cùng khoảng cho mọi luật, chú thích đây là dữ liệu giả lập; tuỳ chọn Theo từng luật / Per rule mở lưới Tên, chưa có/cách đây; chống tràn khi trừ ngày, lỗi ngay dòng, không tự kẹp ngày |
| Kết quả / Results | UiGrid Thứ tự / Order, Luật / Rule, Kết quả / Result, Lý do / Reasons, Hành động dự kiến / Planned actions | Chạy (mô phỏng) / Runs (simulated), Không chạy / Does not run; hiện mọi Blocks thực trả về, không tự bịa thêm. InputNormal là lý do duy nhất khi tín hiệu bình thường theo lõi |

Mỗi thay đổi hợp lệ tính lại thuần, không cập nhật LastRuns thật; nhập đang dở thì xoá nhãn kết quả hợp lệ và ghi “Chưa tính — dữ liệu thử chưa hợp lệ” / “Not evaluated — invalid test input”. Dữ liệu nguồn đổi: kết quả ghi “Bản luật đã đổi; cần tính lại” / “Rules changed; recalculate”, không tiếp tục trưng kết quả cũ như hiện hành.
Chi tiết có tất cả cảnh báo tham chiếu và “Hết yêu cầu giữ output” / “Output hold requests cleared” (RuleDecision.Cleared, theo cặp luật/DO); đó không phải xác nhận DO đã tắt. Không có luật sau tải thành công: “Chưa có luật: chỉ ghi sự kiện khi nối xử lý thật.” / “No rules: event recording only when live processing is connected.” Nguồn luật Unknown không tính ra 0 luật.
ARM Unknown chỉ gắn “ARM không rõ — vẫn báo” / “ARM unknown — alarm still allowed” khi verdict.ArmUnknown=true; nếu bị chặn vẫn hiển thị bối cảnh Unknown nhưng không nói sẽ báo. Luật Always không tự mang nhãn ArmUnknown. Hiện cảnh báo “Tham chiếu hỏng không chặn bộ quyết định; hành động đó có thể không thực hiện được.” / “Broken references do not block the decision; those actions may be unavailable.”
Tab DI → tín hiệu → baseline → ARM → bỏ qua → thời điểm → Bây giờ → chưa có/cách đây → số → theo từng luật → lưới mốc → lưới kết quả → chi tiết → Đóng. Enter xem chi tiết, Esc đóng; F5 tính lại từ danh mục đã đọc, không gọi thiết bị. Không mở Thử trực tiếp từ bản nháp; về M1 chọn bản lưu.

### M13 — các hộp chọn / Selection dialogs

| Biến thể | Ô và dữ liệu cụ thể | Giới hạn/mặc định |
|---|---|---|
| M13a Chọn camera / Select cameras | Tìm (tên, 200), Site (tất cả), Loại / Type (tất cả theo danh mục); UiGrid checkbox, tên, loại, Site, Bật/tắt / Enabled state; Thêm {n} camera / Add {n} cameras | Chưa tích; loại đã xoá, loại id đã có khỏi tập thêm; tối đa tổng 4. Tích thứ 5 bị từ chối tại dòng với “Tối đa 4 camera mỗi luật” / “Maximum 4 cameras per rule”. Camera tắt chọn được có cảnh báo |
| M13b Chọn output / Select outputs | Tìm (tên/thiết bị/DO,200), Site=tất cả, Thiết bị=thiết bị DI; lệnh Mọi thiết bị; UiGrid checkbox, thiết bị, DO, tên, Site, trạng thái; Thêm {n} output / Add {n} outputs | Chưa tích; chỉ DO hiện có, không đã xoá; tắt được chọn có cảnh báo; không trần nghiệp vụ. Không sao chép DI index sang DO |
| M13c Chọn người nhận / Select recipients | Tìm (tên,200), trạng thái Tất cả/Đang bật/Đã tắt (mặc định Tất cả); UiGrid checkbox, tên, Email có/chưa có, SMS có/chưa có, Zalo có/chưa có, bật/tắt; Thêm {n} người / Add {n} recipients | Chưa tích; không đã xoá, không lặp id hiện có; không địa chỉ/ghi chú. Không trần nghiệp vụ; mặc định kênh sau thêm theo M5 |

Cả ba: mẫu AddVmsChannelsDialog, lưới ảo, Chọn tất cả đang hiện / Select all visible (camera chỉ chọn được nếu toàn bộ tập thêm không vượt 4, không tự chọn bừa 4 đầu); Bỏ chọn / Clear selection, Chỉ hiện đã chọn / Show selected only; đã chọn n/ngoài lọc k. Thêm chỉ chuyển vào nháp, chưa lưu luật. Bấm khi 0 chọn báo chọn ít nhất một mục; không đóng. Nguồn thay đổi thì xác minh lại lựa chọn, đánh dấu dòng không còn, không tự bỏ âm thầm.
Tab bộ lọc trái sang phải → tìm → chọn tất cả → bỏ chọn → chỉ đã chọn → lưới → Huỷ → Thêm; Ctrl+F, Space, Esc; Enter tại ô tìm chỉ lọc. Khi thiếu quyền ghi luật cho xem danh sách nhưng xác nhận thêm báo thiếu quyền. M13 không tạo người mới; M5 mở ContactDialog riêng.

## 5. Ma trận trạng thái bắt buộc (G là quy tắc chung §1, không phải bỏ qua thiết kế)

L/T/C/D = nguồn Luật/Thiết bị/Camera/Danh bạ chưa đọc được. “Không áp dụng” chỉ khi màn không sử dụng nguồn/trạng thái ấy; không suy luận thành rỗng. Dữ liệu cũ nếu giữ để đọc phải có “Dữ liệu cũ, chưa cập nhật” / “Stale data, not refreshed”.

| Màn | Rỗng | L / T / C / D chưa đọc | Bận; lỗi theo ô | Thiếu quyền; hết phiên khi ghi | Vừa sửa; vừa xoá |
|---|---|---|---|---|---|
| M1 | Chưa có luật / No rules yet; Thêm; lọc rỗng: Không khớp / No matches | L: ? và từ chối ghi/Thử; T: đầu vào chưa đọc, chưa áp lọc Site; C/D: ? chưa kiểm hết cho luật có liên kết | G2; ô nhập lỗi không áp dụng trừ tìm quá dài | G1/G3 cho Bật/Tắt; xem tự do | Nạp lại theo id giữ chọn nếu còn; mất dòng bỏ chọn, báo đã xoá |
| M2 | Mọi DI đã có luật theo §2 | L hoặc T: tab (?), không tính danh sách; C/D: không áp dụng tới mở M6 | G2; lỗi chọn=ít nhất 1 | G1; G3 ở M6, không áp dụng lưu ngay trên M2 | DI vừa có luật đánh dấu, không tạo; DI mất báo, yêu cầu xem lại |
| M3 | Chưa có thiết bị/DI: hướng dẫn cấu hình thiết bị, không chọn giả | L: không mở mới/không ghi; T: đầu vào cũ chỉ đọc, thêm chặn; C/D: giữ nháp, cảnh báo kiểm chưa đủ | G2/G6; bảng lỗi §6 | G1/G3, giữ nháp | G4; luật xoá chỉ Đóng |
| M4 | 0 camera/DO hợp lệ, không hành động vẫn hợp lệ | L như M3; T chặn thêm DO, giữ id cũ; C chặn thêm camera, giữ id; D chưa kiểm người nhận ở tab ẩn | G2/G6, tab ẩn có ! | G1/G3 | G4 cho luật; tham chiếu đổi/tắt/xoá tính lại cảnh báo, không tự gỡ |
| M5 | “Chưa chọn người nhận” / “No recipients selected”; hợp lệ | L như M3; T/C ảnh hưởng kiểm chung; D không thêm, giữ cờ cũ, không giả không địa chỉ | G2/G6 lỗi theo dòng/kênh | G1/G3; thêm mới quyền riêng | G4 luật; người xoá/tắt hiển thị §3, không mất dòng |
| M6 | 0 chọn không tạo | L/T chặn xem trước/ghi; C/D giữ mẫu và ? kiểm chưa đủ, không thêm tham chiếu mới từ nguồn thiếu | G2/G6 từng dòng + tab | G1/G3 | DI có luật/tên đổi xem lại; DI mất lỗi dòng, cả lô không tạo khi từ chối chắc chắn |
| M7 | Không DI đích phù hợp | L/T chặn; C/D ? và tóm tắt nguồn chưa đủ, không giả rỗng | G2/G6 dòng | G1/G3 | Nguồn đổi xem lại; nguồn xoá chặn; đích mất báo dòng |
| M8 | 0 chọn luật không mở; không chọn trường báo lỗi | L chặn; T/C/D giữ tham chiếu cũ, ? kiểm chưa đủ; D chặn thêm người, bớt theo id sẵn có | G2/G6 trường và dòng | G1/G3 | G4/Q2 cho cả lô; một luật mất từ chối cả lô |
| M9 | 0 luật không mở | L chặn xoá; T chưa rõ số DI bị bỏ trống nên chặn xác nhận ảnh hưởng; C/D không áp dụng | G2; lỗi theo ô không áp dụng, lỗi tập hiện đầu hộp | G1/G3 | Đổi hoặc xoá: đọc lại, xem lại toàn tập trước ghi |
| M10 | 0 kênh không mở; 0 luật ảnh hưởng chỉ khi biết | L/T chặn xoá; C/D không áp dụng | G2; lỗi theo ô không áp dụng | devices.manage/G3; không đòi rules.manage | Tập/ảnh hưởng đổi tải lại và xác nhận; kênh đã xoá không tự tạo lại |
| M11 | 0 camera không mở | L: ?/Q4; C chặn; T/D không áp dụng | G2; lỗi theo ô không áp dụng | cameras.manage/G3 | Đổi/đã xoá đọc lại và xác nhận; không báo thành công giả |
| M12 | Không DI: không tính; DI không luật: chỉ ghi sự kiện giả lập | L/T chặn tính; C/D tính quyết định được nhưng ? chưa kiểm hết hành động | Bận đọc: chưa có kết quả mới; giờ/số sai G6 | Không áp dụng: chỉ xem, không lưu | Luật đổi kết quả cũ đánh dấu; luật xoá tính lại sau tải, không giữ kết quả Chạy cũ |
| M13a/b/c | Chưa có camera/output/người / No cameras/outputs/contacts; phân biệt No matches | L không áp dụng cho đọc lựa chọn, hộp cha chặn lưu; a cần C (T/D không áp dụng); b cần T (C/D không áp dụng); c cần D (T/C không áp dụng). Nguồn cần thiếu ⇒ chưa đọc, không 0 | G2; vượt 4/lựa chọn mất lỗi tại dòng | G1 khi thêm vào nháp; hết phiên lúc lưu không áp dụng (hộp cha G3) | Tên/trạng thái đổi cập nhật; id xoá đánh dấu không cho thêm, vẫn giữ để người dùng bỏ |

Lưu còn tham chiếu mềm đã xoá được giữ theo RuleCatalogService.Check; tham chiếu Missing bị chặn. Unknown không phải Missing; không tự xóa. Các lệnh ghi có kết quả không rõ đều G5, kể cả xoá và cả lô.

## 6. Bảng phủ enum — mở trực tiếp từng tệp nguồn, không suy từ bản nháp

RuleField và RuleIssue: `RuleProblems.cs`; RuleWarningKind: `RuleWarnings.cs`; RuleBlock/SignalKind: `RuleDecision.cs`; ArmState: `ArmStates.cs`; ArmCondition: `AlarmRule.cs`. Từng dòng sau có tên đầy đủ để tự kiểm bằng tìm chuỗi chính xác.

| RuleField | Màn | VI | EN |
|---|---|---|---|
| RuleField.Name | M3/M6 | Tên luật | Rule name |
| RuleField.Input | M3/M6/M7 | Đầu vào | Input |
| RuleField.Priority | M3/M8 | Ưu tiên | Priority |
| RuleField.Enabled | M3/M8 | Đang bật | Enabled |
| RuleField.Condition | M3/M8 | Điều kiện ARM | ARM condition |
| RuleField.Rearm | M3/M8 | Nghỉ tối thiểu | Minimum interval |
| RuleField.ActiveTime | M3/M8 | Có hiệu lực | Active time |
| RuleField.Map | M4 | Nhấp nháy và nhảy tới bản đồ | Flash and open map |
| RuleField.Sound | M4 | Phát âm thanh | Play sound |
| RuleField.Cameras | M4 | Camera | Cameras |
| RuleField.Preset | M4 | Gọi preset | Go to preset |
| RuleField.Tour | M4 | Chạy tour | Run tour |
| RuleField.Outputs | M4 | Output | Outputs |
| RuleField.OutputTime | M4 | Thời gian và điều kiện giữ output | Output duration and hold condition |
| RuleField.Recipients | M5/M8 | Người nhận | Recipients |
| RuleField.Note | M3 | Ghi chú | Note |

| RuleIssue | Màn/ô | VI | EN |
|---|---|---|---|
| RuleIssue.NameRequired | M3 tên | Nhập tên luật. | Enter a rule name. |
| RuleIssue.TextTooLong | M3 tên/ghi chú; theo Field | Tối đa {limit} ký tự. | Maximum {limit} characters. |
| RuleIssue.NameDuplicate | M3 tên/M6 dòng | Tên luật đã tồn tại; chọn tên khác. | Rule name already exists; choose another name. |
| RuleIssue.InputRequired | M3 DI | Chọn một đầu vào DI. | Select one DI input. |
| RuleIssue.InputNotFound | M3/M6/M7 DI | Đầu vào không còn hoặc thiết bị đã xoá. | Input is missing or its device was deleted. |
| RuleIssue.InputHasRule | M6/M7 dòng | Đầu vào đã có luật hoặc được chọn trùng. | Input already has a rule or was selected twice. |
| RuleIssue.PriorityInvalid | M3/M8 | Ưu tiên phải từ 0 đến 4. | Priority must be from 0 to 4. |
| RuleIssue.RearmInvalid | M3/M8 | Nghỉ tối thiểu phải từ 1 đến 100 giây. | Minimum interval must be from 1 to 100 seconds. |
| RuleIssue.ActiveTimeInvalid | M3/M8 giờ | Nhập đủ Từ và Đến, hai thời điểm phải khác nhau. | Enter both From and To; they must differ. |
| RuleIssue.ConditionInvalid | M3/M8 | Chọn Khi ARM hoặc Luôn báo. | Select When armed or Always. |
| RuleIssue.TooManyCameras | M4/M13a | Mỗi luật tối đa 4 camera. | Maximum 4 cameras per rule. |
| RuleIssue.CameraNotFound | M4 camera | Camera không còn hoặc đã xoá. | Camera is missing or deleted. |
| RuleIssue.PresetInvalid | M4 preset | Preset phải từ 1 đến 20. | Preset must be from 1 to 20. |
| RuleIssue.TourInvalid | M4 tour | Tour phải từ 1 đến 8. | Tour must be from 1 to 8. |
| RuleIssue.CameraRequired | M4 camera | Chọn camera để gọi preset hoặc tour. | Select a camera for preset or tour. |
| RuleIssue.OutputNotFound | M4 DO | Output không còn hoặc thiết bị đã xoá. | Output is missing or its device was deleted. |
| RuleIssue.OutputTimeInvalid | M4 giây | Thời gian output phải từ 30 đến 86400 giây. | Output duration must be from 30 to 86400 seconds. |
| RuleIssue.RecipientNotFound | M5/M8 dòng | Người nhận không còn hoặc đã xoá. | Recipient is missing or deleted. |
| RuleIssue.RecipientNoChannel | M5/M8 dòng | Chọn ít nhất một kênh gửi cho người nhận. | Select at least one delivery channel for this recipient. |
| RuleIssue.NotFound | M3–9 toàn hộp | Luật không còn tồn tại. | This rule no longer exists. |
| RuleIssue.ModifiedElsewhere | M3–9 toàn hộp | Luật vừa được sửa ở nơi khác; hãy tải bản mới. | Rule modified elsewhere; reload the latest version. |
| RuleIssue.PermissionDenied | M1/M3–9 | Bạn không có quyền quản lý luật. | You do not have permission to manage rules. |
| RuleIssue.SourceUnavailable | M1–9 | Chưa đọc được danh mục cần dùng; chưa thể ghi. | A required catalog is unavailable; changes cannot be saved. |

Lỗi theo Field=null đặt ở đầu hộp, không gán nhầm vào Tên. SourceUnavailable thêm tên nguồn nếu kết quả có bằng chứng; không mặc định gọi tất cả là thiết bị. RuleIssue không đại diện lỗi phiên/Unknown commit: dùng G3/G5 riêng.

| RuleWarningKind | Màn (đồng thời xuất hiện M1 chi tiết, M12 kết quả) | VI | EN |
|---|---|---|---|
| RuleWarningKind.InputMissing | M3 | Không còn đầu vào | Input missing |
| RuleWarningKind.InputDeviceDeleted | M3 | Thiết bị đầu vào đã xoá | Input device deleted |
| RuleWarningKind.InputDeviceDisabled | M3 | Thiết bị đầu vào đã tắt | Input device disabled |
| RuleWarningKind.OutputMissing | M4 | Không còn output | Output missing |
| RuleWarningKind.OutputDeviceDeleted | M4 | Thiết bị output đã xoá | Output device deleted |
| RuleWarningKind.OutputDeviceDisabled | M4 | Thiết bị output đã tắt | Output device disabled |
| RuleWarningKind.CameraMissing | M4 | Không còn camera | Camera missing |
| RuleWarningKind.CameraDeleted | M4 | Camera đã xoá | Camera deleted |
| RuleWarningKind.CameraDisabled | M4 | Camera đã tắt | Camera disabled |
| RuleWarningKind.ContactMissing | M5 | Không còn người nhận | Recipient missing |
| RuleWarningKind.ContactDeleted | M5 | Người nhận đã xoá | Recipient deleted |
| RuleWarningKind.ContactDisabled | M5 | Người nhận đã tắt | Recipient disabled |
| RuleWarningKind.ContactNoPhone | M5 | Đã chọn SMS nhưng chưa có số điện thoại | SMS selected but phone missing |
| RuleWarningKind.ContactNoEmail | M5 | Đã chọn Email nhưng chưa có địa chỉ | Email selected but address missing |
| RuleWarningKind.ContactNoZalo | M5 | Đã chọn Zalo nhưng chưa có ID | Zalo selected but ID missing |

Gắn Subject bằng tên sau dấu “:”; Missing không có tên thì ghi id rút gọn để phân biệt, không suy ra địa chỉ. Complete=false thêm “? chưa kiểm được hết” / “? not fully checked”, không là một RuleWarningKind và không xoá warning đã biết. Deleted không hiện thêm Disabled cho cùng đối tượng.

| Enum đầy đủ | Màn | VI | EN |
|---|---|---|---|
| RuleBlock.InputNormal | M12 | Đầu vào bình thường | Input is normal |
| RuleBlock.Baseline | M12 | Lần đọc nền, không chạy luật | Baseline reading; rules do not run |
| RuleBlock.Bypassed | M12 | Đầu vào đang bỏ qua | Input is bypassed |
| RuleBlock.RuleDisabled | M12 | Luật đã tắt | Rule is disabled |
| RuleBlock.Disarmed | M12 | Site đang DISARM | Site is disarmed |
| RuleBlock.OutsideActiveTime | M12 | Ngoài khung giờ có hiệu lực | Outside active time |
| RuleBlock.Rearm | M12 | Chưa quá thời gian nghỉ tối thiểu | Minimum interval has not elapsed |
| SignalKind.NormalAtStartup | M12 bình thường+baseline | Bình thường khi khởi động | Normal at startup |
| SignalKind.AbnormalAtStartup | M12 bất thường+baseline | Bất thường khi khởi động | Abnormal at startup |
| SignalKind.BackToNormal | M12 bình thường, không baseline | Trở về bình thường | Returned to normal |
| SignalKind.Abnormal | M12 bất thường, không baseline | Chuyển bất thường | Became abnormal |
| ArmState.Unknown | M12; M3 giải thích | Không rõ | Unknown |
| ArmState.Armed | M12 | ARM | Armed |
| ArmState.Disarmed | M12 | DISARM | Disarmed |
| ArmCondition.WhenArmed | M1/M3/M8/M12 | Khi ARM | When armed |
| ArmCondition.Always | M1/M3/M8/M12 | Luôn báo | Always |

RuleBlock không rút gọn thành lý do đầu tiên trong chi tiết. Cả danh sách rỗng mới kết luận Chạy (mô phỏng); unknown nguồn không được biến thành Blocks rỗng. Thời gian rearm bằng N còn chặn, >N mới hết chặn; đồng hồ lùi không chặn rearm theo lõi. Không đưa trạng thái Không rõ vào radio tín hiệu Normal/Abnormal (SignalKind không có giá trị này).

## 7. Đối chiếu từng ô CMS cũ → mới

| Control cũ | Nơi mới / bỏ và lý do |
|---|---|
| txtAlarmName | M3 Tên / Name, giới hạn 200, id để sửa/xoá |
| cbxAlarmPriority | M3 Ưu tiên / Priority đủ 0–4 |
| cbxDevice, cbxIO | M3 Thiết bị / Device và DI; một DI/luật |
| numRearmInterval | M3 Nghỉ tối thiểu / Minimum interval, 1–100/5 |
| dateTimePicker1, dateTimePicker2 | M3 From/To + lựa chọn All day; chặn bằng nhau/thiếu đầu |
| chkDeactive | M3 Enabled đảo nghĩa; mặc định bật |
| txtDescription | M3 Note, 1000 |
| chkGoToMap | M4 FlashMap, mặc định false; bản mới dùng cờ thật khi có thực thi, khác lỗi L-12 |
| chkPlaySound | M4 PlaySound, false |
| txtSoundUrl, btnBrowseSoundFile, btnPlay | Để sau theo L5; không có nút phát giả |
| chkSnapshotPicture, clxCameraID | M4 Cameras: danh sách khác rỗng bật nhóm hiện hình/chụp/clip, không thêm checkbox độc lập không có trong model; chặn >4 |
| txtImageURL, btnBrowsePictureDirPath | Q1, đề xuất không có ô nhập đợt này; hiện dòng chờ quyết định, không tự coi đã chốt bỏ |
| chkGoToPreset, cbxPreset | M4 Preset checkbox + số 1–20/null |
| chkGoToTour, cbxTour | M4 Tour checkbox + số 1–8/null |
| chkSetOutput, clxOutputID | M4 Outputs; danh sách không rỗng là bật nhóm, không checkbox độc lập gây trạng thái ngầm |
| numMinOutputActiveTime, chkKeepOutputState | M4 OutputMinSeconds/KeepOutputUntilNormal; chỉ lưu, thực thi sau |
| chkSendEmail, txtEmailAddress | M5 Email theo từng người, địa chỉ chuyển sang Danh bạ riêng |
| chkSendSMS, txtSMSPhoneNumber | M5 Sms theo từng người, chỉ có/chưa có số |
| chkSendZalo, txtZaloID, linkLabelZalo | M5 Zalo theo từng người; bỏ hướng dẫn chuỗi ID ngăn dấu chấm phẩy vì chọn danh bạ |
| chkControlByCard | Bỏ theo quyết định bỏ thẻ |
| chkEnableControlLight, numLightZoneIndex | Bỏ theo quyết định bỏ điều khiển đèn |
| btnCoppyTo | M1 Khác → M7; copy bản đã lưu, hỗ trợ thiết bị khác |
| btnOK | Footer M3–5 Lưu / Save |
| frmCopyAlarmTo.checkedListBox1, chkSelectAll, btnOK | M7 lưới DI + Chọn tất cả đang hiện + Sao chép n luật, nguyên khối |
| Label/groupBox/panel trang trí | SectionLine/FormGrid tương ứng, không trường nghiệp vụ riêng |

## 8. Khác bản nháp LCB-05

| Mục nháp | Thiết kế mới | Lý do theo kịch bản |
|---|---|---|
| §2 thanh lệnh dài có Sao chép | Sao chép vào Khác, giữ Ctrl+Shift+C; tìm/lọc hàng riêng | EN 150% không đẩy ô tìm ra khỏi khung; vẫn có lệnh tại menu dòng |
| §2 cảnh báo chỉ hover, chưa kiểm không chip | Thêm chi tiết bàn phím và chip Chưa kiểm hết | Người không dùng chuột đọc đủ nhiều lỗi; không nhầm chip cảnh báo 0 nghĩa đã kiểm đủ |
| §2 đầy đủ 8 cột mọi cỡ | 150% cột phụ ở chi tiết, không mất dữ liệu | Tên 200 ký tự không ép cột trạng thái thành vài chữ |
| §3 Luôn báo (24 giờ…) | Bỏ chữ 24 giờ khỏi nhãn, giải thích chỉ bỏ qua DISARM | Người đặt ca đêm không tưởng Luôn báo bỏ qua cả lịch/bypass |
| §3 hộp 760×600 | 820×620 + reflow/scroll thân | Lỗi nhiều dòng ở EN vẫn thấy Huỷ/Lưu; DPI không đẩy footer ra màn hình |
| §3 dấu [–] thiếu địa chỉ | Checkbox thường + Có/Chưa có dưới kênh | Người dùng hiểu thiếu địa chỉ vẫn được tích và lưu cảnh báo |
| §3 ghi chú người nhận | Không đưa ghi chú danh bạ vào luật | Ghi chú tự do có thể chứa số/email, tránh lộ qua một cột khác |
| §4 tên xem trước | Chỉ đọc, tái kiểm tên trước ghi; sửa tên riêng sau tạo | CreateForInputsAsync bỏ tên mẫu, không hứa sửa từng tên mà lõi không nhận |
| §4 chọn nhiều với bộ lọc | Hiện số ngoài bộ lọc, không tự chọn khi mở rộng | Chọn 200 DI rồi đổi Site không quên các DI đã ẩn |
| §5 một mốc lần chạy | Thêm tuỳ chọn mốc từng luật; mặc định chưa có | Hai luật cùng DI có rearm khác nhau cần thử độc lập |
| §5 nhiều lý do minh hoạ | Theo đúng Blocks từ lõi; bình thường chỉ InputNormal | Không trình diễn kết quả không thể có của RuleEngine |
| §4 xoá camera chưa biết ảnh hưởng | Đề xuất chặn tới khi đọc được (Q4) | Người dùng không xác nhận với số 0 giả |
| §3/4 lưu đồng thời | Nêu rõ Unknown commit và giới hạn API Q2 | Không bấm lặp Tạo khi lần trước có thể đã commit |
| Các mục khác | Giữ | Một DI nhiều luật, tên duy nhất, xoá hẳn, ARM theo Site, mặc định, quyền và ý nghĩa hành động theo phần Đã chốt |

## 9. Trả lời 13 điểm cần soi

1. Đủ 9 trường AlarmRuleDraft, 9 trường RuleActions, From/To và 4 trường RuleRecipient ở M3–5; hằng giới hạn lấy từ AlarmRule.cs. Ô thư mục ảnh không tự quyết, Q1.
2. M3 chặn thiếu đầu/bằng nhau, qua đêm có chữ hôm sau, trọn giây To; AllDay ghi hai null. Không chuyển lịch sai thành 00:00–00:00.
3. M3 luôn hiện Site/No site, đổi thiết bị đổi nhóm; Unknown khác No site. Nhãn Always có lời giải thích mọi điều kiện còn chặn.
4. M1 nhóm theo DI và thứ tự ưu tiên/tên/id, có xem luật cùng DI; M2 không gọi có luật là được bảo vệ. M7 chỉ DI trống nhưng M3 vẫn thêm luật thứ hai.
5. M1 tách Enabled/NeedsReview/Complete; luật tắt vẫn cảnh báo, nhiều lỗi xem chi tiết bằng Enter. Chip Unknown không gộp thành lỗi hay bình thường.
6. G3–G7 và M3–5 quy định tab lỗi, bàn phím, giữ nháp, xung đột, xoá và kết quả ghi chưa rõ. Chưa khẳng định API hàng loạt chống mọi race, Q2.
7. M5/M13c không địa chỉ/ghi chú/tooltip chứa PII; kênh thiếu vẫn tích được, ≥1 kênh mới hợp lệ. Thêm người kiểm quyền riêng và không tự lưu luật.
8. M4 chặn camera thứ 5, preset/tour cần camera; DO khác thiết bị được chọn có tên/Site. Hai ô DO và mọi hành động ghi rõ chưa thực thi, thứ tự PTZ hỏi Q3.
9. M6–8 có xem trước từng dòng, tên cố định theo lõi, nguyên khối, số lựa chọn ẩn; mọi thiết bị không tự tích. Lưới ảo cho 200 dòng, hợp đồng race còn cần Q2.
10. M9 xoá hẳn và lựa chọn tắt; M10 tách luật xoá/luật còn mất output, quyền theo L4. M11 giữ luật và cảnh báo; tất cả không Enter xoá.
11. M12 chỉ bản lưu, dữ liệu giả lập, giờ Server, đủ enum/Blocks/Cleared; không gọi thiết bị. Mốc từng luật không thay trạng thái runtime.
12. Khung 1280×760, reflow 150%, tên 200 có chi tiết; 2000 luật/20000 DI dùng lưới ảo và cache theo phiên bản 4 nguồn. Mục tiêu dựng lại <200 ms của nháp chưa đo, phải kiểm khi viết WinForms.
13. Cùng UiTheme, TabHeader, chip, lề 16, footer, nút chính/phụ/đỏ như Camera/Danh bạ. Dòng 28 px lấy theo font và DPI trước tạo dòng, không sao chép lỗi hàng Camera 25 px.

## 10. Câu hỏi (không dùng giả định làm nghiệp vụ đã chốt)

| # | Câu hỏi và đề xuất | Phạm vi chờ |
|---|---|---|
| Q1 | Có bỏ ô thư mục ảnh của từng luật và cấu hình tập trung trên Server không? Đề xuất tập trung khi làm Media; hiện chỉ ghi chờ quyết định, không nhận đường dẫn không được lưu. | M4, không tự thêm trường model |
| Q2 | Có duyệt bổ sung hợp đồng preview/version và đối soát kết quả không rõ cho tạo/copy/bulk/delete không? SaveAsync có expectedRevision nhưng CopyAsync/UpdateManyAsync/DeleteAsync không nhận revision xem trước; đề xuất snapshot/token và id thao tác để xác minh cả lô, giữ G4/G5 là yêu cầu nghiệm thu, chưa coi đã có. | Người triển khai phải chốt trước bảo đảm chống race/ghi lặp; không sửa lõi trong phiếu này |
| Q3 | Khi cùng tích preset và tour cho nhiều camera, thứ tự/thời gian chuyển sang tour mong muốn là gì? Đề xuất giữ được cả hai theo model, hiển thị áp chung; chỉ chốt thực thi khi làm Media, không giả rằng đã kiểm PTZ. | Không cản lưu cấu hình, cản mô tả thứ tự thực thi thật |
| Q4 | Có chặn xoá/tắt camera khi chưa đọc được số luật ảnh hưởng? Đề xuất chặn cùng lý do như M10 để không xác nhận ảnh hưởng không rõ. | M11, hành vi mới cần duyệt |
| Q5 | Nếu Server ở múi giờ DST, giờ thử trùng/không tồn tại xử lý thế nào? Đề xuất báo lỗi giờ khuyết; giờ trùng yêu cầu chọn offset hợp lệ, không tự đoán một thời điểm. | M12, giờ thường theo TimeZoneInfo Server |

## 11. Phạm vi bản vẽ và tự kiểm

Mockup tự chứa, có M1–M13 (M13a/b/c), VI/EN, 100/150%, bộ chọn trạng thái rỗng/nguồn thiếu/bận/lỗi/quyền/phiên/xung đột/đã xoá/ghi chưa rõ. Các nút điều hướng bản vẽ không ghi dữ liệu; không phải engine, không hứa kết quả thử thật. Mẫu chỉnh sửa có hành động khác mặc định luật mới để thấy cảnh báo; M3 mở mới ghi rõ mặc định.
Tự kiểm enum bằng đọc thân enum từ 5 tệp nguồn và tìm từng `Enum.Value` trong tài liệu; kiểm mọi tham số record trong bảng M3–5. Kiểm HTML không tài nguyên ngoài, cú pháp JavaScript bằng Node đã kiểm có sẵn; ghi kết quả chạy thực tế trong phiếu. HTML 150% chỉ mô phỏng bố cục, không thay kiểm WinForms DPI thật.
