using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-01: mẫu link theo hãng, tách / chèn / che tài khoản, khoá luồng.</summary>
public sealed class RtspUrlsTests
{
    [Theory]
    [InlineData(CameraType.Hikvision, 1, "rtsp://10.0.0.5/PSIA/streaming/channels/101", "rtsp://10.0.0.5/PSIA/streaming/channels/102")]
    [InlineData(CameraType.Hikvision, 12, "rtsp://10.0.0.5/PSIA/streaming/channels/1201", "rtsp://10.0.0.5/PSIA/streaming/channels/1202")]
    [InlineData(CameraType.Dahua, 3, "rtsp://10.0.0.5/cam/realmonitor?channel=3&subtype=0", "rtsp://10.0.0.5/cam/realmonitor?channel=3&subtype=1")]
    [InlineData(CameraType.Uniview, 1, "rtsp://10.0.0.5/media/video1", "rtsp://10.0.0.5/media/video2")]
    [InlineData(CameraType.UniviewNvr, 4, "rtsp://10.0.0.5/unicast/c4/s0/live", "rtsp://10.0.0.5/unicast/c4/s1/live")]
    public void Vendor_links_follow_the_templates_used_by_vms_pro(CameraType type, int channel, string main, string sub)
    {
        var streams = RtspUrls.Streams(Vendor(type, "10.0.0.5", 554, channel));

        Assert.Equal(new RtspStreams(main, sub), streams);
    }

    [Fact]
    public void Non_default_port_and_ipv6_are_written_into_the_link()
    {
        Assert.Equal("rtsp://cam.local:8554/media/video1", RtspUrls.Streams(Vendor(CameraType.Uniview, "CAM.local", 8554, 1))!.Main);
        Assert.Equal("rtsp://[fe80::1]/media/video1", RtspUrls.Streams(Vendor(CameraType.Uniview, "fe80::1", 554, 1))!.Main);
    }

    [Fact]
    public void Vms_pro_channel_has_no_link_of_its_own()
    {
        Assert.Null(RtspUrls.Streams(Vms(Guid.NewGuid(), Guid.NewGuid())));
    }

    [Theory]
    [InlineData("rtsp://10.0.0.5/live", "rtsp://10.0.0.5/live", "10.0.0.5", 554, null, null)]
    [InlineData("  RTSP://CAM.Local:554/Live?A=1 ", "rtsp://cam.local/Live?A=1", "cam.local", 554, null, null)]
    [InlineData("rtsp://10.0.0.5:8554", "rtsp://10.0.0.5:8554", "10.0.0.5", 8554, null, null)]
    [InlineData("rtsp://10.0.0.5?ch=1", "rtsp://10.0.0.5?ch=1", "10.0.0.5", 554, null, null)]
    [InlineData("rtsp://admin:p%40ss@10.0.0.5/live", "rtsp://10.0.0.5/live", "10.0.0.5", 554, "admin", "p@ss")]
    [InlineData("rtsp://admin:p@ss:w@10.0.0.5/live", "rtsp://10.0.0.5/live", "10.0.0.5", 554, "admin", "p@ss:w")]
    [InlineData("rtsp://admin@10.0.0.5/live", "rtsp://10.0.0.5/live", "10.0.0.5", 554, "admin", null)]
    [InlineData("rtsp://[fe80::1]:8554/x", "rtsp://[fe80::1]:8554/x", "fe80::1", 8554, null, null)]
    public void Pasted_links_are_normalised_and_the_account_is_split_out(
        string text, string url, string host, int port, string? username, string? password)
    {
        Assert.True(RtspUrls.TryParse(text, out var parsed, out _));
        Assert.Equal(new ParsedRtspUrl(url, host, port, username, password), parsed);
    }

    [Theory]
    [InlineData("", CameraIssue.UrlInvalid)]
    [InlineData("http://10.0.0.5/live", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://10.0.0.5:0/live", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://10.0.0.5:99999/live", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://10.0.0.5:abc/live", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://10.0.0.5/li ve", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://10.0.0.5/live#x", CameraIssue.UrlInvalid)]
    [InlineData("rtsp://admin:a/b@10.0.0.5/live", CameraIssue.UrlInvalid)]   // mật khẩu có '/' phải nhập ở ô riêng
    [InlineData("rtsp://10.0.0.5/user=admin&password=abc&channel=1", CameraIssue.UrlHasPassword)]
    [InlineData("rtsp://10.0.0.5/live?PWD=abc", CameraIssue.UrlHasPassword)]
    public void Bad_links_are_rejected_with_a_reason(string text, CameraIssue expected)
    {
        Assert.False(RtspUrls.TryParse(text, out var parsed, out var issue));
        Assert.Null(parsed);
        Assert.Equal(expected, issue);
    }

    [Fact]
    public void Too_long_link_is_rejected()
    {
        Assert.False(RtspUrls.TryParse("rtsp://10.0.0.5/" + new string('a', CameraDraft.MaxUrlLength), out _, out var issue));
        Assert.Equal(CameraIssue.TextTooLong, issue);
    }

    [Theory]
    [InlineData("p@ss:/#?% ằ")]
    [InlineData("đơn giản")]
    [InlineData("")]
    public void Credentials_are_escaped_and_read_back_unchanged(string password)
    {
        var url = RtspUrls.WithCredentials("rtsp://10.0.0.5/live", "ad@min", password);

        Assert.True(RtspUrls.TryParse(url, out var parsed, out _));
        Assert.Equal(("rtsp://10.0.0.5/live", "ad@min", password), (parsed!.Url, parsed.Username, parsed.Password));
    }

    [Fact]
    public void No_username_leaves_the_link_untouched()
    {
        Assert.Equal("rtsp://10.0.0.5/live", RtspUrls.WithCredentials("rtsp://10.0.0.5/live", "", "bí mật"));
    }

    [Theory]
    [InlineData("lỗi mở rtsp://admin:secret@10.0.0.5/live: 401", "lỗi mở rtsp://***@10.0.0.5/live: 401")]
    [InlineData("rtsp://a:p@q@h/x và RTSP://b:secret@h2/y", "rtsp://***@h/x và RTSP://***@h2/y")]
    [InlineData("rtsp://10.0.0.5/live", "rtsp://10.0.0.5/live")]
    [InlineData(null, "")]
    public void Accounts_are_masked_in_any_text(string? text, string expected)
    {
        Assert.Equal(expected, RtspUrls.Mask(text));
    }

    [Fact]
    public void Stream_key_separates_channels_of_one_recorder_but_not_spelling_of_the_same_stream()
    {
        var dahua1 = Vendor(CameraType.Dahua, "10.0.0.5", 554, 1);
        var dahua2 = Vendor(CameraType.Dahua, "10.0.0.5", 554, 2);
        var sameAsCustom = CameraRules.Normalize(Custom("rtsp://10.0.0.5:554/cam/realmonitor?channel=1&subtype=0"));

        Assert.NotEqual(RtspUrls.StreamKey(dahua1), RtspUrls.StreamKey(dahua2));
        Assert.Equal(RtspUrls.StreamKey(dahua1), RtspUrls.StreamKey(sameAsCustom));
        Assert.Equal(RtspUrls.StreamKey(Vendor(CameraType.Uniview, "CAM.local", 554, 1)), RtspUrls.StreamKey(Vendor(CameraType.Uniview, "cam.LOCAL", 554, 1)));
        Assert.Matches("^[0-9a-f]{64}$", RtspUrls.StreamKey(dahua1));
    }

    [Fact]
    public void Stream_key_of_a_vms_channel_is_server_plus_channel()
    {
        var server = Guid.NewGuid();
        var channel = Guid.NewGuid();

        Assert.Equal(RtspUrls.StreamKey(Vms(server, channel)), RtspUrls.StreamKey(Vms(server, channel) with { Name = "tên khác" }));
        Assert.NotEqual(RtspUrls.StreamKey(Vms(server, channel)), RtspUrls.StreamKey(Vms(Guid.NewGuid(), channel)));
    }

    internal static CameraDraft Vendor(CameraType type, string host, int port, int channel, string username = "admin") =>
        new("Cam", type, new VendorConnection(host, port, channel), username, null, true, string.Empty);

    internal static CameraDraft Custom(string main, string? sub = null, string username = "admin") =>
        new("Cam", CameraType.CustomRtsp, new CustomRtspConnection(main, sub), username, null, true, string.Empty);

    internal static CameraDraft Vms(Guid server, Guid channel, string name = "Kênh") =>
        new(name, CameraType.VmsPro, new VmsProConnection(server, channel), string.Empty, null, true, string.Empty);
}
