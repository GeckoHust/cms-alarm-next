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
    [InlineData("KHO1-02", "KHO1-03")]
    [InlineData("A9", "A10")]
    [InlineData("X", "X-2")]
    [InlineData("HN-099", "HN-100")]
    public void Next_code_increments_trailing_number_and_keeps_width(string code, string expected) =>
        Assert.Equal(expected, DeviceBatchGenerator.NextCode(code, new HashSet<string>()));

    [Fact]
    public void Next_code_skips_codes_already_taken_ignoring_case()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "kho-03", "KHO-04" };

        Assert.Equal("KHO-05", DeviceBatchGenerator.NextCode("KHO-02", taken));
    }

    [Theory]
    [InlineData("KHO-{n:000}", 7, "KHO-007")]
    [InlineData("KHO-{n}", 12, "KHO-12")]
    [InlineData("ADAM", 3, "ADAM")]
    public void Template_replaces_number_token(string template, int number, string expected) =>
        Assert.Equal(expected, DeviceBatchGenerator.ApplyTemplate(template, number));

    [Fact]
    public void Range_crossing_subnet_skips_dot0_and_dot255()
    {
        var result = DeviceBatchGenerator.Expand("10.0.0.253", "10.0.1.2", 1, "K-{n:00}", "ADAM {n}");

        Assert.Null(result.Error);
        Assert.Equal(["10.0.0.253", "10.0.0.254", "10.0.1.1", "10.0.1.2"], result.Items.Select(i => i.Host));
        Assert.Equal(["K-01", "K-02", "K-03", "K-04"], result.Items.Select(i => i.Code));
        Assert.Equal("ADAM 4", result.Items[^1].Name);
    }

    [Theory]
    [InlineData("x", "10.0.0.5", BatchError.StartInvalid)]
    [InlineData("10.0.0.5", "10.0.0.255", BatchError.EndInvalid)]
    [InlineData("10.0.0.5", "10.0.0.4", BatchError.EndBeforeStart)]
    [InlineData("10.0.0.1", "10.0.10.1", BatchError.TooMany)]
    public void Invalid_ranges_are_rejected(string start, string end, BatchError expected)
    {
        var result = DeviceBatchGenerator.Expand(start, end, 1, "K-{n}", "N");

        Assert.Equal(expected, result.Error);
        Assert.Empty(result.Items);
    }

    [Fact]
    public void Code_template_without_number_is_rejected_for_more_than_one_device()
    {
        Assert.Equal(BatchError.CodeTemplateNeedsNumber, DeviceBatchGenerator.Expand("10.0.0.1", "10.0.0.2", 1, "KHO", "N").Error);
        Assert.Null(DeviceBatchGenerator.Expand("10.0.0.1", "10.0.0.1", 1, "KHO", "N").Error);
    }

    [Fact]
    public void Channel_template_replaces_all_tokens()
    {
        Assert.Equal("HN-001 DI03 Kho", DeviceBatchGenerator.ApplyChannelTemplate("{device} {kind}{n:00} {name}", "HN-001", "Kho", "DI", 3));
        Assert.Equal("Cửa chính", DeviceBatchGenerator.ApplyChannelTemplate("Cửa chính", "HN-001", "Kho", "DI", 3));
    }
}
