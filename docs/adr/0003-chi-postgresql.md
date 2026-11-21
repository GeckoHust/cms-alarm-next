# ADR 0003 — Chỉ PostgreSQL

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (chủ dự án)

## Bối cảnh

Bản cũ hỗ trợ SQL Server + Access + PostgreSQL qua một lớp nối chuỗi SQL và bộ dịch T-SQL.

## Quyết định

Bản mới chỉ dùng PostgreSQL: `bigint identity`, `timestamptz`, `jsonb`, bảng sự kiện partition theo tháng. Bộ cài tự cài PostgreSQL khi máy chưa có (chỉ nghe localhost); khách muốn dùng bản sẵn có vẫn chọn được.

## Hệ quả

Không còn lớp đa CSDL. Ngoại lệ: Migrator đọc CSDL cũ (SQL Server hoặc PostgreSQL).

## Tham chiếu

docs/lich-su/Tu-van-CMS-Next-kien-truc.md quyết định 7, 11
