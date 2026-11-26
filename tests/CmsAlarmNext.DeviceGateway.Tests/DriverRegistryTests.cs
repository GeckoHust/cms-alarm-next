using System.Runtime.CompilerServices;
using CmsAlarmNext.DeviceGateway.Abstractions;
using CmsAlarmNext.DeviceGateway.Core;

namespace CmsAlarmNext.DeviceGateway.Tests;

public class DriverRegistryTests
{
    [Fact]
    public void Create_returns_new_instance_for_registered_key_case_insensitive()
    {
        var registry = new DriverRegistry();
        registry.Register("adam60xx", () => new FakeDriver("adam60xx"));

        var first = registry.Create("ADAM60XX");
        var second = registry.Create("adam60xx");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        Assert.Equal("adam60xx", first.DriverKey);
    }

    [Fact]
    public void Create_returns_null_for_unknown_key()
    {
        var registry = new DriverRegistry();

        Assert.Null(registry.Create("unknown"));
    }

    [Fact]
    public void Register_twice_with_same_key_throws()
    {
        var registry = new DriverRegistry();
        registry.Register("adam60xx", () => new FakeDriver("adam60xx"));

        Assert.Throws<InvalidOperationException>(() => registry.Register("ADAM60XX", () => new FakeDriver("x")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Register_rejects_blank_key(string key)
    {
        var registry = new DriverRegistry();

        Assert.ThrowsAny<ArgumentException>(() => registry.Register(key, () => new FakeDriver(key)));
    }

    private sealed class FakeDriver(string key) : IDeviceDriver
    {
        public string DriverKey { get; } = key;

        public bool IsConnected => false;

        public Task ConnectAsync(ConnectionSettings settings, CancellationToken cancellationToken) => Task.CompletedTask;

        public async IAsyncEnumerable<DriverSignal> ReadSignalsAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }

        public Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken cancellationToken) =>
            Task.FromResult(new CommandResult(command.CommandId, CommandOutcome.Unknown));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
