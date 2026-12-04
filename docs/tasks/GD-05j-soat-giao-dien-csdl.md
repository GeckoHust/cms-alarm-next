# GD-05j — Soát giao diện khi chạy với CSDL thật (cmsnext_local) — 2026-12-04

Trạng thái: Chờ kiểm tra — chủ dự án yêu cầu "review lại giao diện" rồi "Sửa hết, làm luôn" (2026-12-04); Claude làm xong cùng ngày; commit `5f79d77`
Loại: Giao diện + nguồn trạng thái
Người triển khai: Claude
Người kiểm tra: Codex

## Phát hiện (ảnh Bảng điều khiển trên CSDL cmsnext_local, Device Gateway tắt) và cách sửa
| # | Vấn đề | Mức | Sửa |
|---|---|---|---|
| 1 | Số mẫu hiện như thật ở chế độ CSDL: "2 sự cố chưa xác nhận", host `http://0.0.0.0:5080`, máy trạm 2 / web 1, dịch vụ "chạy", CPU / RAM trôi ngẫu nhiên, IP viết cứng | P1 | `DemoServerStatusSource(sample: false)` khi có CSDL: CPU / RAM / IP / tên máy đọc thật (`SystemMetrics` — GetSystemTimes, GlobalMemoryStatusEx); sự cố, máy trạm ⇒ null ("—"); dịch vụ chưa có nguồn ⇒ chưa rõ; Client Gateway / Device Gateway không chạy ⇒ Tắt; thanh dưới bỏ địa chỉ host khi chưa có |
| 2 | Nhãn "Dữ liệu mẫu · Thiết bị, camera: CS…" khi đọc CSDL thật | P2 | Nhãn "CSDL &lt;tên&gt;" |
| 3 | Ô số "0 / 116", "mất kết nối 0" mà danh sách (116) — không có ô chưa rõ, không báo Device Gateway tắt | P2 | Ô "Thiết bị chưa rõ"; dòng báo "Device Gateway đang tắt — trạng thái thiết bị chưa rõ" (theo vai trò Device Gateway = Tắt) |
| 4 | 116 thiết bị "Chưa rõ" che thiết bị mất kết nối | P2 | Mặc định chỉ thiết bị mất kết nối; ô tích "Hiện cả chưa rõ (n)" |
| 5 | Hai danh sách cao cố định 300 px, nửa dưới trống; lối tắt cuối trang | P3 | Danh sách giãn hết trang; lối tắt lên dưới tiêu đề, kèm số (bản đồ, thiết bị, camera, luật) thay hai ô Bản đồ / Luật |
| 6 | Danh sách trống không có chữ | P3 | "Không có đầu vào nào đang báo." / "Không có thiết bị mất kết nối…" |
| 7 | Dòng mô tả lệch trái so với tên | P3 | Cùng lề với hàng tiêu đề |
| + | Nút ARM tô nút chính, khi bị tắt trông như đang mời bấm | P3 | Nút thường |

## Tệp đã sửa
- `Server.Ui/Data/ServerStatus.cs` (`ResourceUsage` CPU / RAM nullable; `Clients`, `Troubles` nullable), `Server/Demo/DemoServerStatusSource.cs`, `Server/Demo/SystemMetrics.cs` (mới),
  `Server/Demo/DemoEnvironment.cs` (`sample: deviceStore is null`), `Server.Ui/Shell/MainForm.cs`, `Server.Ui/Pages/OverviewPage.cs`, `Server.Ui/Pages/SiteDashboardPage.cs`,
  resx VI / EN (+8 khoá, bỏ 4 khoá không dùng).
- Test: `DemoTests.cs` (+1: chế độ CSDL không số mẫu, số máy thật), `SiteDashboardTests.cs` (danh sách mặc định / hiện cả chưa rõ, ô chưa rõ, số trên lối tắt, dòng báo Gateway tắt).

## Kết quả
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 695).
- Chạy thật với `cmsnext_local --no-device-gateway`, chụp cửa sổ (PrintWindow): Tổng quan — nhãn "CSDL cmsnext_local", không còn sự cố mẫu, máy trạm "—", dịch vụ không rõ / tắt;
  Bảng điều khiển — dòng báo Gateway tắt, ô chưa rõ 116, danh sách trống có chữ hướng dẫn, lối tắt có số.
- Chưa kiểm: Gateway bật với thiết bị thật (không chạy — không để hai phần mềm cùng nối ADAM).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
