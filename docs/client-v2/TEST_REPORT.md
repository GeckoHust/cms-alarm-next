# V2-01 — Báo cáo tự kiểm
Ngày 2026-12-10 · Người chạy: Codex · Windows, SDK 10.0.401, .NET 10, x64.
Chỉ chạy project V2 mới, không test toàn Solution/DB/thiết bị. Mốc: HEAD 48bffb46636fa4e3a32a443f7fcfe831e6508579 + working tree chưa commit.

## Kết quả cuối
| Kiểm | Kết quả |
|---|---|
| Build CMSAlarmNext.Client | Thành công, 0 warning, 0 error |
| Presentation.Tests | 16/16 pass |
| Services.Tests | 10/10 pass |
| Ui.Tests | 1/1 pass — một harness kiểm tuần tự nhiều tổ hợp UI |
| Tổng test | 27 pass, 0 fail, 0 skip |
| Preview | 16 ảnh bốn màn × hai theme × hai locale, thêm 3 ảnh layout |
| Localization | So khóa VI/EN và nạp resource cả hai ngôn ngữ qua harness |
| Kiến trúc | Test assembly Presentation không WPF/Server/DB; csproj không tham chiếu client cũ/Server/driver; service không network backend |
| Solution | Chỉ thêm sáu project mới và cấu hình/nesting tương ứng |
| Source | UTF-8/CRLF, kiểm XML/XAML/resx/csproj và diff phạm vi |

## Lệnh chạy
~~~powershell
dotnet build src/Clients/CMSAlarmNext.Client/CMSAlarmNext.Client.csproj --artifacts-path .run/client-v2-artifacts --no-restore -m:1
dotnet test tests/CMSAlarmNext.Client.Presentation.Tests/CMSAlarmNext.Client.Presentation.Tests.csproj --artifacts-path .run/client-v2-artifacts --no-restore -m:1
dotnet test tests/CMSAlarmNext.Client.Services.Tests/CMSAlarmNext.Client.Services.Tests.csproj --artifacts-path .run/client-v2-artifacts --no-restore -m:1
dotnet test tests/CMSAlarmNext.Client.Ui.Tests/CMSAlarmNext.Client.Ui.Tests.csproj --artifacts-path .run/client-v2-artifacts --no-restore -m:1
~~~
Restore trước đó đã thành công với NuGet audit sau khi được cấp quyền mạng cho lệnh build/test. Lần đầu sandbox báo NU1900 do không truy cập được NuGet; không tắt audit, không đổi package hay warnings-as-errors.
Các lệnh cuối dùng --no-restore với assets đã restore; máy mới cần restore trước. build.ps1 chưa có nên không dùng.

## Test bao phủ
- Count unique, Alarm/Fault/Closed, Unknown ARM/link, unsupported input không thành 0.
- Empty scope fail-closed; Guid.Empty vẫn là Site Local hợp lệ; priority P4 trước, cùng priority chờ lâu trước.
- Trend đếm unique và khoảng thời gian.
- Query mới thắng response cũ, late failure không ghi đè; dispose/logout chặn kết quả tới muộn.
- Lỗi sau snapshot giữ timestamp và đánh stale.
- Workspace key không trùng, pin/close/close-others/move, restore loại module thiếu quyền và context cũ.
- Dispose lặp từ window + DI an toàn.
- Mock seed tái lập, Empty/Unsupported/Error, scope ba profile, login fail/offline, cancellation.
- Preference roundtrip, account path isolation và file hỏng.
- UI: dựng Login/Shell/Home/Dashboard ở Dark/Light và VI/EN; lựa chọn scope/scenario không trống; refresh Unsupported/error/recover; drill-down đúng context; read/mute không đổi số vụ; logout dọn workspace; sidebar thu gọn.

## Lỗi tìm được và đã sửa trong tự kiểm
- Dispose ViewModel hai lần gây ObjectDisposedException: thêm idempotent guard và regression test.
- Harness đóng window cuối tự shutdown dispatcher: harness dùng OnExplicitShutdown.
- ComboBox hiển thị tên record hoặc trống sau reload danh sách: label ToString và SelectedItem theo model, thêm assertion.
- Late query lỗi sau khi thay yêu cầu có thể bubble: bỏ kết quả generation cũ, có test.
- Preview nền trong suốt thành đen: Root có Background resource; sáu KPI xếp một hàng trên màn rộng.
- Chữ nút primary trong Light bị style text mặc định đè foreground: thêm PrimaryTextBrush theo theme.

## Chưa kiểm / không tuyên bố
Chưa có review Claude. Chưa kiểm app thật bằng chuột/keyboard toàn bộ, DPI thực và hai màn hình; chỉ layout render 96 DPI. Không performance/soak/real API/DB/device/media. 27 tests không chứng minh các phần này.
Xem [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md) để chạy và kiểm UI. Các ảnh/test đều dùng dữ liệu giả.

## Cập nhật logo Login — 2026-12-10
- Theo mẫu SVG người dùng cung cấp: khiên/dấu kiểm và sáu nút kết nối, dựng bằng vector WPF; màu riêng Dark/Light.
- Build lại: 0 warning, 0 error. Chạy lại UI harness: 1/1 pass (11 giây), bao gồm Dark/Light và VI/EN; đã xem hai ảnh Login VI mới.
- Lượt UI test trong sandbox không trả kết quả đã được hủy; lượt chạy ngoài sandbox thành công. Không tính lượt bị hủy là pass.
- Không sửa logic nên không chạy lại 26 unit/service tests; kết quả của chúng ở trên thuộc lượt V2-01 trước.
- Ảnh WPF 1920×1080, 96 DPI đã xuất lại; chưa kiểm DPI thực, chờ chủ dự án duyệt hình.

## Cập nhật nút đóng từng tab — 2026-12-10
- Theo duyệt trong chat: nút × cạnh tên mỗi tab ngoài Home, bỏ nút đóng chung; tab ghim vô hiệu hóa nút đóng. Home được giữ cả khi đóng các tab khác và khi khôi phục danh sách cũ thiếu Home (nếu có quyền Home).
- Build lại thành công: 0 warning, 0 error. Presentation 18/18 pass; UI harness 1/1 pass (9 giây). Services không thay đổi, không chạy lại; kết quả 10/10 ở phần trước thuộc lượt nền tảng.
- Hai unit test mới kiểm Home không đóng được, tab ghim, đóng tab nền giữ lựa chọn, đóng tab đang xem chọn tab bên cạnh, restore Home và command dùng đúng tham số.
- Harness WPF kiểm Home ẩn ×, ghim/bỏ ghim đổi IsEnabled, gọi nút đóng qua ButtonAutomationPeer và xác nhận đúng tab bị dispose, tab đang xem không đổi.
- Xuất thêm 05-workspace-tabs-{dark|light}-{vi|en-US}.png; manifest hiện gồm 20 ảnh, ngoài ra 3 ảnh layout. Đã xem ảnh Dark/Light VI, không thấy nút bị cắt hoặc chồng chữ.
- Ảnh render 96 DPI; chưa kiểm thao tác chuột/keyboard trên cửa sổ thật và DPI đa màn hình. UI và review Claude vẫn chờ duyệt.

## Camera Mock — kết quả mới nhất ngày 2026-12-11
- Build CMSAlarmNext.Client: 0 warning, 0 error. Presentation 21/21; Services 11/11; UI harness 1/1 (lượt cuối 13 giây). Tổng 33 test pass, 0 fail/skip.
- Bổ sung ba test Presentation và một test Services: fail-closed quyền module/trạm, search/filter/empty, giữ Unknown, gán/xóa, layout hợp lệ, chọn lại ô sau thu nhỏ, chuyển camera đúng ID, hủy đăng ký event ngôn ngữ, danh mục Mock ổn định và cùng mã trạm.
- Harness UI: mở Camera từ menu/workspace, chuyển camera sang viewer, gán đủ 1/4/9/16 ô, kiểm UniformGrid rows/columns, chuyển tab giữ VM/layout, xóa ô, kiểm resx VI/EN; vẫn chạy lại kịch bản Login/Shell/Home/Dashboard/đóng tab.
- Thêm 20 ảnh camera 1920×1080: danh mục + bốn bố cục × hai theme × hai locale. Hai ảnh bổ sung viewer16 tại 1366×768. Manifest hiện chứa 40 ảnh chính, ngoài ra 5 ảnh layout. Đã xem ảnh Dark/Light, bố cục 4/16 và cửa sổ 1366.
- Sửa lỗi thiếu namespace Choice trong lần build đầu; cải thiện đổi ngôn ngữ danh mục bằng refresh collection, nhãn tìm kiếm riêng và khoảng trống ô hình. Các lệnh sau sửa đều đạt.
- Test trong sandbox không trả kết quả đã hủy, không tính là pass. Lượt xin quyền trước bị lỗi xét duyệt hạn mức; sau yêu cầu tiếp tục của người dùng, xét duyệt lại đã thành công và các test chạy ngoài sandbox hoàn tất.
- Chưa kiểm thao tác cửa sổ thật/DPI thực/đa màn hình, chưa video/thiết bị thật, chưa review Claude. Các hình camera chỉ là vector tĩnh gắn nhãn Mock, không chứng minh khả năng phát video.

## Xem camera theo CMS Alarm x64 — kết quả cập nhật 2026-12-11
- Build 0 warning/error. Presentation 25/25; Services 12/12; UI harness 1/1 (lượt cuối 18 giây); tổng 38 pass, không fail/skip.
- Bổ sung kiểm zoom/restore giữ đúng các đối tượng ô và camera/ô trống; từ chối drop ID không được cấp quyền/ô không thuộc workspace; đóng ô/đóng tất cả; nhóm cây khớp filter.
- Bố cục cục bộ: lưu/đọc/rename/delete, từ chối tên rỗng/trùng, lọc view malformed và ID không còn quyền; ghi lỗi không cập nhật danh sách hoặc thông báo thành công; JSON lỗi được báo; hash đường dẫn/tách tài khoản được test. Dữ liệu thử chỉ trong temp/dev.
- Harness gọi command/UI state: zoom/restore, lưu rồi mở lại, fullscreen đổi WindowStyle, ẩn shell/notification drawer, trở lại SingleBorderWindow. Không giả lập kéo chuột thực/nhấn phím thực.
- Ảnh viewer 1/4/9/16 hai theme và VI/EN đã xuất lại, cộng bốn ảnh fullscreen. Manifest 44 ảnh chính; thêm ba layout Dashboard và hai layout camera 1366. Đã xem Dark/Light và 1366: nút đóng ô Light hiển thị rõ sau sửa ContentTemplate; màu Online/Offline/Unknown phân biệt.
- Chưa xác minh thao tác drag/drop bằng chuột, phím F11/Esc, splitter trên cửa sổ thật, đa màn hình/DPI. Chưa video/SDK/PTZ/snapshot thật; chỉ Mock. Chưa review độc lập, UI chưa Approved.

## Dashboard thống kê (V2-03) — 2026-12-11
- Build `CmsAlarmNext.sln` (`--artifacts-path .run/client-v2-artifacts`): 0 warning, 0 error.
- Presentation 49/49 (thêm `StatisticsTests`: nhóm ưu tiên, cửa sổ kỳ, top 10 ổn định, phần trăm tổng 100, tổng donut = xu hướng = nguồn = loại,
  phạm vi rỗng / ngoài quyền không truy vấn, không hiện thống kê kỳ cũ khi đổi kỳ / lỗi, phản hồi cũ không đè mới, Unsupported hiện "—", drill, hạn làm mới,
  ánh xạ `Hours` đã lưu, `ChartLayout` an toàn khi kích thước 0).
- Services 19/19 (thêm `MockStatisticsTests`: số mở khớp snapshot ở cả 4 kỳ, phạm vi trạm, kịch bản Empty / Unsupported / Error / huỷ, nhãn loại có trong resx VI / EN).
- UI harness 1/1: Dashboard có thống kê và đủ 10 nguồn / 10 loại có nhãn dịch; ảnh 1920 + 1366; Ngày / Tuần / Tháng (24 / 7 / 30 mốc); Error giữ số cũ (Stale), Empty, Unsupported.
  Ảnh 02 / 03 / 05 / 07 / 08 / layout xuất lại theo (số trên chuông đổi theo dữ liệu Mock mới).
- Lỗi tìm được khi tự kiểm và đã sửa: Mock thiếu loại ở kỳ ngắn (đổi sang trọng số); nhãn ngày trục X đè nhau ở kỳ Tháng (bước nhãn theo độ rộng nhãn);
  harness vẽ chữ mới với layout cũ (bơm Dispatcher trước khi đo).
- Chưa kiểm: cửa sổ thật (nhấp, tooltip, hẹn giờ), DPI thực / đa màn hình.

## Alarm Center + Popup (V2-02) — 2026-12-11
- Build `CmsAlarmNext.sln` (`--artifacts-path .run/client-v2-artifacts`): 0 warning, 0 error.
- Presentation 74/74: `AlarmCenterTests` (sắp xếp, lọc fail-closed và vụ mở cũ vẫn tính, đọc ngữ cảnh drill, điều kiện popup, vụ mới không cướp lựa chọn / trùng không tăng số,
  version cũ không đè, Nhận → Đóng theo luật, không đóng vụ người khác giữ, xung đột version không gửi lại, Unknown ⇒ đọc lại (đã / chưa áp dụng), NoPermission không truy vấn,
  Error / Stale, mở theo `incident=`, huỷ thì bỏ sự kiện); `AlarmPopupTests` (100 vụ ⇒ 1 popup + 99 chờ, P0–P1 / ngoài quyền không bật, P4 chen lên,
  đóng / tắt tiếng không đổi trạng thái, vụ được nhận nơi khác rời popup, Nhận từ popup, Unknown đọc lại, đăng xuất đóng popup).
- Services 25/25: `MockAlarmWorldTests` (luật lệnh và version, người khác nhận, Unknown vẫn áp dụng, sinh 100 vụ, truy vấn fail-closed, Dashboard thấy thay đổi sau lệnh).
- UI harness 1/1: vòng riêng cho Báo động (provider mới mỗi tổ hợp theme / ngôn ngữ); drill dùng lại tab; người khác giữ; Unknown → đối soát; Empty; Error không dữ liệu cũ ⇒ Error,
  có dữ liệu cũ ⇒ Stale; 100 vụ: lựa chọn giữ nguyên, popup P4 + hàng đợi; đăng xuất ⇒ không còn popup. Ảnh `docs/ui-preview/client-v2/p2/`.
- Chưa kiểm: popup trên màn hình thật / focus khi đang gõ, DPI thực / đa màn hình, âm thanh thật, Server thật.

## V2-04 — Tự kiểm ngày 2026-12-11
Người thực hiện: Codex. Cơ sở: `b3f6d7e` + working tree V2-04; giữ nguyên các thay đổi MED-01a đang có sẵn. SDK 10.0.401 / .NET 10, Windows x64. Không chạy test toàn Solution có DB/thiết bị.

| Kiểm | Kết quả |
|---|---|
| `dotnet build CmsAlarmNext.sln --artifacts-path .run/client-v2-artifacts --no-restore -m:1` | 0 warning, 0 error |
| Presentation.Tests | 89 pass |
| Services.Tests | 31 pass |
| Ui.Tests | 1 pass — tổng 121 test, 0 fail, 0 skip |
| Ảnh V2-04 | 52 PNG tiền tố 20-/21- ở `docs/ui-preview/client-v2/p2/` |

- Unit test: quyền rỗng không truy vấn, thu hồi quyền trạm không mở rộng scope; Unknown không vào Disarmed/Offline; tìm kiếm/khu vực/thứ tự ngoại lệ, số đếm cùng scope; phản hồi cũ/dispose không ghi đè; lỗi giữ timestamp và last-known; lưới/danh sách giữ lựa chọn.
- ARM: thiếu quyền/Offline/Unknown khóa lệnh; xác nhận trạm đích và Pending không gửi lặp; Unknown đã/chưa áp dụng, cùng trạng thái nhưng khác mã lệnh không được báo thành công; xung đột trong lúc xác nhận giữ version đã chụp và hiển thị dữ liệu mới; Mock kiểm idempotency/version/quyền, Dashboard dùng chung state.
- Harness WPF: cây 12 trạm/3 khu vực, lọc Unknown, Empty/Stale, tab theo trạm chống trùng, site ngoài quyền bị chặn, scope thiết bị cố định; sự kiện trạm/báo động cập nhật mà không đổi lựa chọn; drill Chi tiết → Báo động → Chi tiết → Camera, logout dọn workspace.
- Khóa resx VI/EN được so đầy đủ, mọi khóa Text[...] trong XAML phải tồn tại. Preview dùng RenderTargetBitmap 96 DPI, không Show cửa sổ; timestamp seed cố định 2026-12-10T08:00:00Z, ngày chạy kiểm 2026-12-11.
- Build/test ngoài sandbox vì dotnet trong sandbox không trả kết quả. Một lần harness thất bại do PNG cũ đang được trình xem giữ memory mapping; đã đổi ghi PNG qua file tạm và thay thế nguyên tử, không đóng ứng dụng của chủ dự án.
- Chưa kiểm: Server/DB/thiết bị thật, DPI thực/hai màn hình, thao tác chuột/phím/hộp xác nhận trên cửa sổ đang Show; review độc lập Claude còn chờ. Chủ dự án đã duyệt giao diện V2-04 trong chat ngày 2026-12-11; việc duyệt không thay thế các kiểm chứng còn thiếu.

## V2-04C — Tự kiểm ngày 2026-12-12
Codex · Windows/.NET 10 · nền `0e8dade` + thay đổi màu Giám sát. Build/test dùng `--artifacts-path .run/client-v2-artifacts --no-restore -m:1`; chỉ chạy test Client Mock.
- Build `CmsAlarmNext.sln`: 0 warning, 0 error.
- Presentation.Tests: 98 pass; Services.Tests: 31 pass; Ui.Tests: 1 pass — tổng 130, không fail/skip.
- Mới: 7 tổ hợp trạng thái màu và 1 test chuyển trạng thái cây (đã nhận/chưa đóng/đóng hết/đổi bảo vệ). Harness kiểm màu brush XAML theo cả hai theme, đủ 4 trạng thái, tự cập nhật sau đóng vụ và giữ lựa chọn; so khóa resx VI/EN.
- 12 ảnh mới `22-monitoring-colors-*`, manifest chung p1; ảnh hồi quy Giám sát 20-* được cập nhật. Bộ ảnh 22-* dùng dữ liệu Mock đã nhận/đóng vụ trong provider riêng, không sửa seed hay dữ liệu mặc định.
- Đã xem ảnh lưới Dark và danh sách Light; các ảnh render từ XAML thật, 96 DPI. Chưa kiểm cửa sổ thật/DPI thực/thiết bị; UI bản màu và review Claude còn chờ. Không commit/push.
## V2-04C — Mock mặc định đủ bốn trường hợp (bổ sung 2026-12-12)
Bản này thay thế bộ ảnh thử 22-* và dữ liệu mặc định cũ. ST-01 ARM/Online/0 vụ mở, ST-02 DISARM/Online/0, ST-03 ARM/Online/có vụ mở, ST-04 Unknown/Offline/0. Chỉ ST-03 giữ vụ mở mẫu; lịch sử trạm khác vẫn còn để thống kê. Chấm Offline chuyển xám. Dữ liệu dùng chung Dashboard/Monitoring/Alarm Center.

Ảnh chụp trực tiếp từ provider mặc định, không thực hiện lệnh nhận/đóng trước khi chụp:
- [Lưới Dark](../ui-preview/client-v2/p2/23-monitoring-default-grid-dark-vi.png) · [Lưới Light](../ui-preview/client-v2/p2/23-monitoring-default-grid-light-vi.png).
- [Danh sách Dark](../ui-preview/client-v2/p2/23-monitoring-default-list-dark-vi.png) · [Danh sách Light](../ui-preview/client-v2/p2/23-monitoring-default-list-light-vi.png).
- Build Solution 0 warning/error; Presentation 98, Services 33 đạt; WPF 1 đạt; tổng 132 test, 0 fail/skip. Đã xuất 12 ảnh 23-* và kiểm Dark/Light. Test dịch vụ so trạng thái/vụ mở trên ba nguồn dùng chung, đầu giờ và seed khác; harness kiểm đủ màu rồi mới thử nhận/đóng vụ.
- Đóng/mở lại Client đã build để nạp Mock mới. Chờ chủ dự án kiểm UI; chưa commit/push, chưa kiểm DPI thực/thiết bị thật; review Claude còn chờ.
Phê duyệt V2-04C ngày 2026-12-12: chủ dự án đã duyệt giao diện và Mock mặc định mới (ảnh 23-*), yêu cầu commit. Review độc lập Claude và các kiểm chứng thực tế nêu trên vẫn còn chờ. Xem mục 8 UI_APPROVAL.md.

## V2-05 — Tự kiểm ngày 2026-12-12
Người thực hiện: Claude. Cơ sở: `5950f14` + working tree V2-05 (giữ nguyên thay đổi MED-01a đang có sẵn). SDK 10.0.4xx / .NET 10, Windows x64.

| Kiểm | Kết quả |
|---|---|
| `dotnet build CmsAlarmNext.sln --artifacts-path .run\client-v2-artifacts` | Đạt, 0 cảnh báo / 0 lỗi |
| Presentation.Tests | 108 đạt (thêm `NotificationCenterTests` 9 test + 1 test `ClientTests`) |
| Services.Tests | 33 đạt |
| Ui.Tests (harness) | 1 đạt; 16 ảnh mới `p2/30-notifications-*`, xuất lại các ảnh cũ |

- Đã kiểm bằng test: badge theo phạm vi, "—" khi chưa tải / lỗi / không có quyền xem vụ; vụ trùng không nhân đôi, bản cũ tới muộn bị bỏ; tin hệ thống từ sự kiện trạm, bỏ ARM do chính mình đổi; đọc theo tab không đụng tab khác, không đổi trạng thái vụ; giới hạn tin, 100 vụ dồn dập; mở đúng đích, báo lỗi khi không mở được; đăng xuất xoá và bỏ sự kiện sau đó; tắt tiếng chung header ↔ popup.
- Chưa kiểm: cửa sổ thật (nhấp, Esc, cuộn), âm thanh thật, Server / realtime thật, DPI thực / hai màn hình.