# Review chéo Claude ↔ Codex — CMS Alarm Next

Claude lập kế hoạch/viết code → Codex review → Claude xác minh từng mục → chủ dự án duyệt cách xử lý → Claude sửa và tự kiểm → Codex xác nhận.

## Cách dùng

Tạo `docs/reviews/YYYY-MM-DD-chu-de/` gồm `scope.md` và `ledger.md` trước khi review. Trong Codex gửi:

> Review vòng N theo AGENTS.md, thư mục docs/reviews/<chu-de>. Không sửa mã nguồn hoặc kế hoạch.

Sau đó gửi Claude:

> Xem codex-vN.md trong docs/reviews/<chu-de>, xác minh từng mục và đề xuất xử lý trong ledger.md. Chờ tôi duyệt trước khi sửa.

Quy trình này chạy qua hai cửa sổ chat, chưa phụ thuộc script tự gọi CLI. Không tự chuyển sang công cụ khác nếu hết hạn mức; báo chủ dự án để quyết định chờ hoặc thay đổi cách review.

## Tệp và mẫu

- `scope.md`: Claude ghi phạm vi, mốc commit/HEAD + trạng thái chưa commit, kế hoạch, tệp chính, điểm cần kiểm, tiêu chí nghiệm thu và kiểm chứng đã có.
- `codex-vN.md`: Codex ghi kết quả từng vòng.
- `ledger.md`: Claude ghi xác minh và cách xử lý được chủ dự án duyệt.
- `test-*`: test tái hiện nếu cần, chỉ trong thư mục review; không sửa cấu hình app để chạy test.

Mẫu scope:

```markdown
# [Chủ đề]
## Vòng 1
- Mốc code/kế hoạch:
- Phạm vi và tệp chính:
- Tiêu chí nghiệm thu:
- Điểm cần soi:
- Kiểm chứng đã có / môi trường chạy an toàn:
## Vòng 2
- Mốc mới và các mục đã sửa:
- Phạm vi xác nhận, ảnh hưởng liên quan:
```

Mẫu báo cáo:

```markdown
# Review vòng N — [Chủ đề] — [Ngày]
Phạm vi và mốc đã xem:
Kết luận: số P0/P1 mới, đủ điều kiện dừng hay chưa.
Xác nhận các mục vòng trước:
### CN.1 [P1] [Tiêu đề]
- Vị trí: tệp/dòng hoặc mục kế hoạch.
- Kịch bản: điều kiện → thao tác → hậu quả.
- Bằng chứng:
- Khả năng xảy ra: thường / thỉnh thoảng / hiếm và lý do.
- Đề xuất:
- Bằng chứng mới nếu nêu lại mục cũ:
## Kiểm chứng đã chạy / chưa kiểm
## Câu hỏi
```

Mã thật dùng `C1.1`, `C2.1`...; mỗi mã duy nhất trong đợt. Mục Claude tự rà dùng `S1.1`... và ghi rõ người review.

Mẫu ledger:

```markdown
| Mã | Mức | Tóm tắt | Kết luận | Xử lý | Bằng chứng/lý do | Chủ dự án duyệt |
|---|---|---|---|---|---|---|
```

Kết luận: Đúng / Một phần / Sai / Trùng mã khác. Xử lý: Sửa / Không sửa — hiếm / Để sau / Chờ quyết định.

## Luật và điều kiện dừng

- Đọc ledger trước. Không lặp lại mục Sai/Không sửa/Để sau nếu thiếu bằng chứng mới.
- Chỉ báo lỗi có kịch bản cụ thể; gom biểu hiện cùng nguyên nhân. Nghi vấn chưa chứng minh ghi Câu hỏi.
- Vòng sau tập trung phần vừa sửa và ảnh hưởng trực tiếp, không mở lại toàn bộ nếu scope không yêu cầu.
- P0: crash/treo, mất dữ liệu/sự kiện báo động, lộ quyền nghiêm trọng trong vận hành bình thường. P1: sai chức năng đáng kể, rò tài nguyên hoặc kẹt trạng thái ở kịch bản thực tế. P2: hậu quả nhỏ hoặc tổ hợp điều kiện hiếm. P3: bảo trì/log/đặt tên. Với kế hoạch, đánh giá hậu quả nếu triển khai như mô tả.
- P0/P1 đúng phải sửa; P2 chỉ sửa khi chi phí hợp lý và kịch bản thực tế, còn lại ghi quyết định và lý do; P3 ghi nhận.
- Dừng khi không còn P0/P1 đúng chưa sửa và vòng mới nhất không có P0/P1 mới. Sau 3 vòng vẫn phát sinh P0/P1 mới thì xem lại thiết kế.
- Không sửa code/kế hoạch, không commit/push khi review. Không chạy thử trên DB/thiết bị thật nếu chưa được phép.

## Điểm cần soi của CMS Alarm Next theo phạm vi thay đổi

- Quy tắc phụ thuộc giữa vai trò/project (CLAUDE.md, ArchitectureTests); vai trò không đọc bảng của vai trò khác.
- Không mất sự kiện báo động: hàng đợi có giới hạn, xử lý tuần tự theo site, outbox có retry; lệnh thiết bị "Không rõ" phải đối soát.
- Device Gateway: kết nối lại có backoff + jitter, không block luồng driver, giải phóng kết nối khi dừng; không để hai phần mềm cùng đọc một ADAM.
- Phân quyền fail-closed; client chỉ qua API, không chạm CSDL.
- Song ngữ VI/EN đủ 3 bộ (resx, web JSON, Flutter ARB); xuống dòng/encoding theo CLAUDE.md.
