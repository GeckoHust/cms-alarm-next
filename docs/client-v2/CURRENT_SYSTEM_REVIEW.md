# Khảo sát Solution cho Client V2
Ngày 2026-12-10 · Người khảo sát: Codex · Chỉ đọc mã nguồn, chưa build/chạy ứng dụng.
Mốc: nhánh main, HEAD 48bffb46636fa4e3a32a443f7fcfe831e6508579, kèm working tree chưa commit. Kết luận dưới đây áp dụng working tree tại lúc khảo sát, không chỉ HEAD.

## 1. Kết luận
Có thể triển khai độc lập bốn màn đầu bằng Mock. Chưa đủ hạ tầng để tích hợp Client thật mà vẫn giữ Server nguyên trạng: host Client Gateway REST/SignalR chưa thấy được triển khai trong source đang khảo sát. Không nên dùng trực tiếp các catalog/UseCase nội bộ Server để lách giới hạn đó.

## 2. Bằng chứng
| Hạng mục | Hiện trạng kiểm được | Nguồn trong repo |
|---|---|---|
| Solution | 21 project: 14 source, 7 test; chưa có CMSAlarmNext.Client | CmsAlarmNext.sln; dotnet sln list |
| SDK | Máy có 10.0.401, khớp global.json/latestPatch | dotnet --list-sdks; global.json |
| Build chung | x64, nullable, implicit usings, warnings as errors, AnalysisLevel 10.0; version 0.0.1 | Directory.Build.props |
| Package | Central Package Management | Directory.Packages.props |
| Server thực thi | WinExe net10.0-windows, UseWindowsForms; Application.Run(MainForm), khởi tạo catalog và DB/device services trong process | src/Server/CmsAlarmNext.Server/CmsAlarmNext.Server.csproj; Program.cs |
| REST/realtime | Không tìm thấy MapGet/MapPost/MapHub/AddSignalR/WebApplication/ControllerBase/Route attribute trong source C# ngoài bin/obj | Quét src và đọc Program.cs; không khẳng định runtime bên ngoài repo |
| Hook media | TcpListener loopback nhận hook VMS Core, không phải Client Gateway | src/Server/CmsAlarmNext.Server/Media/VmsCoreHookServer.cs |
| Client hiện tại | Desktop WPF + Presentation net10.0 + Sdk + Sdk.Fake; Presentation còn tham chiếu MapView thuần | src/Clients/*/*.csproj |
| Điều hướng hiện tại | MainViewModel.CurrentPage Login → Operator; chưa phải Hybrid workspace manager của V2 | Desktop.Presentation/MainViewModel.cs; Desktop/App.xaml.cs |
| Auth client | FakeAuthenticationService hoặc UnavailableAuthenticationService; session chỉ username/display name | Desktop/Services/AuthenticationServices.cs; Desktop.Presentation/IAuthenticationService.cs |
| Monitor | IMonitorFeed chỉ GetSnapshotAsync; UnsupportedMonitorFeed mặc định; endpoint và SignalR chỉ ghi “sau này” | Client.Sdk/IMonitorFeed.cs |
| Maps | IMapApi có DTO/lệnh giả và UnsupportedMapApi; chưa thấy adapter HTTP thật | Client.Sdk/IMapApi.cs |
| Health | SDK gọi health/live; không tìm thấy endpoint tương ứng ở Server hiện tại | Client.Sdk/ServerHealthClient.cs |
| Mock cũ | Có dữ liệu mẫu; App đăng ký tìm Nominatim, probe map server và URL tile localhost ngay cả nhánh fake | Desktop/App.xaml.cs, đoạn ConfigureServices |
| Mô hình thiết bị | DeviceSite; thiết bị mang địa chỉ; comment và kế hoạch đã bỏ Line | Server.Ui/Data/Devices.cs; docs/Lo-trinh-trien-khai.md G1-A2 |
| Quyền | Có permission nội bộ, chưa thấy contract cấp scope/session qua Client Gateway | Core/Directory/Model/Permissions.cs; Server/Identity/ServerConsoleAuthService.cs |
| Bộ vẽ map | net10.0 thuần, không package/framework UI/Core | src/Shared/CmsAlarmNext.MapView/CmsAlarmNext.MapView.csproj |
| Build script/tests kiến trúc chung | build.ps1 và tests/CmsAlarmNext.ArchitectureTests chưa tồn tại | Test-Path trả False |

CLAUDE.md mô tả đích ASP.NET Core/6 role/Windows Service; csproj và Program hiện tại mới là bằng chứng về bản đang có. Không coi API trong comment/kế hoạch là endpoint đã vận hành. Comment đầu Program về “chưa CSDL” cũng đã cũ so với phần thân có DatabaseStartup/EfStore: đọc đường chạy, không kết luận từ comment đơn lẻ.

## 3. Ràng buộc nghiệp vụ có thể mang sang V2
MonitorContracts.cs là hợp đồng TẠM: SiteKey.Local = Guid.Empty; Arm Unknown/Armed/Disarmed; Link Unknown/Online/Degraded/Offline; Kind Alarm/Fault; State New/Acknowledged/Closed; Priority 0–4, 4 cao nhất.
Snapshot không có danh mục tổ chức nhiều cấp, danh mục sensor đầy đủ, toàn bộ history hoặc aggregate thống kê. Không suy KPI sensor từ số device; không suy trend từ RecentEvents.

Server có auth/quyền/users, devices, rules, ARM, camera, map và settings nội bộ; đây không đồng nghĩa API cho client có sẵn. Bảng gaps chi tiết ở [API_GAP_ANALYSIS.md](API_GAP_ANALYSIS.md).

## 4. Tái sử dụng
- Dùng lại công nghệ/package version trong repo, quy tắc business đã xác minh và cách test WPF STA.
- Không tham chiếu Desktop/Presentation cũ; tránh kéo cấu hình, network và vòng đời cũ vào V2.
- Không dùng Sdk.Fake cũ làm MockWorld mới: thiếu dataset thống nhất phục vụ scope/stats/permissions và có đường bản đồ hướng nguồn ngoài ở composition root cũ.
- P1 không tham chiếu SDK tạm; dùng read-model nội bộ V2 với ngữ nghĩa tương thích. Khi có API thật, adapter trong Services ánh xạ DTO; không biến model UI thành API mới.
- MapView là ứng viên tái sử dụng ở pha Map, chỉ sau khảo sát và phiếu riêng; P1 không cần.
- Không tái sử dụng media DLL/spike đang có vấn đề lifecycle.

## 5. Việc đang dở cần tránh
PA3 chạm Desktop/Presentation cũ, resx, tests và tiến độ; MED-01a chạm lib/vxplayer, spikes, Directory.Packages.props. Có thay đổi chưa commit từ trước. P1 đề xuất không sửa các tệp này. CmsAlarmNext.sln chưa thấy thay đổi trong status lúc khảo sát; vẫn phải đọc lại trước thêm project.
Không đổi ZIP/bộ thiết kế đã đóng gói ở lần khảo sát này; các điều chỉnh chờ duyệt nằm trong kế hoạch mới.

## 6. Kiểm chứng
Đã chạy: git status/branch/rev-parse; dotnet --list-sdks; dotnet sln list; liệt kê project/instructions; đọc csproj/props và source liên quan; tìm host/API; kiểm tồn tại script/test.
Chưa chạy build/test/runtime, chưa kiểm kết nối mạng/DB/thiết bị; không có thay đổi code nên không cần rebuild cho đầu ra tài liệu. SDK có mặt không đồng nghĩa restore/build sẽ thành công.
