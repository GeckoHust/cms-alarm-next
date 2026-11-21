# ADR 0005 — Client chính WPF

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Phòng trực cần âm thanh báo động, đa màn hình, phát video độ trễ thấp; bản cũ đã phát video bằng mpv / VMS Core.

## Quyết định

Client trực ban + cấu hình viết bằng WPF .NET 10, MVVM (CommunityToolkit.Mvvm) + DI. ViewModel nằm trong `Desktop.Presentation` không tham chiếu WPF để unit test. Client chỉ đi qua REST + SignalR, không chạm CSDL.

## Hệ quả

Không phụ thuộc phát video trên trình duyệt cho phòng trực. Có bộ cài Desktop riêng.

## Tham chiếu

docs/lich-su/Tu-van-CMS-Next-kien-truc.md quyết định 8
