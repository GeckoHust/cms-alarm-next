# Review kế hoạch trước khi triển khai lại — Claude, vòng 1 — 2026-11-21

- Mốc: repo mới `main` `af081b4` (chỉ tài liệu). Phạm vi: toàn bộ `docs/` + `CLAUDE.md` + `AGENTS.md`. Không sửa tài liệu nào — chỉ báo cáo.
- Mức (theo `quy-tac-chung.md`, áp cho kế hoạch): **P1** = làm theo đúng tài liệu sẽ làm sai / trái quyết định đã chốt; **P2** = nên sửa trước
  khi làm phần liên quan; **P3** = rõ ràng / bảo trì. Bằng chứng ghi `tệp:dòng`.
- Bản lưu repo cũ (code + lịch sử): `D:\My Projects\Github\cms-alarm-next.bak-20261121`.

## 1. Tài liệu còn mô tả repo cũ — người / agent mới đọc sẽ làm sai

| Mã | Mức | Vấn đề | Bằng chứng | Đề xuất |
|---|---|---|---|---|
| R1 | P1 | Quy tắc commit chỉ cho `lane/a` / `lane/b`; repo mới chỉ có `main` → mọi phiên Claude sẽ từ chối commit. Anh định chia việc theo **từng tài khoản tự làm phần riêng** — mô hình 2 luồng / 2 worktree / gộp do chủ dự án không còn đúng | `CLAUDE.md:49`, `:133`; `Lo-trinh-trien-khai.md:35-48`, `:153-154` (D2, D3) | Viết lại mục "Commit" + "Hai luồng" theo cách chia mới (nhánh theo phiếu hay theo tài khoản, ai gộp, tệp dùng chung) trước phiếu đầu tiên |
| R2 | P1 | Lộ trình ghi GĐ0 "✅ Đã dựng", G0-R1 xong, các phiếu G1-00 / G1-01 / G1-D / G1-B1 / G1-B2 / G1-B4 "Chờ kiểm tra" kèm mã commit của repo cũ — repo mới **không có code nào** | `Lo-trinh-trien-khai.md:26`, `:94-102`; `docs/tasks/*.md:3` | Đưa GĐ0 về "chưa làm"; với từng phiếu cũ quyết định: giữ làm **đặc tả** (đổi trạng thái "Làm lại", giữ phần Kết quả làm bằng chứng) hay chuyển vào `lich-su/` |
| R3 | P1 | Mục Build & test nói về `build.ps1`, `Directory.Packages.props`, `global.json`, `TestingServerFactory`, `MachineConfiguration`, cổng 5080/5081 — chưa tồn tại | `CLAUDE.md:77-92` | Ghi rõ "sẽ có sau G0" hoặc chuyển sang mô tả mục tiêu của phiếu G0 |
| R4 | P2 | Kế hoạch Server hai chế độ viết cho repo cũ: trỏ ADR 0009 (không còn), phiếu G1-S3 "gỡ Server Manager" (không còn gì để gỡ), "gộp main vào lane/a", NU1506, "giữ G1-S1" (đã gỡ) | `Ke-hoach-server-hai-che-do.md:3-6`, `:24-27`, `:79-88`, `:106-117` | Viết lại thành kế hoạch từ con số 0 (mục 4 dưới đây); bỏ phần lịch sử Server Manager |
| R5 | P3 | `docs/reviews/2026-11-20-khung-du-an/` review code không còn; chỉ mục `README.md` chưa có kế hoạch Server hai chế độ | `docs/README.md:6-17` | Chuyển review cũ vào `lich-su/` hoặc ghi chú; thêm kế hoạch vào chỉ mục khi đã chỉnh |

## 2. Mâu thuẫn giữa các tài liệu

| Mã | Mức | Vấn đề | Bằng chứng | Đề xuất |
|---|---|---|---|---|
| M1 | P1 | Quyết định 2026-11-21 "Server có giao diện WinForms (như VMS)" **không có ADR** (ADR 0009 đã xoá) và trái các tài liệu đang hiệu lực: ADR 0001 "Một Windows Service"; ADR 0005 WPF là client "trực ban + cấu hình"; D1 "một service"; D4 "cấu hình nghiệp vụ sửa bằng WPF"; D5 / §5.3 trình hướng dẫn lần đầu trong WPF; D8 chẩn đoán ở WPF | `adr/0001-*.md:12`; `adr/0005-*.md:12`; `Cau-truc-Server-chi-tiet.md:28`, `:31`, `:32`, `:35`, `:127` | Viết lại ADR 0009 (bổ sung 0001, thay một phần 0005) rồi sửa D1 / D4 / D5 / D8 / §5.3 / cây thư mục §3 cho khớp |
| M2 | P1 | "Cấu hình nghiệp vụ ở **cả** giao diện Server và WPF" chưa có trong lộ trình: G1-B5 chỉ có WPF, không có phiếu form Directory cho giao diện Server; chưa ghi luật "một bộ UseCase, kiểm hợp lệ trong Core" → dễ thành hai bộ luật lệch nhau | `Lo-trinh-trien-khai.md:121` | Thêm luật vào ADR 0009 + `Cau-truc-du-an` mục 4; thêm phiếu form Directory cho giao diện Server sau G1-A2; G1-A2 phải thiết kế UseCase dùng được cả từ endpoint lẫn form |
| M3 | P2 | Log tệp Serilog nằm trong G1-A1 (CSDL nền) **và** trong kế hoạch Server (G1-S1) | `Lo-trinh-trien-khai.md:110`; `Ke-hoach-server-hai-che-do.md:87` | Chọn một chỗ (đề xuất: phiếu riêng trước G1-A1 — không cần CSDL) |
| M4 | P2 | Song ngữ ghi "3 bộ" (Desktop resx, web, mobile); giao diện Server thêm **bộ thứ 4** (resx trong project Server) | `CLAUDE.md:108-109`; `Cau-truc-du-an-cms-alarm-next.md:156` | Ghi "4 bộ"; chữ dùng chung Server UI ↔ WPF phải có ở cả hai |
| M5 | P3 | Tài liệu căn cứ còn nói "Edge" / "Edge Remote" (đã bỏ theo ADR 0002) | `Review-ke-hoach-cms-alarm-next.md:30-44`, `:94-96` | Thêm dòng "Edge = Device Gateway, chế độ tách đã bỏ" ở đầu tệp |
| M6 | P3 | Đặc tả G1-B1 yêu cầu `probe.local.json` + đo DO1→DI1; kết quả thật dùng tham số dòng lệnh, chưa đo được độ trễ (chưa nối dây) | `Lo-trinh-trien-khai.md` dòng G1-B1; `tasks/G1-B1-*.md:55-82` | Chọn lại đặc tả cho lần làm mới |

## 3. Bài học đã có bằng chứng nhưng KHÔNG còn trong tài liệu (mất khi xoá code)

Các mục dưới đây được kiểm trên máy dev trong các phiếu đã gỡ (bằng chứng ở commit của bản lưu). Đề xuất đưa vào `CLAUDE.md` "Gotchas" hoặc
"Bẫy" của phiếu tương ứng — nếu không, lần làm mới sẽ gặp lại.

| Mã | Bài học | Nguồn (bản lưu) |
|---|---|---|
| B1 | Serilog: `logging.AddSerilog()` thêm luật Trace riêng → tệp ghi cả DBG/VRB, bỏ qua `Logging:LogLevel`; đăng ký provider dạng instance thì DI không dispose → không flush, giữ khoá tệp. Cách đúng: `Services.AddSingleton<ILoggerProvider>(_ => new SerilogLoggerProvider(logger, dispose: true))` | `7d9a17c` (G1-S1) |
| B2 | Hai tiến trình cùng ghi một thư mục log: tệp đang bị khoá → Serilog tự ghi sang `server-YYYYMMDD_001.log`, giữ BOM — **không cần `shared: true`** (kế hoạch Server đang ghi ngược lại: `Ke-hoach-server-hai-che-do.md:43`) | `4462250` (G1-S4) |
| B3 | WinForms trong project `Microsoft.NET.Sdk.Web` build được với `TreatWarningsAsErrors`; bỏ global using `System.Windows.Forms` / `System.Drawing`; lớp `ApplicationConfiguration` do WinForms sinh nằm ở namespace gốc → luật kiến trúc phải loại trừ đích danh. Designer VS chưa kiểm | `4462250` |
| B4 | `WebApplicationFactory` gọi `Main` trên luồng nền (không STA) với tham số `--environment=Testing` → nhận chế độ test trước khi dựng host; test không bao giờ mở cửa sổ. `Program` phải là class không static | `4462250` |
| B5 | `WinExe` + `AttachConsole(-1)`: `dotnet run -- --headless` thấy log, Ctrl+C dừng có trật tự (đã chạy thật) | `4462250` |
| B6 | Manifest `requireAdministrator` chỉ cho bản Release, Debug `asInvoker` → F5 / `dotnet run` không cần VS quyền quản trị (đã đọc manifest trong exe) | `4462250` |
| B7 | NetArchTest so **tiền tố** namespace: `CmsAlarmNext.ServerX…` khớp nhầm `CmsAlarmNext.Server` → kiểm theo assembly tham chiếu | `7ca8e8a` (G1-S2) |
| B8 | Hai nhánh cùng thêm một dòng `PackageVersion` vào `Directory.Packages.props` → gộp ra hai dòng trùng → NU1506 thành **lỗi** (`TreatWarningsAsErrors`) | gộp `3815a62` |
| B9 | Truyền đường dẫn có dấu cách qua `Start-Process -ArgumentList` bị tách → app tạo thư mục `D:\My\` | `tasks/G1-B4-*.md` (còn) |
| B10 | ADAM-6060: DI coil 0–5, DO coil 16–21, FC01 / FC05 — **đã xác nhận trên thiết bị thật** 192.168.0.168; thư viện Advantech cũ cần `Advantech.Protocol.dll` 8.2.12.0 — **không có trong `lib/silversea/`** | `tasks/G1-B1-*.md:69-82` (còn) |
| B11 | Driver phải tự tuần tự hoá socket Modbus (vòng đọc và lệnh gọi đồng thời) và tôn trọng `CancellationToken`; `Connected` phát ở tín hiệu đầu tiên → driver tủ báo động (GĐ3) phải phát tín hiệu sống | `tasks/G1-B2-*.md:67-76` (còn) |

## 4. Kế hoạch Server hai chế độ — điểm cần chỉnh khi viết lại

| Mã | Mức | Vấn đề | Đề xuất |
|---|---|---|---|
| S1 | P1 | **Giao diện Server không có đăng nhập / quyền.** Form trong tiến trình gọi thẳng UseCase → bỏ qua JWT + phân quyền fail-closed của G1-A6; ai ngồi trước máy chủ cũng sửa được cấu hình (VMS có `frmLogin` + tự khoá khi không thao tác — bài học `GetLastInputInfo`) | Thêm yêu cầu: đăng nhập tài khoản quản trị khi mở giao diện, kiểm quyền ở UseCase (không ở form), tự khoá sau N phút không thao tác. Trước khi có CSDL người dùng: chỉ hiện trạng thái, chưa có form sửa |
| S2 | P2 | Nhật ký kiểm toán cho thay đổi cấu hình từ hai giao diện chưa có chỗ | Ghi kiểm toán trong UseCase (ai, lúc nào, từ đâu: Server UI / WPF / API) |
| S3 | P2 | Thoát giao diện = dừng xử lý báo động (nếu chưa có service): cần xác nhận + ghi log; khi có service thì trả quyền chạy cho service (như VMS) — đã có trong kế hoạch, giữ | Giữ; ghi rõ là P1 an toàn khi làm G1-S5/S6 |
| S4 | P2 | Không kiểm được chế độ service / chuyển giao / Recovery / đăng xuất Windows trên máy dev vì quy tắc "chỉ phiếu bộ cài được cài service" | Chốt môi trường thử: máy ảo, hoặc cho phép đăng ký **service thử tên riêng** trên máy dev |
| S5 | P3 | Bỏ bước "spike" và mục rủi ro đã có câu trả lời (B2–B6) | Ghi kết quả đã biết vào kế hoạch, bớt rủi ro giả |

## 5. Quyết định còn mở — chặn phiếu nào

| Mã | Quyết định | Chặn |
|---|---|---|
| (mới) | Mô hình chia việc nhiều tài khoản: nhánh, ai gộp, tệp dùng chung, quy tắc commit (R1) | Phiếu đầu tiên |
| (mới) | ADR 0009: Server có giao diện + cấu hình ở cả hai nơi (M1, M2) | G0 (cấu trúc project Server), G1-A2 |
| D4 | Cổng chính thức + HTTPS; Server nghe LAN hay localhost | G1-A6, bộ cài |
| D5 | CSDL thử trên PostgreSQL 18 `postgresql_vms` (đã hoãn 2026-11-20) | G1-A1 |
| D6 | Bàn thử: đã có ADAM-6060 192.168.0.168 (G1-B1) — ghi lại; nối dây DO→DI để đo độ trễ | G1-B3, G1-E2E |
| D7 | SiteProcessor tuần tự theo site | G1-A4 |
| G1-01 | Xác nhận Q-01c (lệnh khi mất kết nối → `Failed` ngay) và mặc định 10 s / 60 s | G1-B2 làm lại |
| B10 | Thêm `Advantech.Protocol.dll` vào `lib/silversea/` | DeviceProbe `--compare` |
| Q7 | Phạm vi bản 1.0 + khách chuyển đầu tiên — "lỗ hổng lớn nhất" chưa đóng; thêm giao diện Server làm tăng bề mặt cần làm | GĐ2 |
| Q8–Q12, Q-D1–Q-D7 | Tích hợp ngoài, thẻ / SMS / LED, license, `Station`, các hành vi bản cũ | G1-A3, G1-A5, GĐ2, Migrator |

## 6. Đề xuất thứ tự chỉnh tài liệu (trước phiếu code đầu tiên)

1. Chốt mô hình chia việc → sửa `CLAUDE.md` (Commit, Hai luồng, Build & test), `Lo-trinh` mục 1, 3, 4, 9 (R1–R3).
2. Viết ADR 0009 → sửa `Cau-truc-Server-chi-tiet.md` (D1, D4, D5, D8, §3, §5.3), `Cau-truc-du-an` (công nghệ, cây thư mục, 4 bộ chữ) (M1, M2, M4).
3. Đưa GĐ0 về "chưa làm", quyết định số phận từng phiếu cũ (R2); thêm bài học mục 3 vào `CLAUDE.md` / bẫy phiếu.
4. Viết lại kế hoạch Server hai chế độ từ con số 0, thêm S1 (đăng nhập), S2 (kiểm toán), gộp log tệp một chỗ (M3, S1–S5).
5. Chốt Q7 (phạm vi 1.0) trước khi lên phiếu GĐ2.
