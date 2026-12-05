# Lộ trình triển khai CMS Alarm Next — theo giai đoạn

> Ngày: 2026-11-20 · Cập nhật 2026-11-21: **bỏ chia hai luồng song song** (chủ dự án chốt) — một luồng làm việc, chủ dự án tự quản lý
> nhánh và thứ tự việc; commit chỉ khi chủ dự án yêu cầu (`CLAUDE.md` mục "Commit").
> **Đây là tài liệu nguồn về "làm gì, thứ tự nào".** Thiết kế: `Cau-truc-du-an-cms-alarm-next.md`, `Cau-truc-Server-chi-tiet.md`, `adr/`.
> Tài liệu căn cứ (đọc khi cần lý do): `Tu-van-cau-truc-Server-doi-chieu-hang.md`, `Review-ke-hoach-cms-alarm-next.md`.
> Tài liệu lịch sử trong `lich-su/` — **không làm theo trực tiếp**. Chỉ mục: `README.md`.

---

## 1. Cách dùng (cho mọi tài khoản Claude, kể cả tài khoản mới không có lịch sử trao đổi)

1. Đọc `CLAUDE.md` → tài liệu này → **chỉ phiếu / kế hoạch được giao** trong `docs/tasks/` hoặc `docs/Ke-hoach-*.md`.
2. Chủ dự án giao bằng câu: **"Làm theo docs/tasks/<mã-phiếu>.md"** — giao phiếu = duyệt phạm vi trong phiếu (CLAUDE.md).
3. Chỉ sửa tệp trong mục "Được sửa" của phiếu. Cần sửa ngoài → dừng, ghi vào phiếu, chờ chủ dự án.
4. Tự kiểm theo phiếu, ghi mục "Kết quả", đổi trạng thái phiếu thành "Chờ kiểm tra". **Commit chỉ khi chủ dự án yêu cầu**, trên nhánh
   hiện tại, theo `CLAUDE.md` mục "Commit". Không push.
5. Hết giai đoạn: Codex review theo `docs/reviews/README.md` → sửa → chủ dự án nghiệm thu.

Phiếu viết theo mẫu `docs/tasks/README.md`, đủ để tự làm: tệp được sửa, tiêu chí đo được, lệnh tự kiểm, bẫy, điều không được làm.
**Trạng thái chi tiết nằm trong từng phiếu / kế hoạch.** Bảng tóm tắt việc đang dở / chờ chủ dự án / chờ review để hai tài khoản Claude bàn giao:
`../tiendotrienkhai.md` (từ 2026-12-05; lệch phiếu thì theo phiếu).

## 2. Các giai đoạn

| GĐ | Mục tiêu | Điều kiện xong (nghiệm thu) | Quyết định cần trước khi bắt đầu |
|---|---|---|---|
| **0 — Khung** | Repo, solution, quy tắc phụ thuộc, build | Repo khởi tạo lại 2026-11-21 (bản cũ: `cms-alarm-next.bak-20261121`); khung solution đã commit (`9d02aaf`, `8b453f2`). Còn: `build.ps1`, ArchitectureTests, Codex review | D1 |
| **1 — Lõi + ADAM-6060** | Server nhận tín hiệu ADAM-6060 → vụ báo động → hiện trên WPF; ARM/DISARM; bật relay | Trên bàn thử: kích DI → báo động hiện trên WPF (đo độ trễ, mục tiêu ≤ 2 s); ARM/DISARM; bật/tắt relay đọc lại đúng; chạy liên tục 72 giờ không lỗi; build + test xanh | D4–D7 |
| **2 — Ngang bằng bản cũ cho khách dùng ADAM** | Đủ chức năng để **chuyển khách đầu tiên** | Checklist chức năng ngang bằng (từ `Review-ke-hoach-cms-alarm-next.md` mục 4) đạt cho khách được chọn; bộ cài chạy trên máy sạch | Q7–Q12 (khách đầu tiên, tích hợp ngoài, thẻ/LED, license, `Station`) |
| **3 — Driver còn lại** | VHB, Korenix, Lilin, RISCO, Genio… theo nhu cầu khách | Mỗi driver: thử thiết bị thật + 72 giờ | Danh sách driver ưu tiên |
| **4 — Web + App** | Web Node.js (xem từ xa, quản trị nhẹ), app Flutter (khách hàng, push) | Theo phiếu | Q11 (truy cập từ xa), Flutter SDK |
| **5 — Trung tâm dịch vụ (ARC)** | Đa khách hàng đầy đủ, SIA DC-09/Contact ID, dự phòng | Theo phiếu | Mô hình kinh doanh ARC |

Mỗi giai đoạn kết thúc bằng: build + test xanh → Codex review → sửa P0/P1 → chủ dự án nghiệm thu.

**Đã làm sau khi khởi tạo lại repo (2026-11-21):**
- Giao diện Server bản mẫu: khung GD-01, trang Thiết bị GD-02 (+ thiết kế lại, form gọn) — `Ke-hoach-giao-dien-server.md` mục 14–15, 5.3.
- G1-A1 **rút gọn**: `CmsAlarmNext.Infrastructure` (EF Core + Npgsql, `CmsDbContext`, migration đầu, kiểm sức khoẻ CSDL), CSDL `cmsnext`,
  `cmsnext_test_a` — `Ke-hoach-csdl-nen.md`. Còn lại của G1-A1: `/health/ready`, Serilog (làm cùng host hai chế độ).
- Bản sao CSDL CMS cũ `cmsalarm_next` (chỉ đọc, `scripts/dev/New-CmsAlarmNextDb.ps1`); trang Thiết bị đọc được qua `--legacy-db`.
- 2026-11-22 — **DN-01** đăng nhập (`Ke-hoach-dang-nhap.md`): project `CmsAlarmNext.Core` (Directory: người dùng, vai trò Quản trị + vai trò tuỳ chỉnh,
  danh mục quyền, mật khẩu PBKDF2, khoá tạm, nhật ký `audit_log`), giao diện Server kiểm quyền theo thao tác, đổi mật khẩu. Phần lõi đăng nhập của G1-A6
  dùng lại được; còn API / JWT (G1-A6), trang Người dùng (DN-02). **DB-01** cấu hình CSDL như VMS.Server (`dbconfig.json`, mật khẩu DPAPI, hộp Cấu hình CSDL).
  Chờ Codex review (`reviews/2026-11-22-dang-nhap-csdl/`).

## 3. Môi trường làm việc

| | |
|---|---|
| Thư mục làm việc | `D:\My Projects\Github\cms-alarm-next` (một thư mục; nhánh do chủ dự án quản lý) |
| Cổng chạy thử Server | `5080` (cổng chính thức chưa chốt — D4) |
| CSDL | Dev: `cmsnext` · test tích hợp: `cmsnext_test_a` (test **xoá sạch** schema `public`) · bản sao CMS cũ chỉ đọc: `cmsalarm_next` · **không đụng** `monitoringdb` |
| Log / dữ liệu khi chạy dev | `<repo>\.run\` (không dùng `%ProgramData%`) |
| Thiết bị thật | Bàn thử ADAM-6060 — chỉ phiếu ghi rõ được dùng (G1-B1, G1-B3, G1-E2E) |

**Nguyên tắc hợp đồng trước, cài đặt sau** (vẫn giữ dù không chia luồng): phiếu `G1-00` chốt hợp đồng Device Gateway ↔ Event & Alarm
và WPF ↔ API; mỗi phía test bằng **cài đặt giả** của phía bên kia (driver giả, API giả) để làm được theo thứ tự bất kỳ.

## 4. Tài nguyên dùng chung trên máy dev

| Tài nguyên | Cách xử lý |
|---|---|
| PostgreSQL 18 (service `postgresql_vms`, cổng 5432) | **Dùng chung với VMS** — không dừng / khởi động lại service, không sửa cấu hình; chỉ dùng các CSDL ở mục 3 |
| `%ProgramData%\CMSAlarmNext\` | Khi chạy dev/test **không** đọc/ghi ở đây |
| Windows Service `CMSAlarmNext` | Chỉ phiếu bộ cài (GĐ2) được cài/gỡ |
| Bàn thử ADAM-6060 | Không hai chương trình cùng đọc một ADAM |
| CMS cũ đang chạy trên máy (nếu có) | Không dừng, không cho bản mới kết nối thiết bị mà CMS cũ đang dùng; CSDL `monitoringdb` chỉ đọc qua bản sao |
| Mật khẩu PostgreSQL | Chỉ qua pgpass / `PGPASSWORD`; không ghi vào repo, chuỗi kết nối hay tệp cấu hình |

- **Bàn giao giữa phiên:** mọi thứ cần biết nằm trong phiếu / kế hoạch (mục "Kết quả") và `../tiendotrienkhai.md` (việc đang dở: tệp đang sửa,
  bước tiếp theo) — không dựa vào lịch sử trò chuyện.
- **Quy tắc chung của chủ dự án** nằm trong repo (`docs/quy-tac-chung.md`, nạp từ `CLAUDE.md`), nên tài khoản Claude khác cũng tuân theo.
- **Khi đo số liệu nghiệm thu** (độ trễ, chạy 72 giờ): không chạy build / test nặng cùng lúc trên máy; ghi lại điều kiện đo.

## 5. Giai đoạn 0 — việc còn lại

| Mã | Việc | Tiêu chí |
|---|---|---|
| G0-B | `build.ps1` (restore / build / test, kiểm version, kiểm khoá VI / EN) + `tests/CmsAlarmNext.ArchitectureTests` (luật phụ thuộc trong `CLAUDE.md`) cho repo mới | `build.ps1` xanh; cố tình xoá một khoá EN → báo lỗi; vi phạm luật phụ thuộc → test đỏ |
| G0-RV | Codex review: `docs/reviews/2026-11-21-gd02-thiet-bi/` (vòng 1), `2026-11-21-csdl-nen/` (vòng 2 xác nhận) | Không còn P0/P1 |

## 6. Giai đoạn 1 — phiếu việc

Kích thước mỗi phiếu: vừa **một phiên Claude** (nửa ngày – một ngày). Phiếu chi tiết được viết thành tệp `docs/tasks/<mã>.md` khi bắt đầu.
Mã giữ như cũ để không gãy tham chiếu: **A** = phía Server, **B** = phía thiết bị + client — chỉ là nhóm việc, **không** phải luồng.

| Mã | Loại | Việc | Phụ thuộc | Tiêu chí chính |
|---|---|---|---|---|
| **G1-00** | Hợp đồng | Hợp đồng Device Gateway ↔ Event & Alarm: trong `DeviceGateway.Abstractions` thêm `PointChange` (kết nối, node, DI/DO, chỉ số, giá trị cũ→mới, số thứ tự, thời điểm, cờ lần đọc nền), `ConnectionStatusChange`, `IDeviceSignalSink`, `DeviceGatewayConfiguration` (danh sách kết nối do Directory cấp); bật OpenAPI (`/openapi/v1.json`) | G0-B | Build + ArchitectureTests xanh; ADR ghi hợp đồng. **LK:** `commandId` trong lệnh, báo `appliedRevision`; chốt `ConnectionId` long / Guid |
| G1-D | Phân tích | Kịch bản nghiệp vụ bản cũ (đọc `cms_alarm_x64`, chỉ đọc): lần đọc nền, ARM/DISARM, bypass, ưu tiên, rearm, giữ báo động hàng rào… dạng Cho trước / Khi / Thì, chỗ không rõ đánh dấu [Cần hỏi] | — | Tài liệu `docs/Kich-ban-nghiep-vu-ban-cu.md` |
| G1-A1 | Nền | CSDL nền — **phần rút gọn ✅ 2026-11-21** (`Ke-hoach-csdl-nen.md`). Còn: `/health/ready` kiểm CSDL, log tệp UTF-8 (Serilog), làm cùng host hai chế độ | Host hai chế độ | Ready = lỗi khi CSDL không kết nối được |
| G1-A2 | Tính năng | Directory: Customer/Site/Area/Device/Point/Zone (bỏ Line — kế hoạch giao diện mục 5) + hồ sơ ADAM-6060 (6 DI/6 DO) + API CRUD tối thiểu + sinh `Client.Sdk` từ OpenAPI + cấu hình cho Device Gateway; cài `IDeviceCatalog` của giao diện Server bằng UseCase; luật "vai trò không đọc bảng của nhau" | G1-00, G1-A1 | API + test; `Client.Sdk` sinh lại bằng một lệnh; trang Thiết bị ghi thật vào `cmsnext`. **LK:** UseCase ở Core, revision mọi thực thể, nhật ký thay đổi + tombstone cùng giao dịch |
| G1-A3 | Tính năng | Rule engine thuần: mã sự kiện (Contact ID), loại vùng, trạng thái khu vực, quyết định báo động; test bảng kịch bản từ G1-D | G1-00, G1-D | Test kịch bản đạt; `Model/` không phụ thuộc hạ tầng |
| G1-A4 | Tính năng | Pipeline: Ingest (điểm → vùng, mã chuẩn, lưu sự kiện, partition tháng), SiteProcessor tuần tự theo site, vòng đời vụ báo động, bảng outbox | G1-A2, G1-A3 | Test: 2 sự kiện đồng thời cùng site không tạo 2 vụ; không mất sự kiện khi ghi đồng thời. **LK:** version vụ báo động, nhật ký thay đổi cùng giao dịch |
| G1-A5 | Tính năng | ARM/DISARM khu vực, lệnh bật output qua `IDeviceCommandSender`, đối soát kết quả "Không rõ", giám sát kết nối (mất kết nối → sự kiện) | G1-A4, G1-I1 | Test với Device Gateway giả. **LK:** ghi bền `commandId` trước khi gửi; lệnh xung Unknown không chạy lại; ARM có `expectedVersion` |
| G1-A6 | Tính năng | Client Gateway: đăng nhập (JWT + refresh), vai trò/phạm vi fail-closed, SignalR `MonitorHub`, API hàng đợi báo động (nhận / trả / đóng, `409` khi trùng) | G1-A4 | Test quyền; hai người nhận cùng vụ → người sau `409`. **LK:** quyền xem / nhận / đóng / tiếp quản / output, phạm vi, `security_version` |
| G1-B1 | Tính năng | Driver ADAM-6060 Modbus TCP + `DeviceProbe` chế độ kết nối (`probe.local.json`, `--allow-output`, đo độ trễ DO1→DI1); **đối chiếu bảng địa chỉ với driver cũ trên thiết bị thật**; kiểm chế độ chốt (latch) đầu vào | G1-00, D6 | Đọc/ghi khớp driver cũ; số liệu độ trễ |
| G1-B2 | Tính năng | `DeviceGateway.Core`: `ConnectionWorker` (backoff 1→30 s + jitter), `ChangeDetector` (lần đọc nền, debounce), thực thi lệnh (hết giờ → Không rõ, đọc lại trạng thái), áp cấu hình theo kết nối | G1-00 | Test bằng driver giả (rút kết nối, xung ngắn, lệnh treo) |
| G1-B3 | Kiểm thử (+ chủ dự án) | Chạy liên tục 72 giờ ADAM-6060 bằng `DeviceProbe` (B1 + B2); Claude đọc số liệu | G1-B1, G1-B2 | Không lỗi, kết nối lại ≤ 30 s, bộ nhớ không tăng dần |
| G1-B4 | Tính năng | WPF nền: khung điều hướng, đăng nhập, đổi VI/EN lúc chạy, bắt lỗi toàn cục + log, kết nối Server qua `Client.Sdk` (API giả khi G1-A6 chưa xong) | G1-00 | Test ViewModel; mở/đóng app sạch |
| G1-I1 | Tích hợp | Nối Device Gateway vào Server: `DeviceGatewayHostedService`, cấu hình từ Directory, đẩy `PointChange` vào Ingest, cài đặt `IDeviceCommandSender` | G1-A2, G1-B2 | Test tích hợp với driver giả: thay đổi DI → sự kiện trong CSDL |
| G1-B5 | Tính năng | WPF cấu hình thiết bị: danh sách phẳng như giao diện Server (dùng chung UseCase), **walk test** (trạng thái sống) | G1-A2, G1-B4, G1-I1 | Thêm ADAM-6060 bằng một thao tác; walk test thấy kênh đổi |
| G1-B6 | Tính năng | WPF hàng đợi báo động: theo ưu tiên, âm thanh, nhận / trả / đóng, ARM/DISARM khu vực | G1-A5, G1-A6, G1-B4 | Kịch bản đầu-cuối trên bàn thử |
| G1-E2E | Nghiệm thu (+ chủ dự án) | Kịch bản đầu-cuối trên bàn thử ADAM-6060, đo độ trễ từng chặng | Tất cả | Điều kiện xong GĐ1 (mục 2) |

**Thứ tự gợi ý (một luồng, chủ dự án có thể đổi):**

```
G0-B → G1-00 → G1-D → G1-A2 → G1-B2 → G1-B1 → G1-B3 (72 giờ, chạy nền trên bàn thử) → G1-A3 → G1-A4 → G1-I1 → G1-A5
     → host hai chế độ + phần còn lại G1-A1 → G1-A6 → G1-B4 → G1-B5 → G1-B6 → G1-E2E
```

**Tạm dừng kết nối thiết bị thật từ 2026-12-05 (D8, mục 9)** — các việc cần ADAM thật để sau; ưu tiên giao diện và tính năng khác.

**Device Gateway (2026-11-26, `Ke-hoach-device-gateway.md`):** G1-00 / G1-B1 / G1-B2 làm lại bằng cách chuyển code từ backup `lane/b` — phiếu **DG-01**
(mã kết nối đổi sang `Guid` = `devices.id`, bỏ `Drivers.Legacy`); nối vào Server là **DG-02** (thay một phần G1-I1).

Giao diện Server (đợt GD-03…GD-05, `Ke-hoach-giao-dien-server.md`) xen vào khi chủ dự án giao; sau G1-A2 thay dữ liệu mẫu bằng UseCase thật.

**Quản lý theo site (2026-11-27 → 2026-12-04, `Ke-hoach-quan-ly-site.md`):** GD-05a…j xong trên `main` (`922636d` … `5f79d77`) — giao diện kiểu web admin VMS Pro
(Tổng quan thẻ site, Bảng điều khiển, trang Site, site Local mặc định, ARM / DISARM theo site), CSDL thử `cmsnext_local`; chờ Codex review.
ARM theo site đã lưu nhưng chưa tác động luật — G1-A4 phải dựng `RuleContext` từ `IArmStateStore`.

## 7. Giai đoạn 2 — nhóm việc (chia phiếu khi bắt đầu)

- Thông báo qua outbox: SMS (modem GSM), Email, Zalo, có thử lại.
- Media: VMS Pro / VMS Core, clip báo động, xem video trong WPF (mpv). **Cấu hình + trạng thái camera làm trước: CAM-01…07 (`Ke-hoach-camera.md`, duyệt 2026-11-24).**
- Báo cáo, nhật ký kiểm toán, thống kê báo nhầm.
- Sơ đồ ảnh, vị trí vùng, hàng rào, bản đồ GIS (giao diện Server và WPF, bộ vẽ dùng chung) — `Ke-hoach-ban-do.md` (MAP-01…06), `Ke-hoach-ban-do-gis.md` (GIS-01…05, MAP-07, TB-09 / TB-10).
- Dọn dữ liệu, sao lưu, tự giám sát (sự kiện hệ thống).
- Bộ cài Inno Setup: Server + PostgreSQL kèm theo + Desktop, nâng cấp có sao lưu trước.
- Migrator từ CSDL CMS cũ (`monitoringdb` / `MONITORINGDB`, cần Q12) — thay adapter đọc tạm `Server/Legacy/`.
- Thẻ/đầu đọc, bảng LED, REST tương thích, BDTT, MQTT ngoài — **chỉ phần khách cần** (Q8, Q9).

## 8. Giai đoạn 3–5

- **GĐ3:** mỗi driver một phiếu (adapter driver cũ hoặc viết mới); mỗi driver cần thiết bị thật + 72 giờ.
- **GĐ4:** web (Node.js) và app (Flutter); hợp đồng chung là OpenAPI + mã lỗi.
- **GĐ5:** thiết kế riêng khi có quyết định mô hình ARC.

## 8b. Liên kết server (LK) — `Ke-hoach-lien-ket-server.md`, ADR 0008

Khác GĐ5 (ARC). Phiếu viết khi được giao, sau Codex review kế hoạch.

| Mã | Việc | Phụ thuộc |
|---|---|---|
| LK-01 | Nền: revision kênh, ServerId / epoch, `security_version`, nhật ký thêm trường actor | — |
| LK-02 | `/federation/v1`, thêm site từ xa, chỉ xem | LK-01, G1-A6, D4 |
| LK-03 | Nhận / đóng / tiếp quản báo động | LK-02 |
| LK-04 | ARM / DISARM, điều khiển | LK-03, G1-A5 |
| LK-05 | Sửa cấu hình từ xa | LK-04 |
| LK-06 | Thông báo từ trung tâm | LK-03, kênh thông báo GĐ2 |

## 9. Quyết định cần chủ dự án chốt

| Mã | Quyết định | Đề xuất | Chặn |
|---|---|---|---|
| D1 | Duyệt sửa theo tự review khung | Duyệt | G0 |
| D2 | Tài khoản Claude thứ hai | ~~Cùng một máy, 2 worktree~~ — **2026-11-21: bỏ chia hai luồng**, chủ dự án tự phân việc | — |
| D3 | Claude commit thế nào | ~~Chỉ trên `lane/a`, `lane/b`~~ — **2026-11-21: chỉ khi chủ dự án yêu cầu**, trên nhánh hiện tại, không push (`CLAUDE.md`) | — |
| D4 | Cổng chính thức + HTTPS của Server; Server nghe LAN hay chỉ localhost khi cài "Chuẩn" | Chốt trước G1-A6 | G1-A6, bộ cài |
| D5 | CSDL thử trên PostgreSQL 18 của máy dev | **Đã làm 2026-11-21:** `cmsnext` (dev), `cmsnext_test_a` (test) | — |
| D6 | Bàn thử ADAM-6060: thiết bị, IP, cổng, khi nào có | — | G1-B1, G1-B3 |
| D7 | Q3: xử lý tuần tự theo site (SiteProcessor) | Đồng ý | G1-A4 |
| D8 | Kết nối thiết bị thật | **2026-12-05 chủ dự án chốt: tạm dừng** tới khi có thiết bị thật — không làm tiếp driver / Device Gateway, không chạy với ADAM thật (G1-B1 phần đối chiếu thiết bị, G1-B3, G1-E2E). Tập trung hoàn thiện giao diện và tính năng khác; tính năng cần tín hiệu thiết bị thì dùng nguồn mẫu / driver giả | G1-B3, G1-E2E |
