using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Directory.Model;
using CmsAlarmNext.Core.EventAlarm.Model;
using CmsAlarmNext.Core.EventAlarm.Ports;
using CmsAlarmNext.Core.EventAlarm.UseCases;
using CmsAlarmNext.Infrastructure.Database;
using CmsAlarmNext.Infrastructure.Devices;
using CmsAlarmNext.Infrastructure.EventAlarm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>GD-05b: đổi qua lại dòng <c>arm_states</c> ↔ trạng thái, mã trạng thái, lỗi CSDL → lỗi nghiệp vụ, ràng buộc (không cần PostgreSQL).</summary>
public sealed class ArmStoreTests
{
    [Fact]
    public void State_codes_are_stable_and_unknown_is_never_stored()
    {
        Assert.Equal(["armed", "disarmed"], new[] { ArmState.Armed, ArmState.Disarmed }.Select(ArmStateCodes.Code));
        Assert.Throws<ArgumentOutOfRangeException>(() => ArmStateCodes.Code(ArmState.Unknown));
        Assert.Contains("kieu_moi", Assert.Throws<InvalidOperationException>(() => ArmStateCodes.Parse("kieu_moi")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Site_and_unassigned_groups_survive_the_round_trip()
    {
        var site = Guid.NewGuid();
        var state = new ArmGroupState(ArmState.Disarmed, 5, new DateTimeOffset(2026, 11, 27, 1, 2, 3, TimeSpan.Zero), "trucban");

        var siteRow = EfArmStateStore.ToEntity(new ArmGroup(site), state);
        var unassignedRow = EfArmStateStore.ToEntity(new ArmGroup(null), state with { State = ArmState.Armed });

        Assert.Equal((site, site, "disarmed"), (siteRow.GroupId, siteRow.SiteId!.Value, siteRow.State));
        Assert.Equal((Guid.Empty, (Guid?)null, "armed"), (unassignedRow.GroupId, unassignedRow.SiteId, unassignedRow.State));
        Assert.Equal(state, EfArmStateStore.ToState(siteRow));
    }

    [Theory]
    [InlineData(true, ArmStateEntity.SiteForeignKey, ArmIssue.SiteNotFound)]
    [InlineData(false, "pk_arm_states", ArmIssue.ModifiedElsewhere)]
    [InlineData(false, "ux_arm_states_site_id", ArmIssue.ModifiedElsewhere)]
    [InlineData(true, null, ArmIssue.ModifiedElsewhere)]
    public void Constraint_violations_become_business_problems(bool foreignKey, string? constraint, ArmIssue issue) =>
        Assert.Equal(new ArmProblem(issue), EfArmStateStore.ToProblem(new PostgresViolation(foreignKey, constraint)));

    [Fact]
    public void Deleting_a_site_takes_its_arm_row_and_unknown_cannot_be_stored()
    {
        var entity = Model().FindEntityType(typeof(ArmStateEntity))!;

        var foreignKey = Assert.Single(entity.GetForeignKeys());
        Assert.Equal((ArmStateEntity.SiteForeignKey, DeleteBehavior.Cascade, typeof(SiteEntity)),
            (foreignKey.GetConstraintName(), foreignKey.DeleteBehavior, foreignKey.PrincipalEntityType.ClrType));
        var checks = entity.GetCheckConstraints().ToDictionary(c => c.Name!, c => c.Sql);
        Assert.Equal("state IN ('armed', 'disarmed')", checks["ck_arm_states_state"]);
        Assert.Equal("timestamptz", entity.FindProperty(nameof(ArmStateEntity.ChangedAt))!.GetColumnType());
    }

    private static IModel Model()
    {
        var options = DatabaseOptions.Create("Host=localhost;Database=cmsnext_test_model;Username=postgres");
        using var context = new CmsDbContext(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));
        return context.GetService<IDesignTimeModel>().Model;
    }
}

/// <summary>
/// GD-05b với PostgreSQL thật — chỉ chạy khi đặt <c>CMSNEXT_TEST_DB</c> hoặc <c>CMSNEXT_TEST_DBCONFIG</c> (CSDL <c>cmsnext_test_*</c>, bị xoá sạch), xem
/// <see cref="TestDatabase"/>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ArmStoreIntegrationTests
{
    private static readonly CatalogActor Operator = new("trucban", PermissionSet.FromRoles([new RoleGrant("Trực ban", false, [Permissions.ArmingControl])]));

    [Fact]
    public async Task Arm_states_round_trip_with_audit_and_a_stale_instance_is_refused()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedSiteAsync(options, "Kho A");
        var sites = new Sites(site, "Kho A");
        var a = await ArmsAsync(options, sites);
        var b = await ArmsAsync(options, sites);

        Assert.Null(await a.SetAsync(new ArmGroup(site), ArmState.Armed, 0, Operator, default));
        Assert.Null(await a.SetAsync(new ArmGroup(null), ArmState.Disarmed, 0, Operator, default));

        // B chưa thấy dòng A vừa thêm: lõi cho qua, CSDL chặn (trùng khoá) rồi B đọc lại
        Assert.Equal(new ArmProblem(ArmIssue.ModifiedElsewhere), await b.SetAsync(new ArmGroup(site), ArmState.Disarmed, 0, Operator, default));
        Assert.Equal((ArmState.Armed, 1L), (b.States.Of(new ArmGroup(site)), b.Snapshot.RevisionOf(new ArmGroup(site))));
        Assert.Null(await b.SetAsync(new ArmGroup(site), ArmState.Disarmed, 1, Operator, default));

        // A còn giữ ARM revision 1 (nơi khác đã DISARM): đổi sang DISARM ⇒ UPDATE ra 0 dòng, A đọc lại. Đặt lại ARM thì A coi là đã đúng, không ghi —
        // chỉ gặp khi hai tiến trình Server cùng một CSDL
        Assert.Equal(new ArmProblem(ArmIssue.ModifiedElsewhere), await a.SetAsync(new ArmGroup(site), ArmState.Disarmed, 1, Operator, default));
        Assert.Equal((ArmState.Disarmed, 2L), (a.States.Of(new ArmGroup(site)), a.Snapshot.RevisionOf(new ArmGroup(site))));
        var saved = (await new EfArmStateStore(options).LoadAsync(default)).Find(new ArmGroup(site))!;
        Assert.Equal((ArmState.Disarmed, 2L, "trucban"), (saved.State, saved.Revision, saved.ChangedBy));
        Assert.Equal(TimeSpan.Zero, saved.ChangedAt.Offset);

        await using var db = NewContext(options);
        var audit = await db.AuditLog.OrderBy(e => e.Id).Select(e => new { e.Action, e.Detail, e.ActorLogin }).ToListAsync();
        Assert.Equal(["site_armed", "site_disarmed", "site_disarmed"], audit.Select(e => e.Action));
        Assert.Equal(["Kho A: chưa rõ → ARM", "(Chưa có site): chưa rõ → DISARM", "Kho A: ARM → DISARM"], audit.Select(e => e.Detail));
        Assert.All(audit, e => Assert.Equal("trucban", e.ActorLogin));
    }

    [Fact]
    public async Task Deleting_a_site_deletes_its_arm_row_and_arming_a_gone_site_is_refused()
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedSiteAsync(options, "Kho B");
        var arms = await ArmsAsync(options, new Sites(site, "Kho B"));
        Assert.Null(await arms.SetAsync(new ArmGroup(site), ArmState.Armed, 0, Operator, default));
        Assert.Null(await arms.SetAsync(new ArmGroup(null), ArmState.Armed, 0, Operator, default));

        await ExecuteAsync(options, "DELETE FROM sites");

        Assert.Equal([new ArmGroup(null)], (await new EfArmStateStore(options).LoadAsync(default)).Groups.Keys);

        // Bản nhớ chưa biết site đã xoá (danh mục site chưa rõ): khoá ngoại chặn
        var stale = await ArmsAsync(options, new Sites(null, null));
        Assert.Equal(new ArmProblem(ArmIssue.SiteNotFound), await stale.SetAsync(new ArmGroup(site), ArmState.Disarmed, 0, Operator, default));
    }

    [Theory]
    [InlineData("UPDATE arm_states SET state = 'unknown'")]
    [InlineData("UPDATE arm_states SET revision = 0")]
    [InlineData("UPDATE arm_states SET site_id = NULL")]   // nhóm site mà mất site_id
    public async Task Database_refuses_rows_outside_the_rules(string sql)
    {
        if (await TestDatabase.ResetAndMigrateAsync() is not { } options)
        {
            return;
        }

        var site = await SeedSiteAsync(options, "Kho C");
        Assert.Null(await (await ArmsAsync(options, new Sites(site, "Kho C"))).SetAsync(new ArmGroup(site), ArmState.Armed, 0, Operator, default));

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(options, sql))).SqlState);
    }

    private static async Task<ArmControlService> ArmsAsync(DatabaseOptions options, IArmSiteDirectory sites)
    {
        var arms = new ArmControlService(new EfArmStateStore(options), sites);
        await arms.ReloadAsync(default);
        return arms;
    }

    private static async Task<Guid> SeedSiteAsync(DatabaseOptions options, string name)
    {
        await using var db = NewContext(options);
        var now = DateTimeOffset.UtcNow;
        var site = new SiteEntity { Id = Guid.NewGuid(), Name = name, NameNormalized = SiteEntity.Normalize(name), Revision = 1, CreatedAt = now, UpdatedAt = now };
        db.Sites.Add(site);
        await db.SaveChangesAsync();
        return site.Id;
    }

    private static async Task ExecuteAsync(DatabaseOptions options, string sql)
    {
        await using var connection = new NpgsqlConnection(options.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static CmsDbContext NewContext(DatabaseOptions options) =>
        new(DatabaseServiceCollectionExtensions.CreateContextOptions(options, enableRetry: false));

    /// <summary>Một site biết tên; còn lại chưa rõ.</summary>
    private sealed class Sites(Guid? id, string? name) : IArmSiteDirectory
    {
        public Lookup<string> FindSite(Guid siteId) => siteId == id ? Lookup<string>.Found(name!) : Lookup<string>.Unknown;
    }
}
