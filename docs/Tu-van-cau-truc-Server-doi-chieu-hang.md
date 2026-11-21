# Tư vấn cấu trúc Server — đối chiếu các hãng báo động / VMS

> Ngày: 2026-11-20 · Trạng thái: **tư vấn, chờ chủ dự án duyệt**
> Bổ sung cho [Cau-truc-Server-chi-tiet.md](Cau-truc-Server-chi-tiet.md): giải thích **vì sao** cấu trúc như vậy, dựa trên cách các hãng lớn làm.
> Nguồn hãng là tài liệu công khai (datasheet, hướng dẫn quản trị, bài viết) — mức chi tiết khác nhau giữa các hãng, ghi rõ ở cuối.

---

## 1. Các hãng tổ chức server như thế nào

| Hãng / sản phẩm | Cách chia server | Ghi chú đáng học |
|---|---|---|
| **Genetec Security Center** (VMS + kiểm soát ra vào + báo động) | Chia theo **vai trò (role)**: *Directory* (danh mục cấu hình, mọi role liên lạc qua nó), *Archiver* (ghi hình — **thành phần duy nhất** nói chuyện trực tiếp với camera), *Access Manager* (bộ điều khiển cửa), *Intrusion Manager* (tủ báo động: nghe sự kiện, báo trực tiếp, ghi CSDL). Hệ nhỏ chạy nhiều role trên một máy, hệ lớn tách máy; nhiều role có failover | Access Manager giữ cho bộ điều khiển **tự ra quyết định được khi mất kết nối** |
| **Milestone XProtect** (VMS) | *Management server* (cấu hình, xác thực, luật), *Recording server* (giao tiếp + ghi + **xử lý sự kiện của thiết bị, kể cả module I/O**), *Event server* (báo động, sự kiện, bản đồ, tích hợp ngoài qua MIP SDK), *Log server*; có failover recording server và failover management/event server | Thiết bị I/O được coi như thiết bị của recording server — cùng tầng "giao tiếp thiết bị" |
| **Bosch BIS** (tích hợp toà nhà) | Gói cơ bản + các **Engine** (Automation: báo động xâm nhập/cháy; Access; Video; Security). Hệ thống con nối qua **OPC server (driver) cài được trên bất kỳ máy nào trong mạng**; nhiều BIS hợp tác thành hệ đa server | Gói quản lý báo động riêng: phân phối tin, **kịch bản leo thang**, kế hoạch hành động, sơ đồ vị trí |
| **Hikvision HikCentral Professional** | *System Management Service* (có chế độ dự phòng nóng), dịch vụ dữ liệu ứng dụng, *Streaming Service* tách riêng (bản mới chạy cụm) | Luồng video tách khỏi quản lý — giống VMS Core của SilverSea |
| **Bold Manitou** (phần mềm trung tâm giám sát — ARC) | Lõi tự động hoá + nhiều module gắn thêm (video, access, GPS…); tích hợp bộ thu tín hiệu (receiver) như SG-System 5; bản cloud tách *phần mềm* và *receiver* | Dự phòng là yêu cầu bắt buộc của ngành (thiết kế quanh UL 827), có gói khôi phục thảm hoạ |
| **Tiêu chuẩn UL 1981** (phần mềm trung tâm giám sát) | Quy định thời gian tối đa từ lúc **receiver chuyển tín hiệu** tới khi **trực ban thấy được** (mục 14.3); yêu cầu về màn hình trực ban và xử lý tín hiệu | Phần mềm phải tự giám sát và báo lỗi cho trực ban |

## 2. Năm nguyên tắc chung rút ra — và cách bản mới áp dụng

### Nguyên tắc 1 — Chia theo **vai trò**, không theo máy

Mọi hãng đều chia chức năng thành vai trò độc lập (cấu hình / giao tiếp thiết bị / sự kiện-báo động / luồng media / ghi log).
Hệ nhỏ gộp vai trò trên một máy, hệ lớn tách máy — **ranh giới vai trò giữ nguyên, chỉ đổi nơi chạy**.

**Áp dụng:** một tiến trình Server nhưng chia 6 vai trò (mục 3), đúng mô hình Genetec "nhiều role trên một máy" cho hệ nhỏ.
Server kết nối trực tiếp thiết bị (đã chốt 2026-11-20) — không tách vai trò nào ra máy khác trong phạm vi hiện tại.

**Vì sao không chia nhiều tiến trình ngay như các hãng:** họ phục vụ hàng nghìn camera, nhiều máy chủ, đội vận hành chuyên nghiệp.
Khách của CMS chủ yếu on-prem một máy; nhiều tiến trình = nhiều thứ cài đặt, giám sát, nâng cấp. Giữ ranh giới trong code là đủ để tách sau.

### Nguyên tắc 2 — **Chỉ một thành phần** nói chuyện với thiết bị

Genetec: Archiver là thành phần duy nhất nói chuyện với camera; Milestone: recording server lo giao tiếp thiết bị, kể cả I/O.

**Bản cũ vi phạm:** ADAM được gọi từ `Line` trên Server, Client gửi lệnh qua REST cổng 6001, form cấu hình tự tạo đối tượng driver để
tra số kênh (`GetDeviceChanelInfo`), driver RISCO có API riêng gọi thẳng từ form giám sát.

**Áp dụng:** chỉ vai trò Device Gateway giữ kết nối và gọi driver. Mọi nơi khác (API, rule engine, WPF) gửi **lệnh có commandId**
qua interface `IDeviceCommandSender`. Lợi ích: không còn hai phiên cùng mở một thiết bị (RISCO chỉ cho 1 phiên, cổng COM độc quyền), mọi lệnh có log và kết quả.

### Nguyên tắc 3 — Driver là **lớp cắm thêm** theo chuẩn chung

Bosch nối hệ thống con qua OPC server (driver) chạy được ở bất kỳ máy nào; Milestone có MIP SDK; Manitou có hàng chục module gắn thêm.

**Áp dụng:** `DeviceGateway.Abstractions` = SDK driver (`IDeviceDriver` + **hồ sơ thiết bị**). Thêm hãng mới = thêm driver + tệp hồ sơ, không sửa lõi.
(Bosch cho đặt driver ở máy khác; bản mới không làm vì Server kết nối trực tiếp thiết bị.)

**Điều chỉnh từ review:** tín hiệu driver không chỉ là mảng DI/DO. Cần 3 loại: `PointSnapshot` (IO thô: ADAM, Korenix),
`PanelEvent` (tủ báo động: RISCO, Genio — có partition, user, mã sự kiện), `Telemetry` (radar Redscan có toạ độ, cảm biến không dây có pin/sóng).

### Nguyên tắc 4 — Quản lý báo động là **vai trò riêng**, có kịch bản và leo thang

Bosch có gói quản lý báo động riêng (phân phối tin, leo thang, kế hoạch hành động, sơ đồ); Milestone có Event server; ngành ARC tách rõ
*tín hiệu* (signal) → *sự kiện* → *báo động cần xử lý*.

**Áp dụng:** vai trò **Event & Alarm** (Ingest → SiteProcessor → RuleEngine → Alarm) tách khỏi vai trò **Notification** (outbox).
Vì sao tách: gửi SMS/Zalo chậm hoặc lỗi **không được làm chậm** việc báo động hiện lên màn hình trực ban (bản cũ gửi tuần tự trong cùng hàm).

### Nguyên tắc 5 — **Tự giám sát + dự phòng** là yêu cầu, không phải tính năng thêm

UL 1981 quy định thời gian từ nhận tín hiệu tới khi trực ban thấy; các hãng đều có failover theo vai trò (Genetec, Milestone),
dự phòng nóng (HikCentral), khôi phục thảm hoạ (Manitou).

**Áp dụng ngay từ khung (rẻ khi làm sớm, đắt khi làm muộn):**
- **Ngân sách độ trễ**: thiết bị đổi trạng thái → hiện trên WPF. Đo ở từng chặng (driver, ingest, rule, SignalR) và ghi vào log/metrics.
  Mục tiêu đề xuất ≤ 2 giây — **cần đo trên ADAM-6060 thật để chốt**.
- **Giám sát chính hệ thống**: độ dài hàng đợi SiteProcessor, outbox tồn đọng, worker ngừng chạy → tự sinh **sự kiện hệ thống**
  vào chính hàng đợi báo động (trực ban phải thấy, không chỉ nằm trong log).
- **Giám sát máy trực**: WPF giữ heartbeat SignalR; địa điểm không còn máy trực nào kết nối → leo thang (push/SMS cho trưởng ca).
- **Dữ liệu trạng thái nằm trong CSDL**, bộ nhớ chỉ là cache dựng lại được → sau này chạy Server dự phòng nóng không phải viết lại.

## 3. Cấu trúc Server đề xuất theo vai trò

```
CmsAlarmNext.Server  (một tiến trình — 6 vai trò, mỗi vai trò tách được khi cần)
│
├─ [1] Directory          cấu hình: khách hàng, địa điểm, khu vực, thiết bị, vùng, người dùng, license       (≈ Genetec Directory / Milestone Management)
├─ [2] Device Gateway     kết nối trực tiếp ADAM, driver, phát hiện thay đổi, lệnh                           (≈ Archiver/Access Manager / Recording server / OPC server)
├─ [3] Event & Alarm      ingest, SiteProcessor, rule, vụ báo động, ARM/DISARM, giám sát kết nối, leo thang   (≈ Intrusion Manager + Event server / gói Alarm Management)
├─ [4] Notification & Integration   outbox: SMS, Email, Zalo, push; MQTT ngoài, BDTT, REST tương thích bản cũ, bảng LED, điều khiển đèn
├─ [5] Media              VMS Pro / VMS Core: camera, clip báo động, link luồng cho WPF                        (≈ Streaming service / Archiver)
└─ [6] Client Gateway     REST + SignalR cho WPF, web BFF, app Flutter; xác thực, phân quyền
```

Ánh xạ sang project (phương án B — 3 project + Device Gateway):

| Vai trò | `Core` (thuần) | `Infrastructure` | `Server` (host) | `DeviceGateway.*` |
|---|---|---|---|---|
| Directory | Sites, Devices (cấu hình), Zones, Identity, Licensing | EF Core, repository | Endpoints | — |
| Device Gateway | `Ports/IDeviceCommandSender` | — | `DeviceGatewayHostedService` | `DeviceGateway.Core`, `DeviceGateway.Drivers.*` |
| Event & Alarm | RuleEngine, Alarm, Arming, Events | event store (partition), queries | Workers: Ingest, SiteProcessor, Supervision, Escalation, Schedule | — |
| Notification & Integration | NotificationPolicy, Credentials (thẻ) | Outbox, SMS/Zalo/Email/Push, MQTT ngoài, BDTT, REST cũ | OutboxDispatcher | Driver bảng LED, đầu đọc thẻ |
| Media | Camera, ClipRequest | VmsProClient, VmsCoreClient | VmsCore process manager | — |
| Client Gateway | quyền (fail-closed) | Token, SignalR publisher | Endpoints, Hubs | — |

Quy tắc: vai trò gọi nhau **qua interface trong Core hoặc qua hàng đợi**, không truy cập bảng của nhau. Nhờ vậy tách một vai trò ra tiến trình
riêng (nếu sau này cần, ví dụ Media → máy VMS) chỉ thay phần cài đặt interface.

## 4. Những gì **không** học theo các hãng (có chủ đích)

| Không làm | Lý do |
|---|---|
| Nhiều CSDL theo vai trò (Milestone: SQL cho management, event, log) | Một PostgreSQL đủ cho quy mô khách CMS; dùng partition cho bảng sự kiện lớn |
| Liên hợp nhiều hệ (Milestone Federated, BIS đa server) ngay từ đầu | Chưa có nhu cầu; mô hình Customer/Site đã mở đường |
| Failover tự động ở bản 1.0 | Cần 2 máy + cơ chế chọn máy chính; chỉ giữ thiết kế "trạng thái trong CSDL" để làm sau |
| Giao thức chuẩn OPC UA cho driver | Nặng so với IO đơn giản (ADAM là Modbus); hồ sơ thiết bị + `IDeviceDriver` đủ. Có thể thêm driver OPC UA như một driver bình thường |

## 5. Điểm thêm từ góc nhìn chuyên môn báo động

1. **Thiết bị IO không tự quyết**: Genetec cho bộ điều khiển cửa tự quyết khi mất kết nối; ADAM-6060 không làm được.
   Server kết nối trực tiếp nên mọi quyết định nằm ở Server — **Server dừng hoặc mất mạng tới ADAM = không có báo động trong khoảng đó**.
   Giảm thiểu: Server tự khởi động lại khi lỗi, giám sát kết nối từng ADAM, cân nhắc chế độ chốt (latch) đầu vào của ADAM (cần kiểm).
2. **Phát lại tín hiệu để kiểm thử**: lưu chuỗi tín hiệu thật từ ADAM-6060 (bàn thử) → phát lại vào pipeline trong test tích hợp.
   Đây là cách kiểm hồi quy rule engine mà không cần thiết bị.
3. **Đồng bộ thời gian**: sự kiện mang 2 mốc — giờ thiết bị (nếu thiết bị có) và giờ Server nhận; máy chủ bắt buộc NTP. Báo cáo, leo thang dùng giờ Server.
4. **Trực ban là người dùng quan trọng nhất**: hàng đợi báo động theo mức ưu tiên, âm thanh theo mức, một báo động chỉ một người giữ,
   mọi thao tác có dấu vết — đây là phần phân biệt phần mềm báo động với VMS thông thường.

## 6. Thay đổi so với tài liệu cấu trúc hiện có

1. Thêm khái niệm **6 vai trò** làm khung tổ chức (thay danh sách 12 module phẳng; module nằm trong vai trò).
2. Thêm module `Credentials`, `Integrations`, `Licensing` (từ review).
3. Mở rộng tín hiệu driver: `PointSnapshot` / `PanelEvent` / `Telemetry`.
4. Thêm tự giám sát: metrics độ trễ từng chặng, sự kiện hệ thống, giám sát máy trực.
5. ~~Hợp đồng Edge có chỗ cho "luật cục bộ"~~ — bỏ: Server kết nối trực tiếp thiết bị (chốt 2026-11-20).

Áp dụng các thay đổi này vào [Cau-truc-Server-chi-tiet.md](Cau-truc-Server-chi-tiet.md) sau khi chủ dự án chốt Q1–Q5 trong
[Review-ke-hoach-cms-alarm-next.md](Review-ke-hoach-cms-alarm-next.md).

---

## Nguồn tham khảo

Genetec:
- [Security Center architecture overview](https://techdocs.genetec.com/r/en-US/Security-Center-Administrator-Guide-5.13/Security-Center-architecture-overview)
- [About roles](https://techdocs.genetec.com/r/en-US/Security-Center-Administrator-Guide-5.13/About-roles)
- [About the Directory role](https://techdocs.genetec.com/r/en-US/Security-Center-Administrator-Guide-5.12/About-the-Directory-role)
- [About the Access Manager role](https://techdocs.genetec.com/r/en-US/Security-Center-Administrator-Guide-5.13/About-the-Access-Manager-role)
- [Dell reference architecture — Genetec main roles](https://infohub.delltechnologies.com/en-au/l/reference-architecture-dell-emc-storage-with-genetec-security-center-1/main-roles-7)
- [Genetec Security Center SaaS glossary (Intrusion Manager)](https://help.securitycentersaas.genetec.cloud/EN/GlossaryMap.html)
- [Bài viết bên thứ ba về cách bố trí role](https://tsglabs.pages.dev/genetec-security-center-architecture-roles-workstations/) — không phải tài liệu chính thức

Milestone:
- [Server components](https://doc.milestonesys.com/latest/en-US/wp_sysarch/server_components.htm)
- [System Architecture Document 2025 R2 (PDF)](https://doc.milestonesys.com/sysarch/pdf/2025r2/en-US/MilestoneXProtectVMSproducts_SystemArchitectureDocument_en-US.pdf)

Bosch:
- [BIS data sheet](https://cdn.commerce.boschsecurity.com/public/documents/BIS_Data_sheet_enUS_63055878283.pdf)
- [BIS Basic Package data sheet](https://cdn.commerce.boschsecurity.com/public/documents/BIS___Basic_Package__Data_sheet_enUS_102671905803.pdf)
- [BIS brochure](https://media.boschsecurity.com/fs/media/pb/images/products/management_software/new_products_1/release_of_bis/180725_brochure_bis_en_210x297_final.pdf)

Hikvision:
- [HikCentral Professional datasheet 2025](https://www.hikvision.com/content/dam/hikvision/en/support/regional-materials/peru/Datasheet_HikCentral-P_2025.pdf)
- [HikCentral Professional datasheet V2.2](https://us-legacy.hikvision.com/sites/default/files/data_sheet/hikcentral-professional_datasheet_v2.2_20211217.pdf)

Bold Manitou:
- [Manitou Cloud Services](https://www.boldgroup.com/alarm-monitoring-software/manitou-cloud-services/)
- [SG-System 5 tích hợp Manitou](https://news.thomasnet.com/fullstory/sg-system-5-integrates-with-manitou-central-station-software-from-bold-technologies-20058786)

Tiêu chuẩn:
- [Intertek — UL 1981 Central-Station Automation Systems](https://www.intertek.com/standards-updates/ul-1981-central-station-automation-systems)
- [UL 827 (ANSI webstore)](https://webstore.ansi.org/standards/ul/ul827ed2022)

**Giới hạn:** tài liệu Manitou và Bosch chủ yếu là tài liệu marketing/datasheet, không mô tả chi tiết kiến trúc bên trong;
nội dung UL 1981/UL 827 lấy từ bản tóm tắt, chưa đọc nguyên văn tiêu chuẩn.
