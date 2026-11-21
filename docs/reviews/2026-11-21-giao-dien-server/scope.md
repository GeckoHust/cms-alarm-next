# Giao diện Server (bản mẫu, dữ liệu mẫu) — review kế hoạch

## Vòng 1

- **Mốc kế hoạch:** `main` HEAD `af081b4` (repo chỉ có tài liệu, **chưa có code**). Tệp review **chưa commit**:
  `docs/Ke-hoach-giao-dien-server.md` (mới, bản có mục 6 ARM / DISARM và mục 7 Bản đồ). Thư mục
  `docs/reviews/2026-11-21-ke-hoach-truoc-trien-khai/` là review khác, không thuộc phạm vi.
- **Phạm vi:** chỉ kế hoạch `docs/Ke-hoach-giao-dien-server.md` — bản mẫu giao diện WinForms của Server theo kiểu VMS.Server:
  - cấu trúc project (Ui tách khỏi exe, bộ vẽ bản đồ dùng chung), dữ liệu mẫu, ranh giới Ui ↔ nghiệp vụ (mục 3);
  - bố cục MainForm, menu 10 mục, phân chia Server / WPF / bỏ (mục 4);
  - trang Thiết bị: **bỏ Line**, danh sách phẳng, thêm / nhân bản / hàng loạt, nhập / xuất Excel có xem trước, xoá mềm, tab Kênh (mục 5);
  - ARM / DISARM trên giao diện Server (mục 6); bản đồ xem / sửa, dữ liệu bản đồ, bộ vẽ dùng chung WinForms + WPF, spike (mục 7);
  - ảnh hưởng tài liệu, các đợt GD-01…05, kiểm tra, rủi ro, câu hỏi mở Q-UI1…11 (mục 8–13).
- **Quyết định chủ dự án đã chốt (không cần bàn lại, chỉ báo nếu gây lỗi cụ thể):** bản mẫu dữ liệu mẫu trước, chưa host / service / CSDL;
  ReaLTaiizor giống VMS; đăng nhập như VMS (xem tự do, ghi cần đăng nhập); bỏ Line, không thêm thiết bị qua cây; bản đồ đầy đủ ở cả
  giao diện Server và WPF; ARM / DISARM được trên giao diện Server; bỏ thẻ và đầu đọc thẻ; khách hàng / địa điểm / khu vực / vùng là tab trong Hệ thống; bỏ Tích hợp (MQTT ngoài, BDTT, REST cũ, Bảng LED); bổ sung loại vùng, ARM toàn phần / chu vi, thường / cưỡng bức,
  bỏ qua có thời hạn, sự cố, giờ đóng / mở, chế độ thử, đa giác khu vực (đối chiếu các hãng); Claude không commit.
- **Tiêu chí nghiệm thu của kế hoạch:** mục 1 kế hoạch — F5 xem đủ màn hình với dữ liệu mẫu, đổi VI/EN, đăng nhập như VMS, ARM / DISARM
  và bản đồ chạy với dữ liệu mẫu; form không chứa luật nghiệp vụ, thay nguồn mẫu bằng UseCase không phải vẽ lại; bản mẫu không mở kết nối
  ra ngoài, không ghi `%ProgramData%`; build + test xanh.
- **Điểm cần soi:**
  1. An toàn bản mẫu: bộ xác thực mẫu / nguồn mẫu có đường nào lọt vào bản phát hành; nhãn "Dữ liệu mẫu" có đủ để không nhầm với hệ thống thật;
     nút "Kiểm tra kết nối" / "Điều khiển DO" / "Gửi thử" / ARM / DISARM chắc chắn không chạm thiết bị / dịch vụ thật.
  2. Đăng nhập trên giao diện Server: fail-closed, thoát Server cần đăng nhập, tự đăng xuất (`GetLastInputInfo`), khoảng trống so với quyền
     kiểm trong UseCase về sau.
  3. ARM / DISARM, vùng, khu vực (mục 6): loại vùng, ARM toàn phần / chu vi, thường / cưỡng bức, bỏ qua có thời hạn, tách sự cố,
     giờ đóng / mở, chế độ thử; luật theo khu vực, DISARM mọi nguồn cùng một xử lý, nhật ký, trạng thái "Không rõ",
     tương tác với lịch (Q-UI9) và trễ vào / ra (Q-UI10); kịch bản hai nơi (Server console + WPF) thao tác cùng khu vực cùng lúc.
  4. Ranh giới Ui ↔ nghiệp vụ: interface `I…Source` / `I…Catalog` / `IArmingService` có đủ để thay bằng UseCase dùng chung với API/WPF không;
     luật nào đang có nguy cơ nằm ở form.
  5. Bỏ Line: ảnh hưởng hợp đồng Device Gateway (ADR 0007, `ConnectionDefinition` / `NodeDefinition`), thiết bị RS-485 chung cổng COM,
     chuyển dữ liệu từ CMS cũ (`tblLine` + `tblDevice`), giới hạn số kết nối của ADAM.
  6. Nhập Excel: áp dụng nguyên khối, xem trước, khoá khớp theo mã thiết bị, tương tác với xoá mềm (mã của thiết bị đã xoá), tệp lớn, CSV / mã hoá.
  7. Bản đồ (mục 7): đủ tính năng so với CMS cũ (`MapControl`, `MapControl.Fence`, `GoogleMapProperty`); xoá đối tượng đang có biểu tượng;
     bản đồ ngoài trời (giấy phép, offline); phương án bộ vẽ dùng chung + tiêu chí spike có đủ để chọn; lưu ảnh nền.
  8. Menu: chức năng CMS cũ bị sót hoặc đặt sai chỗ (Server vs WPF); mục bị "bỏ" có thật đã có thay thế.
  9. Kỹ thuật: ReaLTaiizor + `TreatWarningsAsErrors` + `AnalysisLevel 10.0`, DPI, designer với `MaterialForm` trong thư viện, test WinForms trên STA,
     lưới nghìn dòng, bản đồ nghìn biểu tượng.
  10. Các đợt có tự kiểm đo được, thứ tự hợp lý; khối lượng tăng (rủi ro mục 11) có được phản ánh.
- **Không báo lại** các mục tài liệu cũ chưa khớp đã ghi ở `docs/reviews/2026-11-21-ke-hoach-truoc-trien-khai/claude-review-v1.md`
  (R1–R5, M1–M6, S1–S5) nếu không có bằng chứng mới; mục 8 kế hoạch đã ghi phần tài liệu phải sửa.
- **Kiểm chứng đã có / môi trường an toàn:**
  - Claude đã đọc (chỉ đọc): `D:\My Projects\VMSPro\VMSServer` (`MainForm`, `VmsForm`, `InactivityMonitor`, `AdminAuthHelper`,
    `ServerTranslationSource`, `frmDanhSachCamera`, `CameraExcelHelper`, `frmIoDevice*`) và `D:\My Projects\Github\cms_alarm_x64\CMS`
    (`He thong/CMS_MainForm.cs` sidebar, `frmSystemConfiguration`, `frmOption`, `Device Properties/*` gồm `MapControl*`, `GoogleMapProperty`,
    `Du Lieu/*`, `Bao Cao/*`, `Enums.cs`, `HDSD_CMS_Alarm.html`); kịch bản ARM / DISARM và hàng rào trong `docs/Kich-ban-nghiep-vu-ban-cu.md`
    (mục C, H). Codex đọc được thì đối chiếu trực tiếp, chỉ đọc.
  - Phác thảo MainForm đã gửi chủ dự án (mục 4.1 kế hoạch). Chưa có code, chưa build, chưa test, chưa chạy spike bộ vẽ bản đồ.
  - Review kế hoạch: không chạy app, không kết nối thiết bị / CSDL / máy chủ bản đồ.
