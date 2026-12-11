using System.ComponentModel;
using CMSAlarmNext.Client.Presentation.Models;
namespace CMSAlarmNext.Client.Presentation.Contracts;

public interface IText : INotifyPropertyChanged
{
    string this[string key] { get; }
    string Language { get; }
    void SetLanguage(string language);
}
public interface ITheme { bool IsDark { get; } void SetDark(bool dark); }
public interface IClientLog { void Error(string operation, Exception exception); }
public interface IMockBackend
{
    Task<DemoSession> LoginAsync(string account, string password, string profile, CancellationToken cancellationToken);
    Task<MonitorSnapshot> QueryAsync(DemoScenario scenario, CancellationToken cancellationToken);
}
// Thống kê đã tổng hợp theo kỳ (phía Server khi có API; hiện chỉ Mock). Không tải toàn bộ vụ về client.
public interface IStatisticsService
{
    Task<AlarmStatistics> QueryStatisticsAsync(StatisticsQuery query, CancellationToken cancellationToken);
}
public record SavedWorkspace(string Module, string Context, bool Pinned, string Scope = "*", int Hours = 24, string Scenario = "Normal");
public record ClientPreferences(bool Dark = true, string Language = "vi", string Account = "operator",
    string Endpoint = "mock://local", IReadOnlyList<SavedWorkspace>? Workspaces = null,
    IReadOnlyList<string>? Favorites = null, IReadOnlyList<string>? Recent = null);
public interface IPreferences
{
    ClientPreferences Load(string account);
    void Save(string account, ClientPreferences preferences);
}
public sealed class DemoLoginException(string resourceKey) : Exception(resourceKey)
{
    public string ResourceKey { get; } = resourceKey;
}
