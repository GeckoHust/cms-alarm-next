# ADR 0004 — 3 project Server, vai trò là thư mục

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Cân nhắc 4 lớp (Domain/Application/Infrastructure/Server) và 3 lớp.

## Quyết định

`Core` (Model + UseCases + Ports theo vai trò, logic thuần), `Infrastructure`, `Server`. Thuần khiết của `Model` được ArchitectureTests kiểm. CRUD cấu hình đơn giản không bắt buộc command/handler.

## Hệ quả

Ít project, sửa một tính năng chạm ít chỗ hơn. Nếu cần dùng lại luật ở nơi khác, tách `Model/` thành project `Domain` (chi phí thấp).

## Tham chiếu

trao đổi 2026-11-20; docs/Review-ke-hoach-cms-alarm-next.md Q2
