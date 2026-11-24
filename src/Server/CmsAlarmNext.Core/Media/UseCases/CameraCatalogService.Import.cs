using System.Globalization;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;

namespace CmsAlarmNext.Core.Media.UseCases;

/// <summary>Nhập camera từ tệp (CAM-07): vừa thêm vừa sửa trong một lần lưu. Không có mật khẩu trong tệp.</summary>
public sealed partial class CameraCatalogService
{
    /// <summary>Xem trước trên trạng thái hiện tại, không ghi gì.</summary>
    public CameraImportPlan PlanImport(IReadOnlyList<CameraImportRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new CameraImportPlan([.. PlanRows(State, rows).Select(r => r.ToPlanRow())]);
    }

    /// <summary>Áp dụng nguyên khối: kiểm lại toàn bộ trên trạng thái lúc ghi, một dòng lỗi ⇒ không lưu gì. Camera không có trong tệp giữ nguyên.</summary>
    public Task<CameraWriteResult> ImportCamerasAsync(IReadOnlyList<CameraImportRow> rows, CameraActor actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return RunAsync(actor, state => ApplyImport(state, rows), cancellationToken);
    }

    private Applied ApplyImport(CameraCatalogState state, IReadOnlyList<CameraImportRow> rows)
    {
        var planned = PlanRows(state, rows);
        var problems = planned.SelectMany((r, i) => r.Problems.Select(p => (i, p))).ToList();
        if (problems.Count > 0)
        {
            return Applied.Failed(problems);
        }

        var deletedVms = DeletedVmsCameras(state);
        var cameras = state.Cameras.ToBuilder();
        var ids = new List<Guid>();
        foreach (var row in planned)
        {
            switch (row.Action)
            {
                case CameraImportAction.Create:
                    var created = NewOrRevived(deletedVms, row.Draft!, null);
                    cameras[created.Id] = created;
                    ids.Add(created.Id);
                    break;
                case CameraImportAction.Update:
                    cameras[row.Existing!.Id] = row.Existing with { Settings = row.Draft!, Revision = row.Existing.Revision + 1 };
                    ids.Add(row.Existing.Id);
                    break;
            }
        }

        var added = planned.Where(r => r.Action == CameraImportAction.Create).Select(r => r.Draft!).ToList();
        var changed = planned.Where(r => r.Action == CameraImportAction.Update).Select(r => r.Draft!).ToList();
        var detail = string.Create(CultureInfo.InvariantCulture, $"thêm {added.Count}, sửa {changed.Count}: ") + Summary(state, added.Concat(changed));
        return new Applied(state with { Cameras = cameras.ToImmutable() }, ids, [new CameraAuditEntry("cameras_imported", "Nhập camera từ Excel", detail)], []);
    }

    private List<PlannedRow> PlanRows(CameraCatalogState state, IReadOnlyList<CameraImportRow> rows)
    {
        var active = new Dictionary<string, CameraRow>(StringComparer.Ordinal);
        foreach (var camera in state.Cameras.Values.Where(c => !c.Deleted))
        {
            active.TryAdd(RtspUrls.StreamIdentity(camera.Settings), camera);
        }

        var inFile = new HashSet<string>(StringComparer.Ordinal);
        return [.. rows.Select(row => PlanRow(state, row, active, inFile))];
    }

    private PlannedRow PlanRow(CameraCatalogState state, CameraImportRow row, Dictionary<string, CameraRow> active, HashSet<string> inFile)
    {
        var problems = row.Problems.ToList();
        if (row.Type is not { } type)
        {
            if (!problems.Any(p => p.Field == CameraField.Type))
            {
                problems.Add(new CameraProblem(CameraIssue.ValueInvalid, CameraField.Type));
            }

            return new PlannedRow(row.Row, KeyOf(row, null), CameraImportAction.Error, [], problems, null, null);
        }

        var connection = ImportConnection(state, row, type, problems);
        var draft = CameraRules.Normalize(new CameraDraft(
            row.Name ?? string.Empty, type, connection, row.Username ?? string.Empty, row.Site?.SiteId, row.Enabled ?? true, row.Note ?? string.Empty));
        var key = KeyOf(row, draft);
        if (problems.Count > 0)
        {
            return new PlannedRow(row.Row, key, CameraImportAction.Error, [], problems, null, null);
        }

        var identity = RtspUrls.StreamIdentity(draft);
        if (!inFile.Add(identity))
        {
            problems.Add(new CameraProblem(CameraIssue.DuplicateInBatch, StreamField(draft)));
        }

        if (!active.TryGetValue(identity, out var existing))
        {
            problems.AddRange(Check(state, draft, SecretChange.Keep, hasPassword: false));
            return new PlannedRow(row.Row, key, problems.Count > 0 ? CameraImportAction.Error : CameraImportAction.Create, [], problems, draft, null);
        }

        if (existing.Settings.Type != type)
        {
            problems.Add(new CameraProblem(CameraIssue.DuplicateStream, StreamField(draft)));
            return new PlannedRow(row.Row, key, CameraImportAction.Error, [], problems, null, existing);
        }

        var merged = Merge(existing.Settings, row, draft);
        var keeps = existing.ProtectedPassword is not null && CameraRules.IsDirect(type);
        problems.AddRange(Check(state, merged, SecretChange.Keep, hasPassword: keeps));
        if (keeps && problems.Count == 0 && !CameraRules.CanKeepPassword(existing.Settings, merged))
        {
            // Tệp không có mật khẩu: đổi tài khoản của camera đang có mật khẩu phải làm bằng Sửa / Sửa hàng loạt
            problems.Add(new CameraProblem(CameraIssue.PasswordReenterRequired, CameraField.Password));
        }

        var changed = ChangedFields(existing.Settings, merged);
        var action = problems.Count > 0 ? CameraImportAction.Error : changed.Count > 0 ? CameraImportAction.Update : CameraImportAction.Unchanged;
        return new PlannedRow(row.Row, key, action, changed, problems, merged, existing);
    }

    private static CameraConnection ImportConnection(CameraCatalogState state, CameraImportRow row, CameraType type, List<CameraProblem> problems)
    {
        switch (type)
        {
            case CameraType.VmsPro:
                var server = FindServer(state, row.VmsServer);
                if (server is null)
                {
                    problems.Add(new CameraProblem(
                        string.IsNullOrWhiteSpace(row.VmsServer) ? CameraIssue.VmsServerRequired : CameraIssue.VmsServerNotFound, CameraField.VmsServer));
                }

                if (row.VmsChannel is null && !problems.Any(p => p.Field == CameraField.VmsChannel))
                {
                    problems.Add(new CameraProblem(CameraIssue.VmsChannelRequired, CameraField.VmsChannel));
                }

                return new VmsProConnection(server?.Id ?? Guid.Empty, row.VmsChannel ?? Guid.Empty);
            case CameraType.CustomRtsp:
                return new CustomRtspConnection(row.MainUrl ?? string.Empty, string.IsNullOrWhiteSpace(row.SubUrl) ? null : row.SubUrl);
            default:
                return new VendorConnection(row.Host ?? string.Empty, row.Port ?? RtspUrls.DefaultPort, type == CameraType.Uniview ? 1 : row.Channel ?? 1);
        }
    }

    /// <summary>Tìm máy chủ VMS theo địa chỉ:cổng (duy nhất); địa chỉ hoặc tên chỉ nhận khi không trùng — không đoán giữa nhiều máy chủ.</summary>
    private static VmsServerRow? FindServer(CameraCatalogState state, string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return null;
        }

        var servers = state.Servers.Values.Where(s => !s.Deleted).ToList();
        bool Same(string a) => string.Equals(a, value, StringComparison.OrdinalIgnoreCase);
        foreach (var match in new Func<VmsServerDraft, bool>[]
        {
            s => Same(string.Create(CultureInfo.InvariantCulture, $"{s.Host}:{s.ApiPort}")), s => Same(s.Host), s => Same(s.Name),
        })
        {
            var found = servers.Where(s => match(s.Settings)).ToList();
            if (found.Count > 0)
            {
                return found.Count == 1 ? found[0] : null;
            }
        }

        return null;
    }

    /// <summary>Cột không có trong tệp giữ nguyên. Kết nối giữ nguyên (đã khớp theo luồng), trừ link luồng phụ của RTSP tự nhập.</summary>
    private static CameraDraft Merge(CameraDraft existing, CameraImportRow row, CameraDraft draft) => CameraRules.Normalize(existing with
    {
        Name = row.Name ?? existing.Name,
        Username = row.Username ?? existing.Username,
        SiteId = row.Site is { } site ? site.SiteId : existing.SiteId,
        Enabled = row.Enabled ?? existing.Enabled,
        Note = row.Note ?? existing.Note,
        Connection = existing.Connection is CustomRtspConnection old && draft.Connection is CustomRtspConnection custom && row.SubUrl is not null
            ? old with { SubUrl = custom.SubUrl }
            : existing.Connection,
    });

    private static List<CameraField> ChangedFields(CameraDraft before, CameraDraft after)
    {
        var changed = new List<CameraField>();
        void Compare(bool same, CameraField field)
        {
            if (!same)
            {
                changed.Add(field);
            }
        }

        Compare(before.Name == after.Name, CameraField.Name);
        Compare(before.Connection == after.Connection, CameraField.SubUrl);
        Compare(before.Username == after.Username, CameraField.Username);
        Compare(before.SiteId == after.SiteId, CameraField.Site);
        Compare(before.Enabled == after.Enabled, CameraField.Enabled);
        Compare(before.Note == after.Note, CameraField.Note);
        return changed;
    }

    private static string KeyOf(CameraImportRow row, CameraDraft? draft)
    {
        var address = draft?.Connection switch
        {
            VendorConnection vendor => string.Create(CultureInfo.InvariantCulture, $"{vendor.Host}:{vendor.RtspPort}/{vendor.Channel}"),
            VmsProConnection => row.VmsServer?.Trim() ?? string.Empty,
            CustomRtspConnection custom => RtspUrls.Mask(custom.MainUrl),
            _ => string.Empty,
        };
        var name = row.Name?.Trim() ?? string.Empty;
        return name.Length == 0 ? address : address.Length == 0 ? name : $"{name} ({address})";
    }

    private sealed record PlannedRow(
        int Row,
        string Key,
        CameraImportAction Action,
        IReadOnlyList<CameraField> ChangedFields,
        IReadOnlyList<CameraProblem> Problems,
        CameraDraft? Draft,
        CameraRow? Existing)
    {
        public CameraImportPlanRow ToPlanRow() => new(Row, Key, Action, ChangedFields, Problems);
    }
}
