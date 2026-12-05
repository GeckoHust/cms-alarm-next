using CmsAlarmNext.Server.Ui.Data;
using Npgsql;

namespace CmsAlarmNext.Server.Legacy;

/// <summary>
/// Danh mục thiết bị CHỈ ĐỌC từ bản sao CSDL của CMS cũ (vd <c>cmsalarm_next</c>, tạo bằng <c>scripts/dev/New-CmsAlarmNextDb.ps1</c>).
/// - Không bao giờ đọc / ghi CSDL gốc <c>monitoringdb</c> (từ chối ngay khi mở — fail-closed).
/// - Mọi thao tác ghi trả lỗi <see cref="DeviceIssue.ReadOnlySource"/>; "Kiểm tra kết nối" trả "chưa rõ", <b>không mở kết nối tới ADAM</b>
///   (CMS cũ đang giữ kết nối — không để hai phần mềm cùng nối một bộ ADAM).
/// - Mật khẩu không nằm trong chuỗi kết nối: Npgsql lấy từ PGPASSWORD hoặc pgpass.
/// Adapter tạm cho bản mẫu giao diện; bản thật đọc lược đồ mới qua Migrator (ADR 0003).
/// </summary>
internal sealed class LegacyDeviceCatalog : IDeviceCatalog
{
    internal const string ProtectedDatabase = "monitoringdb";

    private static readonly DeviceProfile Adam6060 = new("ADAM-6060", "ADAM-6060", "ADAM60XX", 502, 6, 6);

    private readonly IReadOnlyList<DeviceRecord> _devices;
    private readonly IReadOnlyList<ChannelRecord> _channels;
    private readonly IReadOnlyList<DeviceSite> _sites;

    /// <param name="profiles">Mã hiệu (kể cả mã hiệu chưa hỗ trợ gặp trong dữ liệu — <see cref="LegacyDeviceMapper.Map"/>); null ⇒ chỉ ADAM-6060.</param>
    internal LegacyDeviceCatalog(string databaseName, IReadOnlyList<DeviceRecord> devices, IReadOnlyList<ChannelRecord> channels, IReadOnlyList<DeviceSite> sites,
        IReadOnlyList<DeviceProfile>? profiles = null)
    {
        DatabaseName = databaseName;
        _devices = devices;
        _channels = channels;
        _sites = sites;
        Profiles = profiles ?? [Adam6060];
    }

    public string DatabaseName { get; }

    public IReadOnlyList<DeviceProfile> Profiles { get; }

    public long ConfigurationVersion => 1;

    public long LiveVersion => 1;

    /// <summary>Kiểm chuỗi kết nối: phải ghi rõ CSDL và không được là CSDL gốc của CMS cũ.</summary>
    public static NpgsqlConnectionStringBuilder ValidateConnectionString(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.Database))
        {
            throw new InvalidOperationException("Chuỗi kết nối thiếu Database — phải trỏ vào bản sao (vd cmsalarm_next)");
        }

        if (string.Equals(builder.Database.Trim(), ProtectedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Không đọc CSDL gốc '{ProtectedDatabase}' — dùng bản sao (scripts/dev/New-CmsAlarmNextDb.ps1)");
        }

        builder.Timeout = 5;
        builder.CommandTimeout = 5;
        builder.ApplicationName = "CmsAlarmNext.Server (đọc bản sao CMS cũ)";
        return builder;
    }

    /// <summary>Đọc một lần toàn bộ thiết bị / kênh. Lỗi kết nối / đọc ⇒ ném lỗi (nơi gọi báo người dùng, không rơi về dữ liệu mẫu).</summary>
    public static LegacyDeviceCatalog Load(string connectionString)
    {
        var builder = ValidateConnectionString(connectionString);
        using var connection = new NpgsqlConnection(builder.ConnectionString);
        connection.Open();

        // Đọc trong giao dịch chỉ đọc: phòng trường hợp lệnh lạ, CSDL vẫn không bị ghi
        using var transaction = connection.BeginTransaction();
        using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
        {
            readOnly.ExecuteNonQuery();
        }

        var stations = Read(connection, transaction, "SELECT id, coalesce(stationname, '') FROM tblstation",
            r => new LegacyStation(r.GetInt32(0), r.GetString(1)));
        var lines = Read(connection, transaction,
            "SELECT id, coalesce(name, ''), coalesce(stationid, 0), coalesce(comport, ''), coalesce(baudrate, 0), coalesce(deactive, false), coalesce(devicetype, 0) FROM tblline",
            r => new LegacyLine(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetString(3), r.GetInt32(4), r.GetBoolean(5), r.GetInt32(6)));
        // Không SELECT username / password / installercode
        var devices = Read(connection, transaction,
            "SELECT id, coalesce(name, ''), coalesce(devicemodel, ''), coalesce(nodeid, 0), coalesce(lineid, 0), coalesce(deactive, false), coalesce(description, '') FROM tbldevice",
            r => new LegacyDevice(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetBoolean(5), r.GetString(6)));
        var ios = Read(connection, transaction,
            "SELECT id, coalesce(name, ''), coalesce(deviceid, 0), coalesce(ioindex, 0), coalesce(iotype, -1), coalesce(normalstate, 0) FROM tblinputoutput",
            r => new LegacyInputOutput(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)));
        transaction.Rollback();

        var (deviceRecords, channelRecords, profiles, sites) = LegacyDeviceMapper.Map(stations, lines, devices, ios, [Adam6060]);
        return new LegacyDeviceCatalog(builder.Database!, deviceRecords, channelRecords, sites, profiles);
    }

    public IReadOnlyList<DeviceRecord> GetDevices() => _devices;

    public IReadOnlyList<ChannelRecord> GetChannels() => _channels;

    public IReadOnlyList<DeviceSite> GetSites() => _sites;

    /// <summary>CMS cũ không có site Local riêng: tên mặc định, không sửa được.</summary>
    public DeviceSite LocalSite => DeviceSite.DefaultLocal;

    public Task<DeviceWriteResult> UpdateLocalSiteAsync(long expectedRevision, string name, string description, AdminUser actor,
        CancellationToken cancellationToken) => ReadOnly();

    public Task<DeviceWriteResult> CreateSiteAsync(string name, string description, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public Task<DeviceWriteResult> UpdateSiteAsync(Guid id, long expectedRevision, string name, string description, AdminUser actor,
        CancellationToken cancellationToken) => ReadOnly();

    public Task<DeviceWriteResult> DeleteSiteAsync(Guid id, AdminUser actor, CancellationToken cancellationToken) => ReadOnly();

    public DeviceSummary GetSummary() => new(
        _devices.Count,
        _devices.Count(d => d.State == DeviceConnectionState.Connected),
        _devices.Count(d => d.State == DeviceConnectionState.Disconnected),
        _devices.Count(d => d.State == DeviceConnectionState.Disabled));

    public Task<DeviceWriteResult> SaveAsync(Guid? id, long expectedRevision, DeviceDraft draft, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public Task<DeviceWriteResult> CreateManyAsync(IReadOnlyList<DeviceDraft> drafts, AdminUser actor, CancellationToken cancellationToken) => ReadOnly();

    /// <summary>Nguồn chỉ đọc: mọi dòng của lô đều lỗi <see cref="DeviceIssue.ReadOnlySource"/> (xem trước báo ngay, không đợi bấm Tạo).</summary>
    public IReadOnlyList<(int Position, DeviceProblem Problem)> ValidateCreate(IReadOnlyList<DeviceDraft> drafts) =>
        [.. drafts.Select((_, i) => (i, ReadOnlyProblem))];

    public Task<DeviceWriteResult> UpdateManyAsync(IReadOnlyList<Guid> ids, DevicePatch patch, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public DeleteImpact PreviewDelete(IReadOnlyList<Guid> ids) => new(0, 0, 0);

    public Task<DeviceWriteResult> DeleteAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) => ReadOnly();

    public Task<DeviceWriteResult> RestoreAsync(IReadOnlyList<Guid> ids, AdminUser actor, CancellationToken cancellationToken) => ReadOnly();

    public Task<DeviceWriteResult> UpdateChannelsAsync(IReadOnlyList<ChannelUpdate> updates, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public Task<DeviceWriteResult> AddChannelsAsync(IReadOnlyList<ChannelDraft> channels, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public ChannelDeleteImpact PreviewDeleteChannels(IReadOnlyList<ChannelKey> keys) => new(0, 0, 0, 0);

    public Task<DeviceWriteResult> DeleteChannelsAsync(IReadOnlyList<ChannelKey> keys, AdminUser actor, CancellationToken cancellationToken) =>
        ReadOnly();

    public ImportPreview PreviewImport(DeviceImportSet set) => new(
        [.. set.Devices.Select(r => new ImportPreviewRow(ImportSheet.Devices, r.Row, r.Host?.Trim() ?? string.Empty, ImportAction.Error, [], [ReadOnlyProblem])),
            .. set.Channels.Select(r => new ImportPreviewRow(ImportSheet.Channels, r.Row, r.DeviceHost.Trim(), ImportAction.Error, [], [ReadOnlyProblem]))]);

    public Task<DeviceWriteResult> ApplyImportAsync(DeviceImportSet set, AdminUser actor, CancellationToken cancellationToken) => ReadOnly();

    public Task<ConnectionTestResult> TestConnectionAsync(DeviceDraft draft, CancellationToken cancellationToken) =>
        Task.FromResult(new ConnectionTestResult(ConnectionTestOutcome.Unknown, "không kiểm khi đọc dữ liệu CMS cũ (CMS cũ đang kết nối thiết bị)"));

    private static readonly DeviceProblem ReadOnlyProblem = new(DeviceIssue.ReadOnlySource);

    private static Task<DeviceWriteResult> ReadOnly() => Task.FromResult(DeviceWriteResult.Failure([(0, ReadOnlyProblem)]));

    private static List<T> Read<T>(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql, Func<NpgsqlDataReader, T> map)
    {
        using var command = new NpgsqlCommand(sql, connection, transaction);
        using var reader = command.ExecuteReader();
        var list = new List<T>();
        while (reader.Read())
        {
            list.Add(map(reader));
        }

        return list;
    }
}
