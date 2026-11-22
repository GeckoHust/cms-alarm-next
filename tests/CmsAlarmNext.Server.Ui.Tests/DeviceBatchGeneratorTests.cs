using CmsAlarmNext.Server.Ui.Devices;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class DeviceBatchGeneratorTests
{
    [Theory]
    [InlineData("192.168.1.10", true)]
    [InlineData(" 10.0.0.1 ", true)]
    [InlineData("10", false)]
    [InlineData("1.2.3", false)]
    [InlineData("256.1.1.1", false)]
    [InlineData("a.b.c.d", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_full_IPv4_addresses_are_accepted(string? text, bool expected) =>
        Assert.Equal(expected, DeviceBatchGenerator.TryParseIPv4(text, out _));

    [Theory]
    [InlineData("192.168.1.10", "192.168.1.11")]
    [InlineData("192.168.1.254", "192.168.2.1")]
    [InlineData("KHO", null)]
    public void Next_host_skips_network_and_broadcast_endings(string host, string? expected) =>
        Assert.Equal(expected, DeviceBatchGenerator.NextHost(host));

    [Theory]
    [InlineData("KHO-{n:000}", 7, "KHO-007")]
    [InlineData("KHO-{n}", 12, "KHO-12")]
    [InlineData("ADAM", 3, "ADAM")]
    public void Template_replaces_number_token(string template, int number, string expected) =>
        Assert.Equal(expected, DeviceBatchGenerator.ApplyTemplate(template, number));

    [Fact]
    public void Range_crossing_subnet_skips_dot0_and_dot255()
    {
        var result = DeviceBatchGenerator.Expand("10.0.0.253", "10.0.1.2", 1, "ADAM {n:00}");

        Assert.Null(result.Error);
        Assert.Equal(["10.0.0.253", "10.0.0.254", "10.0.1.1", "10.0.1.2"], result.Items.Select(i => i.Host));
        Assert.Equal(["ADAM 01", "ADAM 02", "ADAM 03", "ADAM 04"], result.Items.Select(i => i.Name));
    }

    [Theory]
    [InlineData("x", "10.0.0.5", BatchError.StartInvalid)]
    [InlineData("10.0.0.5", "10.0.0.255", BatchError.EndInvalid)]
    [InlineData("10.0.0.5", "10.0.0.4", BatchError.EndBeforeStart)]
    [InlineData("10.0.0.1", "10.0.10.1", BatchError.TooMany)]
    public void Invalid_ranges_are_rejected(string start, string end, BatchError expected)
    {
        var result = DeviceBatchGenerator.Expand(start, end, 1, "K-{n}");

        Assert.Equal(expected, result.Error);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void Name_template_without_number_is_rejected_for_more_than_one_device()
    {
        // GD-02e: không còn mẫu mã — mẫu tên phải có {n} để mỗi thiết bị một tên
        Assert.Equal(BatchError.NameTemplateNeedsNumber, DeviceBatchGenerator.Expand("10.0.0.1", "10.0.0.2", 1, "KHO").Error);
        Assert.Null(DeviceBatchGenerator.Expand("10.0.0.1", "10.0.0.1", 1, "KHO").Error);
    }

    [Fact]
    public void Channel_template_replaces_all_tokens()
    {
        Assert.Equal("Kho DI03", DeviceBatchGenerator.ApplyChannelTemplate("{name} {kind}{n:00}", "Kho", "DI", 3));
        Assert.Equal("Cửa chính", DeviceBatchGenerator.ApplyChannelTemplate("Cửa chính", "Kho", "DI", 3));
    }
}
