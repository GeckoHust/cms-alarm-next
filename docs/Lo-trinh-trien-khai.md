# Lộ trình triển khai CMS Alarm Next — theo giai đoạn, 2 luồng song song

> Ngày: 2026-11-20 · Trạng thái: **đề xuất, chờ chủ dự án duyệt**
> **Đây là tài liệu nguồn về "làm gì, ai làm, thứ tự nào".** Thiết kế: `Cau-truc-du-an-cms-alarm-next.md`, `Cau-truc-Server-chi-tiet.md`, `adr/`.
> Tài liệu căn cứ (đọc khi cần lý do): `Tu-van-cau-truc-Server-doi-chieu-hang.md`, `Review-ke-hoach-cms-alarm-next.md`.
> Tài liệu lịch sử trong `lich-su/` — **không làm theo trực tiếp**. Chỉ mục: `README.md`.

---

## 1. Cách dùng (cho mọi tài khoản Claude, kể cả tài khoản mới không có lịch sử trao đổi)

1. Đọc `CLAUDE.md` → tài liệu này → **chỉ phiếu được giao** trong `docs/tasks/`.
2. Chủ dự án giao bằng câu: **"Làm theo docs/tasks/<mã-phiếu>.md"** — giao phiếu = duyệt phạm vi trong phiếu (CLAUDE.md).
3. Chỉ sửa tệp trong mục "Được sửa" của phiếu. Cần sửa ngoài → dừng, ghi vào phiếu, chờ chủ dự án.
4. Tự kiểm theo phiếu, ghi mục "Kết quả", đổi trạng thái phiếu thành "Chờ kiểm tra", rồi **commit vào nhánh luồng của mình** theo quy tắc
   commit trong `CLAUDE.md` (D3). Không push, không đụng `main`.
5. Hết giai đoạn: Codex review theo `docs/reviews/README.md` → sửa → chủ dự án nghiệm thu.

Phiếu viết theo mẫu `docs/tasks/README.md`, đủ để tự làm: tệp được sửa, tiêu chí đo được, lệnh tự kiểm, bẫy, điều không được làm.
**Trạng thái nằm trong từng phiếu** — không có bảng trạng thái chung (tránh hai luồng cùng sửa một tệp).

## 2. Các giai đoạn

| GĐ | Mục tiêu | Điều kiện xong (nghiệm thu) | Quyết định cần trước khi bắt đầu |
|---|---|---|---|
| **0 — Khung** | Repo, solution, quy tắc phụ thuộc, build | ✅ Đã dựng + sửa theo tự review `G0-R1` (2026-11-20). Còn: Codex review, chủ dự án commit | D1–D3 |
| **1 — Lõi + ADAM-6060** | Server nhận tín hiệu ADAM-6060 → vụ báo động → hiện trên WPF; ARM/DISARM; bật relay | Trên bàn thử: kích DI → báo động hiện trên WPF (đo độ trễ, mục tiêu ≤ 2 s); ARM/DISARM; bật/tắt relay đọc lại đúng; chạy liên tục 72 giờ không lỗi; build + test xanh | D4–D7 |
| **2 — Ngang bằng bản cũ cho khách dùng ADAM** | Đủ chức năng để **chuyển khách đầu tiên** | Checklist chức năng ngang bằng (từ `Review-ke-hoach-cms-alarm-next.md` mục 4) đạt cho khách được chọn; bộ cài chạy trên máy sạch | Q7–Q12 (khách đầu tiên, tích hợp ngoài, thẻ/LED, license, `Station`) |
| **3 — Driver còn lại** | VHB, Korenix, Lilin, RISCO, Genio… theo nhu cầu khách | Mỗi driver: thử thiết bị thật + 72 giờ | Danh sách driver ưu tiên |
| **4 — Web + App** | Web Node.js (xem từ xa, quản trị nhẹ), app Flutter (khách hàng, push) | Theo phiếu | Q11 (truy cập từ xa), Flutter SDK |
| **5 — Trung tâm dịch vụ (ARC)** | Đa khách hàng đầy đủ, SIA DC-09/Contact ID, dự phòng | Theo phiếu | Mô hình kinh doanh ARC |

Mỗi giai đoạn kết thúc bằng: build + test xanh → Codex review → sửa P0/P1 → chủ dự án nghiệm thu → commit/merge vào `main`.

## 3. Hai luồng làm việc

| | **Luồng A — Server** | **Luồng B — Thiết bị + Client** |
|---|---|---|
| Sở hữu | `src/Server/**` (Core, Infrastructure, Server), `src/Tools/CmsAlarmNext.Migrator/`, `tests/CmsAlarmNext.Core.Tests/`, `tests/CmsAlarmNext.Server.IntegrationTests/` | `src/DeviceGateway/**`, `src/Clients/**`, `src/Tools/CmsAlarmNext.DeviceProbe/`, `tests/CmsAlarmNext.DeviceGateway.Tests/`, `tests/CmsAlarmNext.Desktop.Presentation.Tests/`, sau này `web/`, `mobile/` |
| Thư mục làm việc (worktree) | `D:\My Projects\Github\cms-alarm-next` | `D:\My Projects\Github\cms-alarm-next-b` |
| Nhánh git | `lane/a` | `lane/b` |
| Thiết bị thật | Không dùng | Chỉ luồng B dùng bàn thử ADAM-6060 |
| Cổng chạy thử Server | `5080` | `5081` (`--urls http://localhost:5081`) |
| CSDL thử (GĐ1) | `cmsnext_test_a` | `cmsnext_test_b` |
| Log / dữ liệu khi chạy dev | `<worktree>\.run\` (không dùng `%ProgramData%`) | `<worktree>\.run\` |

**Tệp dùng chung** — chỉ sửa trong phiếu ghi rõ, và chỉ **thêm dòng**, không sửa/xoá dòng có sẵn (để gộp nhánh không xung đột):
`CmsAlarmNext.sln`, `Directory.Packages.props`, `Directory.Build.props`, `CLAUDE.md`, `docs/adr/`, `tests/CmsAlarmNext.ArchitectureTests/`,
`src/DeviceGateway/CmsAlarmNext.DeviceGateway.Abstractions/` (hợp đồng giữa hai luồng), `src/Server/CmsAlarmNext.Core/Ports/`.
Sửa nội dung có sẵn của các tệp này (đổi hợp đồng) → phiếu riêng loại **"Hợp đồng"**, chỉ một luồng làm, luồng kia chờ gộp xong mới dùng.

**Nguyên tắc giữ hai luồng độc lập:** hợp đồng trước, cài đặt sau. Phiếu `G1-00` chốt hợp đồng giữa Device Gateway ↔ Event & Alarm và
giữa WPF ↔ API; sau đó mỗi luồng làm phía mình, dùng **cài đặt giả** của phía bên kia để test (driver giả, API giả).

## 4. Làm việc với 2 tài khoản Claude

1. **Hai tài khoản cùng một máy (đã chốt D2).** Mỗi luồng một thư mục làm việc riêng (git worktree), một nhánh riêng — không bao giờ hai phiên
   Claude cùng sửa một thư mục. Hai worktree dùng chung một kho `.git` nên không cần push/pull; gộp nhánh làm ngay trên máy:
   ```powershell
   git -C "D:\My Projects\Github\cms-alarm-next" switch -c lane/a
   git -C "D:\My Projects\Github\cms-alarm-next" worktree add "D:\My Projects\Github\cms-alarm-next-b" -b lane/b
   ```
   (Cần có commit đầu tiên của khung — chủ dự án commit sau khi duyệt `G0-R1`.) Tài khoản A mở phiên Claude ở thư mục A, tài khoản B ở thư mục B.
   **Gộp tại điểm đồng bộ** (chủ dự án làm, khi cả hai luồng đã xong phiếu đang làm và đã commit vào nhánh của mình):
   ```powershell
   $A = "D:\My Projects\Github\cms-alarm-next"; $B = "D:\My Projects\Github\cms-alarm-next-b"
   git -C $A switch main
   git -C $A merge --no-ff lane/a
   git -C $A merge --no-ff lane/b
   & "$A\build.ps1"                      # phải xanh trước khi đi tiếp
   git -C $A switch lane/a; git -C $A merge main
   git -C $B merge main
   ```
2. **Commit / gộp nhánh** (đã chốt D3): Claude **được commit vào nhánh luồng của mình** (`lane/a` hoặc `lane/b`) sau khi phiếu tự kiểm đạt —
   không push, không commit / merge vào `main`, không sửa lịch sử. Quy tắc chi tiết: `CLAUDE.md` mục "Commit". Chủ dự án gộp vào `main`.
   **Điểm đồng bộ:** sau mỗi phiếu loại "Hợp đồng" hoặc "Tích hợp", chủ dự án gộp nhánh đó vào `main`, luồng còn lại cập nhật từ `main` trước khi làm phiếu tiếp.
3. **Tài nguyên dùng chung trên một máy — phải tách hoặc chỉ một luồng dùng:**

   | Tài nguyên | Cách xử lý |
   |---|---|
   | Cổng mạng | Luồng A 5080, luồng B 5081 (bảng mục 3). Test tích hợp dùng TestServer, không mở cổng |
   | PostgreSQL 18 (một instance, cổng 5432) | Mỗi luồng một CSDL thử; không luồng nào đụng CSDL của luồng kia hay CSDL thật |
   | `%ProgramData%\CMSAlarmNext\` | Chung cả máy → khi chạy dev/test **không** đọc/ghi ở đây (phiếu G0-R1 sửa S1.2; G1-A1: log dev ghi vào `<worktree>\.run\`) |
   | Windows Service `CMSAlarmNext` | Một máy chỉ một service tên này → chỉ phiếu bộ cài (GĐ2, luồng B) được cài/gỡ service, báo trước luồng A |
   | Bàn thử ADAM-6060 | Chỉ luồng B; không hai chương trình cùng đọc một ADAM |
   | CMS cũ đang chạy trên máy (nếu có) | Không dừng, không cho bản mới kết nối thiết bị mà CMS cũ đang dùng |
   | Bộ đệm NuGet / npm | Dùng chung được; hai luồng build cùng lúc chỉ chậm hơn, không xung đột (`bin/obj` riêng theo worktree) |
4. **Bàn giao giữa phiên:** mọi thứ cần biết nằm trong phiếu (mục "Kết quả") và tài liệu — không dựa vào lịch sử trò chuyện.
5. **Quy tắc chung của chủ dự án** nằm trong repo (`docs/quy-tac-chung.md`, nạp từ `CLAUDE.md` — phiếu `G0-R1`), nên tài khoản thứ hai cũng tuân theo
   dù chạy với thư mục cấu hình Claude riêng (khi đó nó không đọc `C:\Users\<user>\.claude\CLAUDE.md`).
6. **Không chạy hai việc nặng cùng lúc khi không cần:** chạy dài 72 giờ (G1-B3) và test tích hợp CSDL dùng chung máy → kết quả đo độ trễ / bộ nhớ
   có thể nhiễu bởi luồng kia. Khi đo số liệu nghiệm thu, báo luồng A tạm dừng build/test nặng và ghi lại điều kiện đo.

## 5. Giai đoạn 0 — việc còn lại

| Mã | Luồng | Việc | Tiêu chí |
|---|---|---|---|
| **G0-R1** ✅ xong 2026-11-20 | A | Sửa theo tự review: S1.1 (khoá SDK/analyzer), S1.2 (test không nạp cấu hình máy), S1.3 (`docs/quy-tac-chung.md` + `@import`), S1.4 (`docs/README.md` chỉ mục, chuyển tài liệu lịch sử vào `docs/lich-su/`), S1.5 (kiểm version + khoá VI/EN trong `build.ps1`), S1.10, S1.11 (tách mỗi vai trò một tệp `Roles/<Ten>Role.cs`); thêm `.run/` vào `.gitignore` | `build.ps1` xanh; test mới cho S1.2; cố tình xoá một khoá EN → `build.ps1` báo lỗi |
| G0-RV | Codex | Review vòng 1 theo `docs/reviews/2026-11-20-khung-du-an/` | Không còn P0/P1 |
| G0-C | Chủ dự án | Commit khung, tạo nhánh `lane/a`, worktree `lane/b` | Hai thư mục làm việc sẵn sàng |

## 6. Giai đoạn 1 — phiếu việc

Kích thước mỗi phiếu: vừa **một phiên Claude** (nửa ngày – một ngày). Phiếu chi tiết được viết thành tệp `docs/tasks/<mã>.md` khi bắt đầu giai đoạn.

| Mã | Luồng | Loại | Việc | Phụ thuộc | Tiêu chí chính |
|---|---|---|---|---|---|
| **G1-00** | A | Hợp đồng | Hợp đồng hai luồng: trong `DeviceGateway.Abstractions` thêm `PointChange` (kết nối, node, DI/DO, chỉ số, giá trị cũ→mới, số thứ tự, thời điểm, cờ lần đọc nền), `ConnectionStatusChange`, `IDeviceSignalSink`, `DeviceGatewayConfiguration` (danh sách kết nối do Directory cấp); bật OpenAPI (`/openapi/v1.json`) | G0-C | Build + ArchitectureTests xanh; ADR ghi hợp đồng |
| G1-D | A | Phân tích | Kịch bản nghiệp vụ bản cũ (đọc `cms_alarm_x64`, chỉ đọc): lần đọc nền, ARM/DISARM, bypass, ưu tiên, rearm, giữ báo động hàng rào… dạng Cho trước / Khi / Thì, chỗ không rõ đánh dấu [Cần hỏi] | — | Tài liệu `docs/Kich-ban-nghiep-vu-ban-cu.md` |
| G1-A1 | A | Nền | CSDL nền: EF Core + Npgsql, `CmsDbContext`, migration đầu, `/health/ready` kiểm CSDL, log tệp UTF-8 (Serilog) ở `%ProgramData%\CMSAlarmNext\logs`, test tích hợp trên PostgreSQL 18 cục bộ | G0-C, D5 | Test tích hợp chạy trên `cmsnext_test_a`; ready = lỗi khi tắt PostgreSQL |
| G1-A2 | A | Tính năng | Directory: Customer/Site/Area/Connection/Device/Point/Zone + hồ sơ ADAM-6060 (6 DI/6 DO) + API CRUD tối thiểu + sinh `Client.Sdk` từ OpenAPI + cài đặt cấu hình cho Device Gateway; luật "vai trò không đọc bảng của nhau" (S1.9) | G1-00, G1-A1 | API + test; `Client.Sdk` sinh lại bằng một lệnh |
| G1-A3 | A | Tính năng | Rule engine thuần: mã sự kiện (Contact ID), loại vùng, trạng thái khu vực, quyết định báo động; test bảng kịch bản từ G1-D | G1-00, G1-D | Test kịch bản đạt; `Model/` không phụ thuộc hạ tầng |
| G1-A4 | A | Tính năng | Pipeline: Ingest (điểm → vùng, mã chuẩn, lưu sự kiện, partition tháng), SiteProcessor tuần tự theo site, vòng đời vụ báo động, bảng outbox | G1-A2, G1-A3 | Test: 2 sự kiện đồng thời cùng site không tạo 2 vụ; không mất sự kiện khi ghi đồng thời |
| G1-A5 | A | Tính năng | ARM/DISARM khu vực, lệnh bật output qua `IDeviceCommandSender`, đối soát kết quả "Không rõ", giám sát kết nối (mất kết nối → sự kiện) | G1-A4, G1-I1 | Test với Device Gateway giả |
| G1-A6 | A | Tính năng | Client Gateway: đăng nhập (JWT + refresh), vai trò/phạm vi fail-closed, SignalR `MonitorHub`, API hàng đợi báo động (nhận / trả / đóng, `409` khi trùng) | G1-A4 | Test quyền; hai người nhận cùng vụ → người sau `409` |
| G1-B1 | B | Tính năng | Driver ADAM-6060 Modbus TCP + `DeviceProbe` chế độ kết nối (`probe.local.json`, `--allow-output`, đo độ trễ DO1→DI1); **đối chiếu bảng địa chỉ với driver cũ trên thiết bị thật**; kiểm chế độ chốt (latch) đầu vào | G1-00, D6 | Đọc/ghi khớp driver cũ; số liệu độ trễ |
| G1-B2 | B | Tính năng | `DeviceGateway.Core`: `ConnectionWorker` (backoff 1→30 s + jitter), `ChangeDetector` (lần đọc nền, debounce), thực thi lệnh (hết giờ → Không rõ, đọc lại trạng thái), áp cấu hình theo kết nối | G1-00 | Test bằng driver giả (rút kết nối, xung ngắn, lệnh treo) |
| G1-B3 | B + chủ dự án | Kiểm thử | Chạy liên tục 72 giờ ADAM-6060 bằng `DeviceProbe` (B1 + B2); Claude đọc số liệu | G1-B1, G1-B2 | Không lỗi, kết nối lại ≤ 30 s, bộ nhớ không tăng dần |
| G1-B4 | B | Tính năng | WPF nền: khung điều hướng, đăng nhập, đổi VI/EN lúc chạy, bắt lỗi toàn cục + log (S1.6), kết nối Server qua `Client.Sdk` (API giả khi A chưa xong) | G1-00 | Test ViewModel; mở/đóng app sạch |
| G1-I1 | B | Tích hợp | Nối Device Gateway vào Server: `DeviceGatewayHostedService`, cấu hình từ Directory, đẩy `PointChange` vào Ingest, cài đặt `IDeviceCommandSender`. Được sửa thêm: `src/Server/CmsAlarmNext.Server/Roles/DeviceGatewayRole.cs` + thư mục `Server/Gateway/` | G1-A2, G1-B2 | Test tích hợp với driver giả: thay đổi DI → sự kiện trong CSDL |
| G1-B5 | B | Tính năng | WPF cấu hình thiết bị: cây Site/Area/kết nối/thiết bị/điểm, nhận thiết bị theo hồ sơ, **walk test** (trạng thái sống) | G1-A2, G1-B4, G1-I1 | Thêm ADAM-6060 bằng một thao tác; walk test thấy kênh đổi |
| G1-B6 | B | Tính năng | WPF hàng đợi báo động: theo ưu tiên, âm thanh, nhận / trả / đóng, ARM/DISARM khu vực | G1-A5, G1-A6, G1-B4 | Kịch bản đầu-cuối trên bàn thử |
| G1-E2E | B + chủ dự án | Nghiệm thu | Kịch bản đầu-cuối trên bàn thử ADAM-6060, đo độ trễ từng chặng | Tất cả | Điều kiện xong GĐ1 (mục 2) |

**Thứ tự gợi ý (song song):**

```
Luồng A:  G0-R1 → G1-00 → G1-D → G1-A1 → G1-A2 → G1-A3 → G1-A4 → G1-A6 → G1-A5
Luồng B:            (chờ G1-00) → G1-B2 → G1-B1 → G1-B4 → G1-B3 (72 giờ, chạy nền) → G1-I1 → G1-B5 → G1-B6 → G1-E2E
Đồng bộ:  sau G1-00 · sau G1-A2 (B cần API + cấu hình) · sau G1-I1 · trước G1-E2E
```

## 7. Giai đoạn 2 — nhóm việc (chia phiếu khi bắt đầu)

| Luồng A | Luồng B |
|---|---|
| Thông báo qua outbox: SMS (modem GSM), Email, Zalo, có thử lại | Media: VMS Pro / VMS Core, clip báo động, xem video trong WPF (mpv) |
| Báo cáo, nhật ký kiểm toán, thống kê báo nhầm | Sơ đồ ảnh, vị trí vùng, hàng rào trên WPF |
| Dọn dữ liệu, sao lưu, tự giám sát (sự kiện hệ thống) | Bộ cài Inno Setup: Server + PostgreSQL kèm theo + Desktop, nâng cấp có sao lưu trước |
| Migrator từ `MONITORINGDB` (cần Q12) | Thẻ/đầu đọc, bảng LED, REST tương thích, BDTT, MQTT ngoài — **chỉ phần khách cần** (Q8, Q9) |

## 8. Giai đoạn 3–5

- **GĐ3:** mỗi driver một phiếu (adapter driver cũ hoặc viết mới), luồng nào rảnh làm; mỗi driver cần thiết bị thật + 72 giờ.
- **GĐ4:** tự nhiên thành hai luồng — web (Node.js) và app (Flutter); hợp đồng chung là OpenAPI + mã lỗi.
- **GĐ5:** thiết kế riêng khi có quyết định mô hình ARC.

## 9. Quyết định cần chủ dự án chốt

| Mã | Quyết định | Đề xuất | Chặn |
|---|---|---|---|
| D1 | Duyệt sửa theo tự review (`G0-R1`, ledger S1.x) | Duyệt | G0 |
| D2 | Tài khoản Claude thứ hai chạy cùng máy hay máy khác | **Đã chốt 2026-11-20: cùng một máy** → 2 worktree, tách tài nguyên theo mục 4 | — |
| D3 | Claude có được commit vào **nhánh luồng** (`lane/a`, `lane/b`; không push, không `main`) không | **Đã chốt 2026-11-20: được** — chủ dự án vẫn gộp vào `main` | — |
| D4 | Cổng chính thức + HTTPS của Server; Server nghe LAN hay chỉ localhost khi cài "Chuẩn" | Chốt trước G1-A6 | G1-A6, bộ cài |
| D5 | Cho phép tạo 2 CSDL thử `cmsnext_test_a`, `cmsnext_test_b` trên PostgreSQL 18 của máy dev (máy không có Docker) | Cho phép | G1-A1 |
| D6 | Bàn thử ADAM-6060: thiết bị, IP, cổng, khi nào có | — | G1-B1, G1-B3 |
| D7 | Q3: xử lý tuần tự theo site (SiteProcessor) | Đồng ý | G1-A4 |
