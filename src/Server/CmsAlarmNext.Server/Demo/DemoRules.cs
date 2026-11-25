using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.Notification.Model;
using CmsAlarmNext.Server.EventAlarm;
using CmsAlarmNext.Server.Notification;
using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Demo;

/// <summary>
/// Luật cảnh báo mẫu cho <c>--no-db</c> (LCB-05), dựng trên thiết bị / camera / người nhận mẫu. Có vài luật "Cần xem lại" (camera đã tháo, người đã nghỉ, thiết bị tắt) và nhiều đầu
/// vào để trống cho tab "Đầu vào chưa có luật". Chỉ là cấu hình trong bộ nhớ: không xử lý tín hiệu, không gửi, không điều khiển gì.
/// </summary>
internal static class DemoRules
{
    public static MemoryRuleStore CreateStore(IDeviceCatalog devices, ICameraCatalog cameras, MemoryContactStore contacts)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(cameras);
        ArgumentNullException.ThrowIfNull(contacts);

        // Nơi lưu trong bộ nhớ trả ngay
        var people = contacts.LoadAsync(CancellationToken.None).GetAwaiter().GetResult().Contacts.Values.ToList();
        var cameraByName = cameras.GetCameras().GroupBy(c => c.Settings.Name).ToDictionary(g => g.Key, g => g.First().Id);
        var usable = devices.GetDevices().Where(d => !d.Deleted && d.Settings.Enabled).Take(6).Select(d => d.Id).ToList();
        var disabled = devices.GetDevices().FirstOrDefault(d => !d.Deleted && !d.Settings.Enabled)?.Id;
        var channels = devices.GetChannels().ToLookup(c => c.DeviceId);
        var rules = new List<AlarmRuleRow>();
        var night = new ActiveTime(new TimeOnly(22, 0, 0), new TimeOnly(6, 0, 0));
        var shift = new ActiveTime(new TimeOnly(18, 0, 0), new TimeOnly(5, 30, 0));

        void Add(
            Guid deviceId, int index, string suffix = "", int priority = 0, bool enabled = true, ArmCondition condition = ArmCondition.WhenArmed, int rearm = AlarmRuleDraft.DefaultRearmSeconds,
            ActiveTime active = default, RuleActions? actions = null, string note = "")
        {
            if (channels[deviceId].FirstOrDefault(c => c.Kind == ChannelKind.DigitalInput && c.Index == index) is not { } channel)
            {
                return;
            }

            var device = devices.GetDevices().First(d => d.Id == deviceId).Settings.Name;
            var draft = RuleRules.Normalize(new AlarmRuleDraft(
                RuleRules.SuggestName(device, channel.Name + suffix, name => rules.Any(r => RuleRules.NameKey(r.Settings.Name) == RuleRules.NameKey(name))),
                new InputRef(deviceId, index), priority, enabled, condition, rearm, active, actions ?? RuleActions.None, note));
            rules.Add(new AlarmRuleRow(Guid.NewGuid(), 1, draft));
        }

        ValueList<Guid> Cameras(params string[] names) => names.Where(cameraByName.ContainsKey).Select(n => cameraByName[n]).ToValueList();
        RuleRecipient[] Person(string name, bool email = false, bool sms = false, bool zalo = false) =>
            people.FirstOrDefault(p => p.Settings.Name == name) is { } p ? [new RuleRecipient(p.Id, email, sms, zalo)] : [];

        var dayShift = Person("Trực ban ca ngày", email: true, sms: true, zalo: true);
        var nightShift = Person("Trực ban ca đêm", email: true, sms: true);
        var chief = Person("Trưởng kho", sms: true, zalo: true);
        for (var i = 0; i < usable.Count; i++)
        {
            var id = usable[i];
            var siren = new OutputRef(id, 0);
            Add(id, 0, priority: 3, active: i % 2 == 0 ? night : default,
                actions: RuleActions.None with { FlashMap = true, PlaySound = true, Cameras = Cameras("Cổng chính", "Sân sau"), Outputs = [siren], Recipients = [.. nightShift] });
            Add(id, 1, priority: 2, active: shift, actions: RuleActions.None with { PlaySound = true, Cameras = Cameras("Bãi xe"), Preset = 1 });
            Add(id, 4, priority: 4, condition: ArmCondition.Always, rearm: 1,
                actions: RuleActions.None with { FlashMap = true, PlaySound = true, Outputs = [siren, new OutputRef(id, 1)], OutputMinSeconds = 180, KeepOutputUntilNormal = true, Recipients = [.. dayShift, .. nightShift, .. chief] },
                note: "Nút khẩn: luôn báo, kể cả khi DISARM");
        }

        if (usable.Count > 2)
        {
            // Một đầu vào hai luật; luật tắt; luật chỉ ghi báo động
            Add(usable[0], 0, " ban ngày", priority: 1, active: new ActiveTime(new TimeOnly(6, 0, 1), new TimeOnly(21, 59, 59)), actions: RuleActions.None with { Recipients = [.. dayShift] });
            Add(usable[1], 2, enabled: false, rearm: 30, actions: RuleActions.None with { FlashMap = true }, note: "Tắt trong lúc sửa tường rào");
            Add(usable[2], 3);

            // Cần xem lại
            Add(usable[1], 5, priority: 1, condition: ArmCondition.Always, actions: RuleActions.None with { Cameras = Cameras("Camera đã tháo", "Cổng chính") });
            Add(usable[2], 5, actions: RuleActions.None with { Recipients = [.. Person("Nhân viên đã nghỉ", sms: true), .. Person("Kỹ thuật", email: true, sms: true)] });
        }

        if (disabled is { } off)
        {
            Add(off, 0, priority: 2, actions: RuleActions.None with { PlaySound = true });
        }

        return new MemoryRuleStore(RuleCatalogState.Create(rules));
    }
}
