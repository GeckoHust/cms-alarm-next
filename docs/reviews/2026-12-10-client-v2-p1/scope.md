# Review V2-01 — bốn màn Client mới
## Vòng 1 — chờ Claude review
- Người triển khai/tự kiểm: Codex; reviewer độc lập dự kiến: Claude theo D5 đã duyệt.
- Mốc: main, HEAD 48bffb46636fa4e3a32a443f7fcfe831e6508579 + working tree V2 chưa commit.
- Căn cứ: docs/tasks/2026-12-10-client-v2-p1.md, docs/Ke-hoach-client-v2.md, ClientV2_Design.
- Phạm vi: 3 project src/Clients/CMSAlarmNext.Client{,.Presentation,.Services}; 3 test tương ứng; CmsAlarmNext.sln thêm entry; docs/client-v2/TEST_REPORT.md, IMPLEMENTATION_STATUS.md; ảnh docs/ui-preview/client-v2/p1.
- Không lẫn diff Desktop cũ/PA3, Directory.Packages.props/MED-01a hay các thay đổi có sẵn khác.

## Tiêu chí và điểm cần soi
- Mock-only không network/DB/device; không references Server/old Desktop.
- Permission/scope fail-closed, Guid.Empty local site, 3 state/P4 highest, unique count, current snapshot khác stats time range.
- Cancellation/generation, logout/dispose, duplicate workspace, preferences theo tài khoản.
- Theme/locale và template/binding WPF, ảnh đúng dữ liệu mô phỏng, module ngoài P1 không giả có chức năng.
- Ranh giới code/tài liệu theo phiếu và không tự đánh UI Approved.
- NuGet/global props không đổi; solution chỉ thêm sáu project.

## Kiểm chứng sẵn có
Build 0 warning/error; Presentation 16/16, Services 10/10, UI harness 1/1. 16 preview chính + 3 layout. Chi tiết TEST_REPORT.
Không có kết quả review độc lập; không dùng tự kiểm của Codex thay review Claude. UI/DPI/multi-monitor thực chờ chủ dự án.

## Bổ sung phạm vi đã được chủ dự án duyệt — 2026-12-11
Hai màn Camera/Xem camera Mock, bố cục 1/4/9/16; xem phiếu docs/tasks/2026-12-11-client-v2-camera-mock.md. Review thêm fail-closed quyền trạm/module, tìm/lọc, gán/xóa/lifecycle/language và bố cục. Build 0 warning/error, 33 test pass; UI chưa duyệt, chưa review độc lập.

## Bổ sung đã duyệt: viewer theo CMS Alarm x64 — 2026-12-11
Xem docs/tasks/2026-12-11-client-v2-camera-x64-ui.md. Kiểm thêm tree/drag adapters, zoom giữ lưới, fullscreen/restoration, lưu JSON theo tài khoản, lỗi ghi và lọc quyền camera khi mở bố cục. Tự kiểm 38 test pass; thao tác desktop thật và review độc lập còn pending.
