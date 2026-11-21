# ADR 0006 — Web Node.js (Fastify BFF + React/Vite), app Flutter, chung repo

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Cần xem từ xa / quản trị nhẹ trên web và app cho khách hàng.

## Quyết định

`web/`: Fastify làm BFF (giữ token Server, trình duyệt chỉ có cookie httpOnly) + giao diện React/Vite; là thành phần tuỳ chọn khi cài. `mobile/`: Flutter, báo động qua push (FCM/APNs). Cả hai chung repo, cùng version; client sinh từ OpenAPI của Server.

## Hệ quả

4 công nghệ trong một repo; web/app làm sau khi Server + WPF thay được bản cũ. SignalR cho Dart chỉ có thư viện cộng đồng.

## Tham chiếu

docs/Cau-truc-du-an-cms-alarm-next.md
