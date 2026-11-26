using System.Reflection;
using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;
using CmsAlarmNext.DeviceGateway.Drivers.Adam;

namespace CmsAlarmNext.DeviceGateway.Tests;

/// <summary>
/// Luật phụ thuộc của Device Gateway (CLAUDE.md, ADR 0002) — kiểm theo assembly đã biên dịch tham chiếu, không thêm gói.
/// Repo mới chưa có ArchitectureTests chung (G0-B); khi có thì chuyển các luật này sang đó.
/// </summary>
public class DependencyRulesTests
{
    /// <summary>Tiền tố assembly Device Gateway không được tham chiếu: nghiệp vụ, CSDL, host, giao diện.</summary>
    private static readonly string[] Forbidden =
    [
        "CmsAlarmNext.Core",
        "CmsAlarmNext.Infrastructure",
        "CmsAlarmNext.Server",
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Microsoft.AspNetCore",
        "System.Windows.Forms",
        "PresentationFramework",
    ];

    public static TheoryData<string> DeviceGatewayAssemblies() =>
    [
        typeof(IDeviceDriver).Assembly.GetName().Name!,
        typeof(DeviceGatewayEngine).Assembly.GetName().Name!,
        typeof(Adam60xxDriver).Assembly.GetName().Name!,
    ];

    [Theory]
    [MemberData(nameof(DeviceGatewayAssemblies))]
    public void Device_gateway_does_not_reference_business_database_or_ui(string assemblyName)
    {
        var references = References(Assembly.Load(assemblyName));

        var violations = references.Where(r => Forbidden.Any(f => r == f || r.StartsWith(f + ".", StringComparison.Ordinal))).ToList();

        Assert.True(violations.Count == 0, $"{assemblyName} tham chiếu: {string.Join(", ", violations)}");
    }

    [Fact]
    public void Driver_does_not_reference_device_gateway_core()
    {
        var references = References(typeof(Adam60xxDriver).Assembly);

        Assert.DoesNotContain(typeof(DeviceGatewayEngine).Assembly.GetName().Name!, references);
        Assert.Contains(typeof(IDeviceDriver).Assembly.GetName().Name!, references);
    }

    [Fact]
    public void Abstractions_reference_no_other_project()
    {
        var references = References(typeof(IDeviceDriver).Assembly);

        Assert.DoesNotContain(references, r => r.StartsWith("CmsAlarmNext.", StringComparison.Ordinal));
    }

    private static List<string> References(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!)];
}
