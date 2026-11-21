# ADR 0002 — Server kết nối trực tiếp thiết bị

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Các bộ ADAM nối mạng TCP; chủ dự án không dùng thiết bị/máy trung gian.

## Quyết định

Vai trò Device Gateway (code trong Server) mở kết nối Modbus TCP tới từng bộ ADAM. Không có Edge chạy tách, không MQTT nội bộ, không outbox tại hiện trường. Device Gateway không biết nghiệp vụ, không đọc CSDL.

## Hệ quả

Server dừng / mất mạng tới ADAM = không đọc được trong khoảng đó (có sự kiện mất kết nối). Xung ngắn có thể lọt giữa 2 lần đọc — cần kiểm chế độ chốt (latch) của ADAM-6060. Mỗi bộ ADAM chỉ một phần mềm đọc.

## Tham chiếu

docs/Cau-truc-Server-chi-tiet.md mục 4.1
