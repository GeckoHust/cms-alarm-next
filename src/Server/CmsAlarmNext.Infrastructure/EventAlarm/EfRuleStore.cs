using System.Data;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.EventAlarm;

/// <summary>
/// Lưu luật cảnh báo vào PostgreSQL (LCB-03): <c>alarm_rules</c> và ba bảng con + dòng <c>audit_log</c> trong cùng giao dịch. Sửa / xoá chỉ khi luật còn đúng phiên bản lúc đọc
/// (0 dòng ⇒ nơi khác đã sửa, hoặc luật vừa mất theo kênh ⇒ huỷ cả giao dịch). Vi phạm ràng buộc đổi sang lỗi nghiệp vụ.
/// </summary>
public sealed class EfRuleStore : IRuleStore
{
    private readonly DbContextOptions<CmsDbContext> _contextOptions;
    private readonly TimeProvider _time;

    public EfRuleStore(DatabaseOptions options, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        // Giao dịch do code mở ⇒ không dùng chiến lược tự thử lại của EF (không tương thích giao dịch người dùng)
        _contextOptions = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<RuleCatalogState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_contextOptions);
        // Bốn bảng đọc trên cùng một ảnh chụp: không ghép luật với bảng con của lần sửa khác. Chỉ đọc ⇒ không cần commit
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken).ConfigureAwait(false);
        var rules = await db.AlarmRules.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var outputs = await db.AlarmRuleOutputs.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var cameras = await db.AlarmRuleCameras.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var recipients = await db.AlarmRuleRecipients.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var outputsOf = outputs.ToLookup(o => o.RuleId);
        var camerasOf = cameras.ToLookup(c => c.RuleId);
        var recipientsOf = recipients.ToLookup(r => r.RuleId);
        return RuleCatalogState.Create(rules.Select(r => ToRow(new RuleRows(r, [.. outputsOf[r.Id]], [.. camerasOf[r.Id]], [.. recipientsOf[r.Id]]))));
    }

    public async Task<RuleProblem?> SaveAsync(
        RuleChangeSet changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(audit);
        var now = _time.GetUtcNow();
        await using var db = new CmsDbContext(_contextOptions);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // 1. Xoá trước — nhả tên đang chiếm (unique); bảng con mất theo
            foreach (var rule in changes.Removed)
            {
                var rows = await db.AlarmRules.Where(e => e.Id == rule.Id && e.Revision == rule.Revision)
                    .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                if (rows == 0)
                {
                    return new RuleProblem(RuleIssue.ModifiedElsewhere);
                }
            }

            // 2. Sửa; bảng con thay nguyên khối kể cả khi không đổi: output đã mất theo kênh mà bản nhớ còn giữ thì khoá ngoại phải chặn
            foreach (var (old, rule) in changes.Changed)
            {
                if (await UpdateAsync(db, old, rule, now, cancellationToken).ConfigureAwait(false) == 0)
                {
                    return new RuleProblem(RuleIssue.ModifiedElsewhere);
                }
            }

            if (changes.Changed.Count > 0)
            {
                var ids = changes.Changed.Select(c => c.New.Id).ToList();
                await db.AlarmRuleOutputs.Where(e => ids.Contains(e.RuleId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                await db.AlarmRuleCameras.Where(e => ids.Contains(e.RuleId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
                await db.AlarmRuleRecipients.Where(e => ids.Contains(e.RuleId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }

            // 3. Thêm luật, bảng con của luật mới và luật vừa sửa, nhật ký
            foreach (var rows in changes.Added.Select(r => ToRows(r, now)))
            {
                db.AlarmRules.Add(rows.Rule);
                AddChildren(db, rows);
            }

            foreach (var rows in changes.Changed.Select(c => ToRows(c.New, now)))
            {
                AddChildren(db, rows);
            }

            db.AddConsoleAudit(audit, actorLogin, now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (PostgresViolation.Find(ex) is { } violation)
        {
            return ToProblem(violation);
        }

        // Thoát sớm bằng return (lỗi nghiệp vụ) ⇒ giao dịch chưa commit bị huỷ khi dispose
    }

    internal static RuleProblem ToProblem(PostgresViolation violation) => violation switch
    {
        { IsForeignKey: false, Constraint: AlarmRuleEntity.NameUniqueIndex } => new RuleProblem(RuleIssue.NameDuplicate, RuleField.Name),
        { IsForeignKey: true, Constraint: AlarmRuleEntity.InputForeignKey } => new RuleProblem(RuleIssue.InputNotFound, RuleField.Input),
        { IsForeignKey: true, Constraint: AlarmRuleOutputEntity.ChannelForeignKey } => new RuleProblem(RuleIssue.OutputNotFound, RuleField.Outputs),
        { IsForeignKey: true, Constraint: AlarmRuleCameraEntity.CameraForeignKey } => new RuleProblem(RuleIssue.CameraNotFound, RuleField.Cameras),
        { IsForeignKey: true, Constraint: AlarmRuleRecipientEntity.ContactForeignKey } => new RuleProblem(RuleIssue.RecipientNotFound, RuleField.Recipients),
        // Khoá chính trùng (id đã có), luật vừa bị xoá lúc ghi bảng con…: dữ liệu đã đổi ở nơi khác
        _ => new RuleProblem(RuleIssue.ModifiedElsewhere),
    };

    internal static AlarmRuleRow ToRow(RuleRows rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var e = rows.Rule;
        var actions = new RuleActions(
            e.FlashMap,
            e.PlaySound,
            rows.Cameras.Select(c => c.CameraId).ToValueList(),
            e.Preset,
            e.Tour,
            rows.Outputs.Select(o => new OutputRef(o.DeviceId, o.ChannelIndex)).ToValueList(),
            e.OutputMinSeconds,
            e.KeepOutputUntilNormal,
            rows.Recipients.Select(r => new RuleRecipient(r.ContactId, r.Email, r.Sms, r.Zalo)).ToValueList());
        var draft = new AlarmRuleDraft(e.Name, new InputRef(e.DeviceId, e.ChannelIndex), e.Priority, e.Enabled, ArmConditionCodes.Parse(e.ArmCondition),
            e.RearmSeconds, new ActiveTime(e.ActiveFrom, e.ActiveTo), actions, e.Note);
        // CSDL không giữ thứ tự bảng con: xếp lại như lúc lưu, nếu không thì đọc lại đã thấy "khác"
        return new AlarmRuleRow(e.Id, e.Revision, RuleRules.Normalize(draft));
    }

    internal static RuleRows ToRows(AlarmRuleRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        var s = row.Settings;
        var a = s.Actions;
        return new RuleRows(
            new AlarmRuleEntity
            {
                Id = row.Id,
                Name = s.Name,
                NameNormalized = RuleRules.NameKey(s.Name),
                DeviceId = s.Input.DeviceId,
                Kind = DeviceChannelEntity.DigitalInput,
                ChannelIndex = s.Input.Index,
                Priority = s.Priority,
                Enabled = s.Enabled,
                ArmCondition = ArmConditionCodes.Code(s.Condition),
                RearmSeconds = s.RearmSeconds,
                ActiveFrom = s.Active.From,
                ActiveTo = s.Active.To,
                FlashMap = a.FlashMap,
                PlaySound = a.PlaySound,
                Preset = a.Preset,
                Tour = a.Tour,
                OutputMinSeconds = a.OutputMinSeconds,
                KeepOutputUntilNormal = a.KeepOutputUntilNormal,
                Note = s.Note,
                Revision = row.Revision,
                CreatedAt = now,
                UpdatedAt = now,
            },
            [.. a.Outputs.Select(o => new AlarmRuleOutputEntity { RuleId = row.Id, DeviceId = o.DeviceId, Kind = DeviceChannelEntity.DigitalOutput, ChannelIndex = o.Index })],
            [.. a.Cameras.Select(c => new AlarmRuleCameraEntity { RuleId = row.Id, CameraId = c })],
            [.. a.Recipients.Select(r => new AlarmRuleRecipientEntity { RuleId = row.Id, ContactId = r.ContactId, Email = r.Email, Sms = r.Sms, Zalo = r.Zalo })]);
    }

    private static void AddChildren(CmsDbContext db, RuleRows rows)
    {
        db.AlarmRuleOutputs.AddRange(rows.Outputs);
        db.AlarmRuleCameras.AddRange(rows.Cameras);
        db.AlarmRuleRecipients.AddRange(rows.Recipients);
    }

    private static Task<int> UpdateAsync(CmsDbContext db, AlarmRuleRow old, AlarmRuleRow rule, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var v = ToRows(rule, now).Rule;
        return db.AlarmRules.Where(e => e.Id == rule.Id && e.Revision == old.Revision)
            .ExecuteUpdateAsync(u => u
                .SetProperty(e => e.Name, v.Name)
                .SetProperty(e => e.NameNormalized, v.NameNormalized)
                .SetProperty(e => e.DeviceId, v.DeviceId)
                .SetProperty(e => e.Kind, v.Kind)
                .SetProperty(e => e.ChannelIndex, v.ChannelIndex)
                .SetProperty(e => e.Priority, v.Priority)
                .SetProperty(e => e.Enabled, v.Enabled)
                .SetProperty(e => e.ArmCondition, v.ArmCondition)
                .SetProperty(e => e.RearmSeconds, v.RearmSeconds)
                .SetProperty(e => e.ActiveFrom, v.ActiveFrom)
                .SetProperty(e => e.ActiveTo, v.ActiveTo)
                .SetProperty(e => e.FlashMap, v.FlashMap)
                .SetProperty(e => e.PlaySound, v.PlaySound)
                .SetProperty(e => e.Preset, v.Preset)
                .SetProperty(e => e.Tour, v.Tour)
                .SetProperty(e => e.OutputMinSeconds, v.OutputMinSeconds)
                .SetProperty(e => e.KeepOutputUntilNormal, v.KeepOutputUntilNormal)
                .SetProperty(e => e.Note, v.Note)
                .SetProperty(e => e.Revision, v.Revision)
                .SetProperty(e => e.UpdatedAt, now), cancellationToken);
    }
}

/// <summary>Một luật trong CSDL: dòng chính và các dòng con.</summary>
internal sealed record RuleRows(
    AlarmRuleEntity Rule,
    IReadOnlyList<AlarmRuleOutputEntity> Outputs,
    IReadOnlyList<AlarmRuleCameraEntity> Cameras,
    IReadOnlyList<AlarmRuleRecipientEntity> Recipients);
