# ADR 0001 — Một Server, 6 vai trò trong một tiến trình

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Cần dễ cài, dễ bảo trì, chạy độc lập trên một máy nhỏ; các hãng (Genetec, Milestone, Bosch BIS) chia chức năng theo vai trò, hệ nhỏ gộp vai trò trên một máy.

## Quyết định

Một Windows Service `CmsAlarmNext.Server` gồm 6 vai trò: [1] Directory, [2] Device Gateway, [3] Event & Alarm, [4] Notification & Integration, [5] Media, [6] Client Gateway. Vai trò tuỳ chọn ([4], [5]) tắt được bằng cấu hình `Roles:{Key}=false`; vai trò lõi luôn bật. Vai trò chỉ gọi nhau qua interface trong `Core/Ports` hoặc hàng đợi.

## Hệ quả

Một bộ cài, không broker/cache ngoài. Không có failover tự động ở bản 1.0. Tách vai trò sang máy khác về sau chỉ thay phần cài đặt interface.

## Tham chiếu

docs/Cau-truc-Server-chi-tiet.md, docs/Tu-van-cau-truc-Server-doi-chieu-hang.md
