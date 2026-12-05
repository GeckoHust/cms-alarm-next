using CmsAlarmNext.Core.Settings.Model;

namespace CmsAlarmNext.Server.Ui.Localization;

internal static class SystemFormat
{
    public static string ProblemLines(IEnumerable<SystemSettingsProblem> problems) =>
        string.Join(Environment.NewLine, problems.Select(p => UiText.Get("SystemProblem_" + p.Issue)));

    public static string SavedAt(DateTime time) => UiText.Format("System_SavedAt", time.ToString("HH:mm", UiText.Culture));
}
