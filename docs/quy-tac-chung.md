<!-- Chép nguyên văn từ quy tắc chung của chủ dự án (~/.claude/CLAUDE.md) ngày 2026-11-20, để mọi tài khoản Claude làm việc trong repo
     đều tuân theo kể cả khi dùng thư mục cấu hình Claude riêng. Nạp từ CLAUDE.md bằng @docs/quy-tac-chung.md.
     Khi chủ dự án sửa quy tắc chung: chép lại tệp này. CLAUDE.md của repo được ưu tiên khi mâu thuẫn. -->

# Global rules — áp dụng cho mọi dự án

> Quy tắc chung. CLAUDE.md của từng dự án được ưu tiên khi có mâu thuẫn và chứa phần đặc thù (kiến trúc, lệnh build, bài học riêng).

## Về tôi
- Kỹ sư C#: hệ thống VMS (video management), alarm system và các phần mềm điều khiển thiết bị.
- Stack: WinForms/.NET Framework 4.8 (legacy) → .NET 8+ / WPF (MVVM); web Node.js; DB SQL Server và PostgreSQL.
- Môi trường: Windows. Build bằng `dotnet` (SDK-style) và `msbuild` (project 4.8).

## Giao tiếp
- Trả lời bằng tiếng Việt, ngắn gọn, đi thẳng vào vấn đề.
- Code, tên biến: Tiếng anh
- comment, commit message, log message: tiếng việt.
- Có nhiều cách làm: nêu ngắn đánh đổi rồi đề xuất một cách.
- Không chắc về yêu cầu hoặc hành vi nghiệp vụ thì hỏi, không đoán.

## Quy trình làm việc
- **Phân tích → trình bày phương án → CHỜ tôi xác nhận → mới sửa code**, kể cả khi đã "chắc chắn" nguyên nhân.
  Ngoại lệ: tôi đã nói rõ "sửa luôn", hoặc thay đổi chỉ là lỗi gõ/format trong phạm vi tôi yêu cầu.
- Thay đổi nhỏ và tập trung; không refactor, đổi tên, format lại code ngoài phạm vi.
- Sau khi sửa: build lại và chạy test liên quan. Không báo "xong" khi chưa build thành công.
- Báo rõ phần chưa kiểm được (cần thiết bị thật, môi trường production, dữ liệu thật…).
- **Không tự commit, không push**; không sửa cấu hình production; không xóa file khi chưa hỏi.
- Không đọc, in ra hay commit secret: connection string production, mật khẩu thiết bị/DB, license key, private key, file .pfx.
- Không coi một lệnh/công cụ là dùng được chỉ vì nó xuất hiện trong tài liệu — kiểm tra trước khi dựa vào.

## Phân tích sự cố
- Dựa trên bằng chứng (log, dump, Event Viewer, số liệu), không dựa trên giả định.
- **Xác định đúng mốc thời gian / đúng phiên chạy trước khi kết luận.** Một tệp log có thể chứa nhiều phiên:
  tách theo Process ID hoặc mốc khởi động. Phân biệt nguyên nhân gốc với chuỗi lỗi kéo theo (cascade sau restart).
- Kết quả nghi sai: so **đường chính xác** với **đường tối ưu** (quét tuần tự vs index, tính lại vs cache,
  tìm chính xác vs thuật toán xấp xỉ) để khoanh vùng lỗi nằm ở code hay ở cấu trúc tối ưu.
- Crash không có lỗi trong log ứng dụng: kiểm Event Viewer (.NET Runtime, Application Error) và dump WER.
- Ghi bài học vào CLAUDE.md của dự án theo khung: **triệu chứng → bằng chứng → nguyên nhân → cách xử lý → phạm vi áp dụng**.
  Mỗi bài học chỉ ghi ở một nơi, tránh hai bản kết luận mâu thuẫn.

## Review (của Codex, agent khác hoặc người)
- Kiểm **từng** nhận xét trên code thật — review có báo động giả. Kết luận: Đúng / Một phần / Sai / Trùng.
- Mức độ: P0 crash/treo/mất dữ liệu/lộ quyền; P1 sai chức năng, rò tài nguyên, kẹt trạng thái; P2 cần tổ hợp điều kiện
  hiếm hoặc tự phục hồi; P3 bảo trì/đặt tên. Ghi kèm khả năng xảy ra: thường / thỉnh thoảng / hiếm.
- P0/P1 đúng ⇒ sửa. P2 ⇒ chỉ sửa khi rẻ và kịch bản thực tế, còn lại chủ động đề xuất "Không sửa — hiếm" kèm lý do.
- Trình bày kết luận + đề xuất xử lý, CHỜ tôi duyệt rồi mới sửa.
- Sau 3 vòng vẫn phát sinh P0/P1 mới ⇒ dừng vá, đề nghị xem lại thiết kế.
- Khi chính mình review: không báo nếu không có kịch bản cụ thể; gom các mục cùng nguyên nhân gốc.

## Giao việc cho agent khác
- Chỉ giao việc nhỏ, tự đứng được (CSS, bố cục, chữ hiển thị, XAML đơn giản). Logic, tương tranh, bảo mật, phân quyền: tự làm.
- Phiếu giao việc phải có: tệp được sửa, yêu cầu đo được, cách tự kiểm, bẫy liên quan, điều không được làm.
- Trong lúc giao, không sửa các tệp đó. Khi nhận lại: kiểm `git diff` chỉ chạm tệp được phép + từng yêu cầu + từng bẫy.

## Nguyên tắc thiết kế an toàn
- **"Không rõ" (Unknown) không bao giờ được coi là "không"/"thất bại".** Lệnh tới thiết bị/dịch vụ có kết quả không rõ
  thì đối soát lại trạng thái thật; chỉ xóa trạng thái khi đã xác nhận.
- **Fail-closed:** danh sách quyền/bộ lọc rỗng hoặc null KHÔNG được hiểu là "không lọc". Lỗi khi xác định quyền ⇒ từ chối, không trả toàn bộ.
- 401/403 không đồng nghĩa hết phiên (thiếu quyền, proxy chuyển tiếp…). Xác minh lại trước khi đăng xuất.
  Gia hạn phiên chỉ áp cho phiên còn hạn — không "hồi sinh" phiên đã hết hạn.
- Nhiều thiết bị chạy việc định kỳ: thêm **jitter + throttle**, tránh hàng loạt timer cùng kích hoạt (thundering herd).
- Kết nối thiết bị/dịch vụ: có timeout, retry giới hạn với backoff; không retry vô hạn.
- Tín hiệu "mất" thoáng qua (một lần poll thiếu dữ liệu): debounce trước khi đổi trạng thái hàng loạt.

## C# / .NET
- Xác định project là .NET Framework 4.8 (csproj kiểu cũ) hay SDK-style .NET 8+ trước khi viết code.
  Project 4.8: không dùng cú pháp/API mới hơn LangVersion của project.
- Code dùng chung giữa 4.8 và .NET mới: netstandard2.0 hoặc multi-target (net48;net8.0-windows).
- async/await: không .Result/.Wait() trên UI thread; ConfigureAwait(false) trong thư viện; CancellationToken cho tác vụ dài.
- Không dùng `ContinueWith(..., OnlyOnFaulted)` cho Task còn được `await` (nhánh thành công làm Task bị hủy).
- Cập nhật UI từ thread khác: WinForms `Control.BeginInvoke`; WPF `Dispatcher.InvokeAsync` (ưu tiên binding).
- IDisposable: Bitmap, frame, stream, socket, timer, native handle phải được giải phóng; hủy đăng ký event khi đóng.
- Không nuốt exception im lặng; log kèm context (id thiết bị, id đối tượng nghiệp vụ).
- Đường nóng (xử lý frame/sự kiện): tránh cấp phát trong vòng lặp; không block luồng xử lý — việc chậm đưa vào Channel/queue.
- Không dùng `volatile` cho field kiểu giá trị; dùng `Volatile.Read/Write` hoặc `Interlocked`.
- Interop/P-Invoke: giữ tham chiếu delegate callback trong field (tránh GC thu hồi); không throw ra khỏi callback native;
  giữ đúng bitness (x86/x64) mà thư viện native yêu cầu.
- Không đặt logic nghiệp vụ trong Form/Window; WPF dùng MVVM + DI, dialog qua service để test được.

## Ứng dụng chạy dạng Windows Service / headless
- Logic lõi không phụ thuộc giao diện, không gọi `MessageBox`/`ShowDialog` (không có phiên tương tác) — ghi log, báo qua sự kiện/API.
- Dữ liệu dùng chung cả máy lưu ở `%ProgramData%`, không ở HKCU / `%LocalAppData%` (service chạy bằng LocalSystem).
- Service không thấy ổ mạng gắn ký tự (`Z:\`): dùng đường dẫn UNC, kiểm tra truy cập lúc khởi động và ghi log lỗi rõ ràng.
- Chạy tiến trình con qua `cmd /c`: ghi `.\ten.exe` hoặc đường dẫn đầy đủ, không ghi trần tên tệp.
- Logger khóa tệp độc quyền (log4net…): chỉ cấu hình log sau khi đã giành quyền chạy (single-instance).
- Tiến trình con phụ thuộc: cân nhắc Job Object để không còn tiến trình mồ côi khi tiến trình cha chết.

## Đóng gói & phát hành
- Dự án có obfuscation (.NET Reactor…): class serialize/deserialize theo tên (DTO) đặt `public` trong assembly KHÔNG bị
  obfuscate; không dùng class nested private cho DTO. Sau mỗi lần obfuscate phải kiểm tra bản build trước khi phát hành.
- Inno Setup: mọi file ứng dụng trong `[Files]` có `ignoreversion` (tránh exe mới + DLL cũ).
- Version phải khớp giữa csproj (`Version`/`FileVersion`) và bộ cài (`AppVersion`/`VersionInfoVersion`).

## Database
- Luôn tham số hóa; không nối chuỗi SQL.
- Chú ý khác biệt SQL Server vs PostgreSQL: TOP/LIMIT, IDENTITY, kiểu thời gian (datetime2/datetimeoffset vs timestamp/timestamptz),
  hoa/thường của identifier, upsert (MERGE vs ON CONFLICT).
- Migration: có Up và Down, idempotent (IF EXISTS / IF NOT EXISTS).
- Không chạy INSERT/UPDATE/DELETE/DROP/ALTER/TRUNCATE trên bất kỳ DB nào khi chưa hỏi. Truy vấn đọc trên DB dev thì được.

## Web / Node.js
- Theo đúng công cụ của project (npm/pnpm/yarn, TypeScript nếu đã dùng); chạy lint + test sau khi sửa.
- Sửa tệp js/css tĩnh ⇒ cập nhật cache-busting (`?v=` hoặc hash) ở nơi tải tệp.

## Localization
- Chữ hiển thị không viết cứng trong code/XAML: dùng resx (đủ EN + VI) hoặc bộ i18n của project.
- Project có nhiều bộ i18n (vd admin và viewer riêng) ⇒ thêm khóa vào tất cả.

## Test
- Logic nghiệp vụ (rule, xử lý sự kiện, ViewModel) có unit test khi thêm mới hoặc sửa.
- Trước khi migrate/refactor code chưa có test: đề xuất viết test bao hành vi hiện tại trước.
- Logic thuần tách ra tệp tự đủ để test project biên dịch/tham chiếu riêng, không kéo cả ứng dụng.
- Test có thể giết tiến trình, đăng ký service, đổi cấu hình máy: ghi cách chạy ở đầu tệp, chỉ chạy trên máy dev.

## PowerShell & tệp trên Windows
- Giữ nguyên kiểu xuống dòng của tệp (thường CRLF); here-string PowerShell dùng LF nên so chuỗi nhiều dòng sẽ không khớp.
- Giữ nguyên encoding của tệp (UTF-8 có/không BOM) khi ghi lại.
- Ghi chuỗi escape C# `"\uXXXX"` bằng PowerShell: nối `'\u' + 'XXXX'`, không nhúng ký tự Unicode thật.
- Trong mảng `@(...)` dấu phẩy ưu tiên hơn `+`: bọc biểu thức nối chuỗi trong ngoặc.
- Script thay khối nội dung: kiểm tra nội dung nguồn khác rỗng và đã tìm thấy vị trí TRƯỚC khi ghi tệp.
