using System.Text.Json;
using System.Text.Json.Serialization;
using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Settings.Model;
using CmsAlarmNext.Core.Settings.Ports;
using CmsAlarmNext.Infrastructure.Audit;
using CmsAlarmNext.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace CmsAlarmNext.Infrastructure.Settings;

public sealed class OrganizationSettingsJson
{
    [JsonPropertyName("revision")]
    public required long Revision { get; init; }
    [JsonPropertyName("name")]
    public required string Name { get; init; }
    [JsonPropertyName("address")]
    public required string Address { get; init; }
    [JsonPropertyName("phone")]
    public required string Phone { get; init; }
    [JsonPropertyName("email")]
    public required string Email { get; init; }
}

public sealed class EfSystemSettingsStore : ISystemSettingsStore
{
    public const string OrganizationKey = "settings.organization";
    private readonly DbContextOptions<CmsDbContext> _options;
    private readonly Action<string, Exception>? _warning;
    private readonly TimeProvider _time;

    public EfSystemSettingsStore(DatabaseOptions options, Action<string, Exception>? warning = null, TimeProvider? time = null)
    {
        _options = DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false);
        _warning = warning;
        _time = time ?? TimeProvider.System;
        Name = options.Database;
    }

    public string Name { get; }

    public async Task<SystemSettingsState> LoadAsync(CancellationToken cancellationToken)
    {
        await using var db = new CmsDbContext(_options);
        var row = await db.SystemInfo.AsNoTracking().SingleOrDefaultAsync(x => x.Key == OrganizationKey, cancellationToken).ConfigureAwait(false);
        return new(Parse(row?.Value));
    }

    public async Task<SystemSettingsProblem?> SaveAsync(
        SystemSettingsChanges changes, string actorLogin, IReadOnlyList<CatalogAuditEntry> audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Organization is not { } change) return null;
        var profile = change.Value;
        var json = JsonSerializer.Serialize(new OrganizationSettingsJson
        {
            Revision = change.Revision, Name = profile.Name, Address = profile.Address, Phone = profile.Phone, Email = profile.Email,
        });
        if (json.Length > 4000) throw new InvalidOperationException("Cấu hình đơn vị vượt giới hạn 4000 ký tự.");
        await using var db = new CmsDbContext(_options);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await db.SystemInfo.FromSqlInterpolated(
            $"SELECT key, value, updated_at FROM system_info WHERE key = {OrganizationKey} FOR UPDATE")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var row = rows.SingleOrDefault();
        if (Parse(row?.Value).Revision != change.ExpectedRevision) return new(SystemSettingsIssue.Conflict);
        var now = _time.GetUtcNow();
        if (row is null)
        {
            var inserted = await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO system_info (key, value, updated_at) VALUES ({OrganizationKey}, {json}, {now}) ON CONFLICT (key) DO NOTHING",
                cancellationToken).ConfigureAwait(false);
            if (inserted == 0) return new(SystemSettingsIssue.Conflict);
        }
        else
        {
            row.Value = json;
            row.UpdatedAt = now;
        }

        db.AddConsoleAudit(audit, actorLogin, now);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private Versioned<OrganizationProfile> Parse(string? json)
    {
        if (json is null) return SystemSettingsState.Empty.Organization;
        try
        {
            var dto = JsonSerializer.Deserialize<OrganizationSettingsJson>(json);
            if (dto is null || dto.Revision < 1 || dto.Name is null || dto.Address is null || dto.Phone is null || dto.Email is null)
                throw new JsonException("Thiếu trường hoặc revision không hợp lệ.");
            var profile = OrganizationRules.Normalize(new(dto.Name, dto.Address, dto.Phone, dto.Email));
            if (OrganizationRules.Validate(profile).Count > 0) throw new JsonException("Thông tin đơn vị không hợp lệ.");
            return new(profile, dto.Revision);
        }
        catch (JsonException ex)
        {
            _warning?.Invoke("Cấu hình đơn vị hỏng, dùng giá trị mặc định", ex);
            return SystemSettingsState.Empty.Organization;
        }
    }
}
