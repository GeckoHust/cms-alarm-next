using CMSAlarmNext.Client.Presentation.Contracts;
using CMSAlarmNext.Client.Presentation.Models;
using CMSAlarmNext.Client.Services.Mock;
using CMSAlarmNext.Client.Services.Settings;
namespace CMSAlarmNext.Client.Services.Tests;
public class ServiceTests
{
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026,12,10,8,0,0,TimeSpan.Zero); }
    [Fact] public void Same_seed_produces_same_world()
    {
        var a = MockBackend.Create(new FixedClock().GetUtcNow(),42); var b = MockBackend.Create(a.UpdatedAt,42);
        Assert.Equal(a.Sites,b.Sites); Assert.Equal(a.Devices,b.Devices); Assert.Equal(a.Incidents,b.Incidents);
    }
    [Fact] public async Task Mock_scenarios_share_world_and_support_explicit_unavailability()
    {
        var backend = new MockBackend(new FixedClock());
        var a = await backend.QueryAsync(DemoScenario.Normal,CancellationToken.None);
        var b = await backend.QueryAsync(DemoScenario.Unsupported,CancellationToken.None);
        Assert.Equal(a.Incidents,b.Incidents); Assert.False(b.SupportsInputs); Assert.False(b.SupportsStatistics);
        Assert.Empty((await backend.QueryAsync(DemoScenario.Empty,CancellationToken.None)).Sites);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>backend.QueryAsync(DemoScenario.Error,CancellationToken.None));
    }
    [Theory] [InlineData("Restricted",3)] [InlineData("NoAccess",0)] [InlineData("Operator",12)]
    public async Task Profiles_limit_scope(string profile,int count)
    {
        var session=await new MockBackend(new FixedClock()).LoginAsync("demo","demo",profile,CancellationToken.None);
        Assert.Equal(count,session.AllowedSites.Count);
        if(count==0) Assert.Empty(session.Capabilities);
    }
    [Theory] [InlineData("fail","InvalidCredentials")] [InlineData("offline","ConnectionError")]
    public async Task Login_error_is_explicit(string account,string key)
    {
        var error=await Assert.ThrowsAsync<DemoLoginException>(()=>new MockBackend(new FixedClock()).LoginAsync(account,"demo","Operator",CancellationToken.None));
        Assert.Equal(key,error.ResourceKey);
    }
    [Fact] public async Task Cancelled_query_stops()
    {
        using var cts=new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>new MockBackend(new FixedClock()).QueryAsync(DemoScenario.Normal,cts.Token));
    }
    [Fact] public void Preferences_roundtrip_account_isolation_and_invalid_file()
    {
        var repo=FindRepository();
        var dir=Path.Combine(repo,".run","client-v2","tests",Guid.NewGuid().ToString("N"));
        var errors=new List<string>();
        var store=new JsonPreferences(dir,errors.Add);
        store.Save("../operator",new(false,"en-US",Favorites:["Dashboard"],Workspaces:[new("Dashboard","",true)]));
        var saved=store.Load("../operator"); Assert.False(saved.Dark); Assert.Equal("en-US",saved.Language);
        Assert.True(store.Load("someone-else").Dark); Assert.Single(Directory.GetFiles(dir));
        File.WriteAllText(Directory.GetFiles(dir)[0],"{bad");
        Assert.True(store.Load("../operator").Dark); Assert.Single(errors);
    }
    [Fact] public void Service_assembly_has_no_network_or_database_backend_dependency()
    {
        var names=typeof(MockBackend).Assembly.GetReferencedAssemblies().Select(x=>x.Name??"").ToArray();
        Assert.DoesNotContain(names,x=>x.Contains("Http")||x.Contains("SignalR")||x.Contains("Npgsql")||x.Contains("Server")||x.Contains("DeviceGateway"));
    }
    private static string FindRepository()
    {
        for(var dir=new DirectoryInfo(AppContext.BaseDirectory);dir is not null;dir=dir.Parent)
            if(File.Exists(Path.Combine(dir.FullName,"CmsAlarmNext.sln"))) return dir.FullName;
        throw new InvalidOperationException("Không tìm thấy repo.");
    }
}
