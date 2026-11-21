# Kế hoạch: CMS Alarm Next — Giai đoạn 0 (khung repo + thử nghiệm rủi ro)

> Ngày: 2026-11-20 · Trạng thái: **chờ chủ dự án duyệt**
> Căn cứ: [Tu-van-CMS-Next-kien-truc.md](Tu-van-CMS-Next-kien-truc.md) (mục 8 — quyết định đã chốt).
> Sau khi repo mới được tạo, tệp này và tệp tư vấn được **chép** sang `cms-alarm-next/docs/`; bản trong repo cũ giữ làm lịch sử.

> **Ưu tiên hiện tại (chủ dự án, 2026-11-20): chỉ dựng cấu trúc dự án, chưa triển khai chi tiết.**
> Bước làm ngay = **Việc A**, nội dung chi tiết theo [Cau-truc-du-an-cms-alarm-next.md](../Cau-truc-du-an-cms-alarm-next.md) (thay cho danh sách project ở Việc A bên dưới).
> Việc B (thử ADAM-6060), C (video web), D (kịch bản nghiệp vụ) **hoãn** — giữ nguyên nội dung để làm khi chủ dự án yêu cầu.
> **Đổi tên (2026-11-20):** Server kết nối trực tiếp ADAM, không có Edge tách riêng → `Edge.*` = `DeviceGateway.*`, `EdgeProbe` = `DeviceProbe`;
> phương án B (Edge `net48`) và multi-target `net48` không còn áp dụng — driver cũ chỉ thử trên `net10.0-windows`.

---

## 1. Mục tiêu

Giai đoạn 0 **không làm nghiệp vụ**. Chỉ trả lời 3 câu hỏi quyết định hướng đi, và dựng khung để giai đoạn 1 bắt đầu được:

| # | Câu hỏi | Kết quả cần có |
|---|---|---|
| Q1 | Edge chạy **.NET 10** với DLL SilverSea có ổn định không, hay phải dùng **.NET 4.8**? | Số liệu chạy 72 giờ trên thiết bị thật, **cùng một mã** chạy trên cả hai runtime → chốt phương án A hoặc B |
| Q2 | Web phát được video camera qua **VMS Core** không, độ trễ bao nhiêu, H.265 thế nào? | Trang thử phát 4 luồng, bảng đo độ trễ/CPU → chốt WebRTC / HTTP-FLV / HLS |
| Q3 | Hành vi xử lý sự kiện của CMS hiện tại là gì, chính xác tới từng trường hợp? | Tài liệu kịch bản nghiệp vụ, làm đầu vào cho rule engine giai đoạn 1 |

## 2. Phạm vi

**Trong phạm vi:**
- Tạo repo `D:\My Projects\Github\cms-alarm-next` (git init cục bộ, **không push**, không tạo remote).
- Khung solution build được, có test chạy được.
- Chương trình thử driver (`EdgeProbe`) + chạy dài trên thiết bị thật.
- Trang thử phát video từ VMS Core.
- Tài liệu kịch bản nghiệp vụ từ code hiện tại.

**Ngoài phạm vi:** Server, CSDL, MQTT, rule engine, web thật, app mobile, bộ cài, sửa repo `cms_alarm_x64` (chỉ đọc).

**CSDL:** đã chốt **chỉ PostgreSQL** (tư vấn mục 8, quyết định 7). Giai đoạn 0 chưa tạo schema; giai đoạn 1 thiết kế schema
PostgreSQL thuần (không lớp đa CSDL), test tích hợp chạy trên PostgreSQL 18 cục bộ của máy dev.

## 3. Các việc

### Việc A — Khung repo (Claude, ~1 ngày)

Tệp tạo mới trong `cms-alarm-next/`:

```
.gitignore  .gitattributes (*.cs/*.csproj/*.sln/*.props eol=crlf)  .editorconfig
global.json                      (khoá SDK 10.0.x đang có trên máy: 10.0.401)
Directory.Build.props            (Nullable=enable, LangVersion=latest, TreatWarningsAsErrors cho project net10,
                                  Version 0.0.1, Company SilverSea Software)
Directory.Packages.props         (Central Package Management)
CmsAlarmNext.sln
build.ps1                        (restore + build + test; in lỗi rõ ràng)
CLAUDE.md, AGENTS.md             (quy tắc riêng bản mới; chép phần quy trình Claude↔Codex từ repo cũ, KHÔNG chép gotcha WinForms)
docs/README.md, docs/reviews/README.md, docs/tasks/README.md   (chép khung từ repo cũ)
lib/silversea/                   SilverSea.IODeviceX64.dll, SilverSea.SocketsX64.dll, Advantech.Adam.dll,
                                 Advantech.Common.dll + README.md (nguồn, phiên bản, ngày chép, ghi chú độc quyền)
src/Contracts/CmsAlarmNext.Edge.Contracts/          netstandard2.0  — để trống + 1 kiểu mẫu (EventCode)
src/Edge/CmsAlarmNext.Edge.Abstractions/            netstandard2.0  — IDeviceDriver, DriverSignal, DeviceCommand, CommandResult
src/Edge/CmsAlarmNext.Edge.Drivers.Legacy/          net48;net10.0-windows (x64) — LegacyDeviceSourceAdapter
src/Tools/CmsAlarmNext.EdgeProbe/                   net48;net10.0-windows (x64) — chương trình thử (việc B)
tests/CmsAlarmNext.Edge.Tests/                      net10.0-windows — xUnit
```

- `lib/silversea` có DLL độc quyền → repo phải là **private**. Push lên đâu là quyết định của chủ dự án (không làm trong giai đoạn này).
- Project Server/Domain/Web **chưa tạo** (tránh khung rỗng phải sửa lại khi thiết kế giai đoạn 1).

**Kiểm tra:** `.\build.ps1` build sạch cả 2 target, `dotnet test` chạy; `git status` sạch sau build (gitignore đúng);
`git ls-files --eol` cho thấy `.cs` là CRLF.

### Việc B — Thử driver trên thiết bị thật (Claude viết + chủ dự án chạy với thiết bị, ~1 tuần gồm 72 giờ chạy)

#### B1. Hợp đồng driver và adapter (Claude)

`IDeviceDriver` như mục 3.3 tài liệu tư vấn (bản tối giản cho thử nghiệm):

```csharp
public interface IDeviceDriver : IDisposable
{
    string DriverKey { get; }                         // "adam60xx", "vhb", "korenix6550"...
    bool IsConnected { get; }
    bool Connect(ConnectionSettings settings);        // đồng bộ: driver cũ là đồng bộ, bọc async để ở giai đoạn 1
    void Start(IReadOnlyList<NodeSettings> nodes);
    void Stop();
    bool TrySetOutput(int nodeId, int index, bool on);
    event EventHandler<DriverSignal> Signal;          // snapshot DI/DO của một node + thời điểm
    event EventHandler<DriverError> Error;
}
```

`LegacyDeviceSourceAdapter : IDeviceDriver` — bọc `IDeviceSource`, áp dụng các bài học từ `Line.cs`:
- giữ handler `NewStateEvent`/`NewErrorEvent` trong field, gỡ trước khi `Disconnect`;
- chỉ `StopPooling`/`Disconnect` khi đã từng `Connect` (Adam60xx ném NRE nếu chưa Connect);
- callback từ driver **không xử lý gì nặng**: chép mảng rồi đẩy vào `Channel<T>` (không block luồng driver, không throw ra ngoài);
- bảng đăng ký `driverKey → Func<IDeviceSource>` thay cho chuỗi `if (deviceType == N)`.

Unit test (không cần thiết bị): driver giả `FakeDeviceSource` kiểm tra adapter: đăng ký/gỡ event, không gọi Disconnect khi chưa Connect,
exception trong handler không lọt ra luồng driver, registry trả đúng loại.

#### B2. Chương trình `EdgeProbe` (Claude)

Ứng dụng console, đọc `probe.json` (danh sách kết nối: driverKey, địa chỉ/COM, cổng/baud, node + model, chu kỳ poll). Chạy được cả hai bản
`net48` và `net10.0-windows` từ **cùng một mã**. Chức năng:

| Chức năng | Chi tiết |
|---|---|
| Kết nối + polling | Như `Line.Start()`; mất kết nối → thử lại có backoff 1→2→4→…→30 giây, không vô hạn nhanh |
| Phát hiện thay đổi | So snapshot trước/sau theo từng kênh, ghi `thời điểm nhận, node, kênh, giá trị cũ → mới` |
| Đo đạc (CSV mỗi 60 giây) | số snapshot/giây theo node, số lần mất/kết nối lại, thời gian tới khi kết nối lại, số exception, `WorkingSet`, `PrivateBytes`, số handle, số thread, GC (bản net10) |
| Ghi log | tệp log xoay vòng theo ngày; exception kèm driverKey/địa chỉ/node |
| Lệnh output | **mặc định TẮT**. Chỉ khi chạy `--allow-output` và gõ lệnh tay `out <node> <kênh> on|off`; ghi log trước/sau, đọc lại trạng thái DO để xác nhận |
| Dừng | Ctrl+C → Stop/Disconnect sạch, in tổng kết |

#### B3. Chạy thử (chủ dự án chuẩn bị thiết bị; Claude hướng dẫn và đọc kết quả)

**Thiết bị: tập trung Advantech ADAM-6060** (chủ dự án chốt 2026-11-20). Các thiết bị khác (Adam40xx, VHB, Korenix…) để sau.

Thông số đã kiểm qua driver trên .NET 8 và .NET 10 (không kết nối, 2026-11-20): driver `Adam60xx` trong `SilverSea.IODeviceX64`,
`GetDeviceChanelInfo("Adam6060")` → **6 DI, 6 DO** (relay); `Adam6060W` giống hệt; `PoolingInterval` mặc định **300 ms**.
Cấu hình như bản cũ: Line `CommunicationType = 1` (TCP/IP), `comPort` = IP, `baudRate` = cổng (Modbus TCP, thường 502 — xác nhận theo thiết bị thật).

Bàn thử: 1 bộ ADAM-6060 riêng, **không** phải bộ đang được CMS hiện tại kết nối (hai chương trình cùng poll làm sai số liệu so sánh).
Đầu vào nối công tắc/nút nhấn thử; relay **không** nối còi/khoá thật. Relay có tuổi thọ đóng cắt giới hạn → chỉ bật/tắt bằng tay, không chạy vòng lặp đóng cắt.

| Bước | Nội dung | Thời lượng |
|---|---|---|
| 1 | Bản net10: kết nối, kích lần lượt 6 DI (mỗi kênh 10 lần, ghi số lần), bật/tắt lần lượt 6 relay và đọc lại DO | 1–2 giờ |
| 2 | Thử sự cố: rút cáp mạng 1 phút rồi cắm lại (5 lần); tắt/bật nguồn ADAM (3 lần); cấu hình IP sai → đúng; khởi động lại switch | 1 giờ |
| 3 | Chạy dài **72 giờ bản net10**; trong thời gian đó kích DI ngẫu nhiên bằng tay vài lần/ngày và ghi lại để đối chiếu | 72 giờ |
| 4 | Bản net48 chạy lại bước 1–2 (đối chứng); nếu bước 3 lỗi thì chạy dài cả net48 | 1–2 giờ (+72 giờ nếu cần) |
| 5 | Đo độ trễ: kích DI và bấm phím đánh dấu trên máy chạy probe cùng lúc (hoặc nối DO→DI: bật relay, đo thời gian tới khi DI đổi) | 30 phút |

Bước 5 nối dây DO1→DI1 (cùng bộ ADAM) cho phép đo độ trễ khép vòng tự động: `EdgeProbe` bật relay, ghi thời điểm, chờ DI1 đổi. Chỉ chạy
khi có `--allow-output`, tối đa 20 lần (giới hạn đóng cắt relay).

**Tiêu chí chọn phương án A (Edge .NET 10):**
1. Không có exception chưa xử lý / tiến trình không chết trong 72 giờ.
2. Mất kết nối → tự kết nối lại ≤ 30 giây sau khi thiết bị trở lại, ở mọi lần thử bước 2.
3. Bộ nhớ (PrivateBytes), handle, thread **không tăng dần**: sau giờ đầu, chênh lệch ≤ 10% và không có xu hướng tăng tuyến tính.
4. Mọi lần đổi input bằng tay đều được ghi nhận (đối chiếu với số lần thao tác), độ trễ ≤ 1 chu kỳ poll + 500 ms.
5. Output bật/tắt đúng, đọc lại trạng thái khớp.
6. Kết quả bản net10 không kém bản net48 ở bước 1–2.

Không đạt tiêu chí nào → ghi rõ driver nào, lỗi gì → chọn **phương án B** (Edge net48) cho driver đó hoặc toàn bộ Edge,
hoặc đề xuất viết lại driver (Adam trước). Quyết định do chủ dự án chốt dựa trên báo cáo.

**Thiết bị chưa thử** (Adam40xx/COM, VHB, Korenix, Lilin, Soyal, Yotta, EBYTE, Genio, Redscan…): báo cáo ghi rõ *chưa kiểm*.
Kết luận A/B ở giai đoạn 0 **chỉ có giá trị cho ADAM-6060**; driver COM (`System.IO.Ports`) phải thử riêng trước khi dùng .NET 10 cho nó.

#### B4. (Tuỳ chọn — cần duyệt riêng) Driver Modbus TCP viết mới cho ADAM-6060

ADAM-6060 dùng Modbus TCP chuẩn → viết driver .NET thuần (~300 dòng, không DLL đóng) là rẻ nhất trong các thiết bị. Nếu duyệt:
thêm `CmsAlarmNext.Edge.Drivers.Adam` (netstandard2.0) cài `IDeviceDriver`, `EdgeProbe` chạy được driver cũ **hoặc** driver mới cùng kịch bản B3
→ có số liệu so sánh trực tiếp cho phương án C. **Trước khi viết:** đối chiếu bảng địa chỉ Modbus (coil/register của DI, DO) trong tài liệu
ADAM-6000 của Advantech với giá trị driver cũ đọc được trên thiết bị thật — không đoán địa chỉ. Không chạy B4 đồng thời với driver cũ trên cùng thiết bị.

### Việc C — Thử phát video qua VMS Core (Claude, ~2–3 ngày)

**Đã kiểm (2026-11-20):** `vmscore\config.ini.original` có mục `[rtc]` → VMS Core được biên dịch có WebRTC, nhưng **cổng rtc = 0
(tắt)**; `[protocol] enable_hls=1`, `enable_fmp4=0`, `enable_ts=0`; HTTP cổng 30248. Cấu hình kiểu ZLMediaKit.

Cách làm — chạy **bản VMS Core riêng** chép sang thư mục thử (không đụng `vmscore` của CMS, không dừng tiến trình đang chạy):
1. Chép thư mục `vmscore` sang `cms-alarm-next/spikes/video/vmscore-test/` (không commit exe/DLL — gitignore), sửa `config.ini`
   bản chép: bật cổng rtc, bật `enable_fmp4`/`enable_ts`, đổi mọi cổng sang dải riêng để không trùng VMS Core đang chạy.
   *Lưu ý gotcha 18:* Core hiện chỉ chạy **một phiên** trên một phiên Windows (mutex) → phải chạy thử khi CMS/VMS Pro trên máy thử đã tắt,
   hoặc trên máy khác. Hỏi chủ dự án trước khi chạy.
2. Thêm 1–4 camera thử (H.264 và H.265) bằng API `addStreamProxy`.
3. Trang `spikes/video/index.html` thử 3 cách phát: **WebRTC** (WHEP/API play của Core), **HTTP-FLV / fMP4** (mpegts.js), **HLS** (hls.js).

**Đo và ghi:** độ trễ đầu-cuối (đồng hồ trên khung hình so với đồng hồ máy), thời gian ra hình đầu tiên, CPU trình duyệt + Core với 4 luồng,
H.265 phát được hay không trên Chrome/Edge (máy có/không có GPU), mất mạng 10 giây có tự phát lại không.

**Tiêu chí:** có ít nhất một cách đạt độ trễ ≤ 1 giây cho H.264 và 4 luồng cùng lúc ổn định. H.265 không phát được trên trình duyệt →
ghi phương án (Core chuyển mã sang H.264 cho luồng phụ, hoặc vỏ desktop phát bằng mpv) để chủ dự án chọn.

### Việc D — Kịch bản nghiệp vụ từ code hiện tại (Claude, ~2 ngày, chỉ đọc repo cũ)

Tệp `docs/Kich-ban-nghiep-vu-CMS-hien-tai.md`, mỗi kịch bản dạng **Cho trước / Khi / Thì**, kèm trích dẫn `tệp:dòng` trong repo cũ:
- lần đọc nền sau khởi động (`ApplyStartupBaseline`), vùng đang mở lúc khởi động;
- input đổi trạng thái khi ARM / DISARM; `Deactive`, bypass (`IsReadyForAlarm`); `NormalState` đảo;
- ưu tiên nhiều luật trên một input (`AlarmPriorityComparer`), `RearmInterval`, `AlarmSchedule`;
- output: bật theo luật, tự tắt còi (`enableAutoCloseSiren`, `sirenActiveTime`), `KeepOutputState`, quyền đổi bằng thẻ (`ControlByCard`);
- giữ báo động hàng rào (`NotifyFenceAlarm`, `mapFlashingTime`), xóa khi Disarm;
- trạng thái kết nối thiết bị (`IsConnected`/`IsRunning`) và cách hiển thị;
- OEM `ICT` (chỉ ghi sự kiện khi input có luật);
- các điểm **lỗi/thiếu** sẽ không mang sang (MAX(ID)+1, ARM toàn hệ thống, xử lý trên UI thread…).

Kịch bản không rõ từ code → đánh dấu **[Cần hỏi]**, không đoán. Giai đoạn 1 chuyển các kịch bản này thành test cho rule engine.

## 4. Thứ tự và thời gian

```
Tuần 1:  A (ngày 1) ─► B1+B2 (ngày 2–3) ─► B3 bước 1–2 với chủ dự án ─► bắt đầu chạy 72 giờ
         D chạy song song (chỉ đọc, không chung tệp với A/B)
Tuần 2:  C (trong lúc chờ 72 giờ) ─► đọc kết quả B3 ─► báo cáo giai đoạn 0 ─► Codex review ─► chốt A/B + cách phát video
```

## 5. Báo cáo kết thúc giai đoạn 0

`docs/Bao-cao-giai-doan-0.md` trong repo mới: kết quả Q1/Q2/Q3, số liệu thô (CSV, log) đính kèm trong `spikes/`,
đề xuất phương án Edge và phát video, những gì chưa kiểm được, rủi ro mới phát hiện. Kèm review Codex theo `docs/reviews/README.md`.

## 6. Điều không làm / bẫy

- **Không sửa** `cms_alarm_x64` (trừ thư mục `docs/` chứa tài liệu này). Không dừng `CMSAlarm.exe`, VMS Core hay VMS Pro đang chạy.
- **Không** kết nối EdgeProbe vào thiết bị đang được CMS hiện tại dùng ở công trình thật. Không bật output nối còi/khoá thật.
- Không commit, không push; không tạo remote. DLL SilverSea chỉ nằm trong repo private.
- Không ghi mật khẩu thiết bị/camera thật vào `probe.json` được commit — dùng `probe.local.json` (gitignore) cho giá trị thật.
- `NewStateEvent` chạy trên luồng driver: không xử lý nặng, không throw ra ngoài; giữ tham chiếu delegate.
- DLL net45 trên .NET 10 chỉ lộ lỗi tương thích **lúc chạy** — "nạp được" không có nghĩa là "chạy được"; chỉ kết luận theo số liệu B3.
- Bản net48 của EdgeProbe: không dùng cú pháp/API mới hơn C# 7.3 trong mã dùng chung, hoặc khai báo `LangVersion` + polyfill rõ ràng.

## 7. Cần chủ dự án chuẩn bị / xác nhận

1. Duyệt kế hoạch này.
2. Bàn thử ADAM-6060: 1 bộ ADAM-6060 riêng, IP/cổng Modbus, vài công tắc/nút nhấn cho DI, 1 dây nối DO1→DI1 cho bước đo độ trễ — có sẵn không, khi nào?
   Duyệt hay không việc tuỳ chọn B4 (driver Modbus viết mới).
3. Máy chạy thử 72 giờ (không tắt/không ngủ) và máy chạy thử VMS Core (trên đó CMS/VMS Pro phải tắt khi thử).
4. 2–4 camera thử (ít nhất một H.265) và link RTSP (đưa vào `probe.local.json`/cấu hình thử, không gửi qua chat nếu có mật khẩu thật).
