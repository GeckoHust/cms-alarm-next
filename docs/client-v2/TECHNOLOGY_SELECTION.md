# Lựa chọn kỹ thuật — đề xuất chờ duyệt
Ngày 2026-12-10. Căn cứ repo: ADR 0005, project Desktop hiện tại và Directory.Packages.props.

## Phương án
| Cách | Lợi ích | Đánh đổi |
|---|---|---|
| Sửa/đổi vỏ Desktop cũ | Ít khung mới | Không đúng yêu cầu project mới; va chạm PA3 và vòng đời cũ |
| WPF mới dùng WPF-UI làm nền shell | Có Fluent controls đã ghim trong repo | Cần điều hòa theme/resource của thư viện với Hybrid tokens |
| **WPF native mới + MVVM + DI** | Chủ động Hybrid/theme, ít phụ thuộc; tách sạch code cũ | Phải tự tạo style/control dùng chung |

Đề xuất phương án ba. Không cần đánh giá đổi sang WinForms/WinUI trong đợt này: yêu cầu và ADR đều hướng WPF. Đây là lựa chọn theo repo hiện tại, không tuyên bố thư viện/framework nào mới nhất.

## Project và phụ thuộc
- CMSAlarmNext.Client: WinExe net10.0-windows, WPF, x64 theo props; composition root, View, control, resource, adapter dispatcher/window/dialog.
- CMSAlarmNext.Client.Presentation: net10.0, MVVM, read-model, interface, session/state/navigation; không WPF/Services/SDK/Server.
- CMSAlarmNext.Client.Services: net10.0, phụ thuộc Presentation; MockWorld, mock query/auth/health, preference/log adapter cần thiết. Chưa có HTTP/SignalR implementation.
- Ba project test tương ứng; Ui.Tests net10.0-windows/WPF STA, hai test còn lại thuần.
- UI → Presentation và Services; Services → Presentation; không chiều ngược. P1 không tham chiếu SDK cũ/MapView/driver/Server.

Không tách thêm project Contracts trong P1 để tránh phân mảnh; Contracts nằm trong Presentation đúng bộ bàn giao. Chỉ tách nếu có nhu cầu adapter độc lập rõ ràng sau này.

## Package được dùng từ version đã khai báo
| Package | Version hiện có | Mục đích |
|---|---|---|
| CommunityToolkit.Mvvm | 8.4.2 | Presentation |
| Microsoft.Extensions.Hosting | 10.0.14 | Composition root/DI |
| Microsoft.Extensions.Logging.Abstractions | 10.0.14 | Log abstraction khi cần |
| Microsoft.NET.Test.Sdk | 17.14.1 | Test |
| xunit | 2.9.3 | Test |
| xunit.runner.visualstudio | 3.1.4 | Test runner |
| Microsoft.Extensions.TimeProvider.Testing | 10.11.0 | Clock giả cho test |

Không thêm/nâng version ở Directory.Packages.props. Không WPF-UI, GMap, chart package, player native hoặc thư viện trả phí trong P1. Biểu đồ đơn giản bằng WPF geometry, tính layout ở phần thuần; map/camera bằng panel minh họa rõ nhãn, không network.

## Theme, locale và cấu hình
Dark/Light bằng ResourceDictionary + DynamicResource. VI/EN bằng resx riêng V2, NeutralLanguage vi, en-US satellite. Chuỗi riêng màn V2 không chép sang client cũ/web/mobile; không sửa khóa chung đa sản phẩm.
Development/harness ghi preference/log vào .run/client-v2/; đường phát hành dự kiến LocalAppData/CMSAlarmNext/ClientV2, không dùng desktop.json cũ. Chỉ lưu username/demo profile/theme/locale/layout, không mật khẩu/token.
P1 chỉ có backend Mock; nhãn DEMO cố định. Không cung cấp nút Real giả, không gọi health/live khi kiểm tra kết nối trong Mock.
