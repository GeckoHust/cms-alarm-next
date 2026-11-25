namespace CmsAlarmNext.MapView.Tests;

/// <summary>MAP-03: bộ vẽ dùng chung WinForms + WPF — WPF chỉ đi qua API nên không được kéo Core, hạ tầng hay một bộ giao diện nào theo.</summary>
public sealed class DependencyTests
{
    [Fact]
    public void Only_the_base_library_is_referenced()
    {
        var names = typeof(MapScene).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.NotEmpty(names);
        Assert.All(names, n => Assert.True(
            n.StartsWith("System.", StringComparison.Ordinal) && !n.StartsWith("System.Windows", StringComparison.Ordinal) && n is not ("System.Drawing.Common" or "System.Xaml"), n));
    }
}
