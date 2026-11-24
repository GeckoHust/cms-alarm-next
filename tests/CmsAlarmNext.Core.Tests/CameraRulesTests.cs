using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-01: luật từng loại camera, máy chủ VMS Pro, điều kiện giữ mật khẩu cũ.</summary>
public sealed class CameraRulesTests
{
    [Fact]
    public void Valid_drafts_of_every_type_pass()
    {
        CameraDraft[] drafts =
        [
            RtspUrlsTests.Vms(Guid.NewGuid(), Guid.NewGuid()),
            RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.5", 554, 1),
            RtspUrlsTests.Vendor(CameraType.Dahua, "cam.local", 8554, 16),
            RtspUrlsTests.Vendor(CameraType.Uniview, "10.0.0.6", 554, 1),
            RtspUrlsTests.Vendor(CameraType.UniviewNvr, "10.0.0.7", 554, 64),
            RtspUrlsTests.Custom("rtsp://10.0.0.8/live", "rtsp://10.0.0.8/sub"),
        ];

        Assert.All(drafts, d => Assert.Empty(CameraRules.Validate(CameraRules.Normalize(d))));
        Assert.Equal(Enum.GetValues<CameraType>().Order(), drafts.Select(d => d.Type).Order());
    }

    [Theory]
    [InlineData("", 554, 1, CameraIssue.HostInvalid)]
    [InlineData("a b", 554, 1, CameraIssue.HostInvalid)]
    [InlineData("10.0.0.5", 0, 1, CameraIssue.PortInvalid)]
    [InlineData("10.0.0.5", 65536, 1, CameraIssue.PortInvalid)]
    [InlineData("10.0.0.5", 554, 0, CameraIssue.ChannelInvalid)]
    [InlineData("10.0.0.5", 554, 1025, CameraIssue.ChannelInvalid)]
    public void Vendor_fields_are_checked(string host, int port, int channel, CameraIssue expected)
    {
        var problems = CameraRules.Validate(CameraRules.Normalize(RtspUrlsTests.Vendor(CameraType.Hikvision, host, port, channel)));

        Assert.Equal(expected, Assert.Single(problems).Issue);
    }

    [Fact]
    public void Vms_channel_needs_a_server_and_a_channel()
    {
        var problems = CameraRules.Validate(RtspUrlsTests.Vms(Guid.Empty, Guid.Empty));

        Assert.Equal(
            [new CameraProblem(CameraIssue.VmsServerRequired, CameraField.VmsServer), new CameraProblem(CameraIssue.VmsChannelRequired, CameraField.VmsChannel)],
            problems);
    }

    [Fact]
    public void Connection_must_match_the_type()
    {
        var wrong = RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.5", 554, 1) with { Type = CameraType.VmsPro };

        Assert.Equal(new CameraProblem(CameraIssue.TypeMismatch, CameraField.Type), Assert.Single(CameraRules.Validate(wrong)));
    }

    [Fact]
    public void Custom_links_must_not_carry_an_account_and_normalising_does_not_drop_it_silently()
    {
        var draft = CameraRules.Normalize(RtspUrlsTests.Custom("rtsp://admin:secret@10.0.0.5/live", "rtsp://10.0.0.5/pwd=1"));

        Assert.Equal(
            [new CameraProblem(CameraIssue.UrlHasCredentials, CameraField.MainUrl), new CameraProblem(CameraIssue.UrlHasPassword, CameraField.SubUrl)],
            CameraRules.Validate(draft));
        Assert.DoesNotContain("secret", draft.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Normalise_trims_drops_empty_sub_link_and_the_account_of_a_vms_channel()
    {
        var custom = CameraRules.Normalize(RtspUrlsTests.Custom(" RTSP://CAM/live ", "  ") with { Name = "  Cổng ", Username = " admin " });
        var vms = CameraRules.Normalize(RtspUrlsTests.Vms(Guid.NewGuid(), Guid.NewGuid()) with { Username = "ai đó" });

        Assert.Equal(("Cổng", "admin", new CustomRtspConnection("rtsp://cam/live", null)), (custom.Name, custom.Username, custom.Connection));
        Assert.Equal(string.Empty, vms.Username);
    }

    [Fact]
    public void Names_and_notes_have_limits()
    {
        var draft = RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.5", 554, 1) with { Name = " ", Note = new string('x', CameraDraft.MaxNoteLength + 1) };

        Assert.Equal(
            [new CameraProblem(CameraIssue.NameRequired, CameraField.Name), new CameraProblem(CameraIssue.TextTooLong, CameraField.Note)],
            CameraRules.Validate(CameraRules.Normalize(draft)));
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("127.1.2.3")]
    [InlineData("::1")]
    [InlineData("0.0.0.0")]
    public void Vms_server_must_not_be_loopback(string host)
    {
        var problems = CameraRules.Validate(CameraRules.Normalize(Server(host)));

        Assert.Equal(new CameraProblem(CameraIssue.HostLoopback, CameraField.Host), Assert.Single(problems));
    }

    [Fact]
    public void Vms_server_fields_are_checked()
    {
        var problems = CameraRules.Validate(CameraRules.Normalize(new VmsServerDraft(" ", "a b", 0, " ")));

        Assert.Equal([CameraIssue.NameRequired, CameraIssue.HostInvalid, CameraIssue.PortInvalid, CameraIssue.UsernameRequired], problems.Select(p => p.Issue));
        Assert.Empty(CameraRules.Validate(CameraRules.Normalize(Server("192.168.1.10"))));
    }

    [Fact]
    public void Saved_password_is_kept_only_for_the_same_endpoints_and_account()
    {
        var before = RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.5", 554, 1);

        Assert.True(CameraRules.CanKeepPassword(before, before with { Name = "đổi tên" }));
        Assert.True(CameraRules.CanKeepPassword(before, RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.5", 554, 9)));   // cùng máy, đổi hãng / kênh
        Assert.False(CameraRules.CanKeepPassword(before, RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.6", 554, 1)));
        Assert.False(CameraRules.CanKeepPassword(before, RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.5", 8554, 1)));
        Assert.False(CameraRules.CanKeepPassword(before, before with { Username = "Admin" }));
        // Link phụ trỏ sang máy khác: mật khẩu cũ sẽ bị gửi tới máy đó
        Assert.False(CameraRules.CanKeepPassword(before, RtspUrlsTests.Custom("rtsp://10.0.0.5/live", "rtsp://10.9.9.9/sub")));
        Assert.False(CameraRules.CanKeepPassword(before, RtspUrlsTests.Vms(Guid.NewGuid(), Guid.NewGuid()) with { Username = "admin" }));

        var server = Server("192.168.1.10");
        Assert.True(CameraRules.CanKeepPassword(server, server with { Name = "x" }));
        Assert.False(CameraRules.CanKeepPassword(server, server with { ApiPort = 1 }));
        Assert.False(CameraRules.CanKeepPassword(server, server with { Username = "khác" }));
    }

    [Fact]
    public void Secrets_are_not_printed()
    {
        Assert.DoesNotContain("bí mật", SecretChange.Set("bí mật").ToString(), StringComparison.Ordinal);
        Assert.Same(SecretChange.Clear, SecretChange.Set(string.Empty));
        var row = new CameraRow(Guid.NewGuid(), 1, RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.5", 554, 1), "ENC1:abc", false);
        Assert.DoesNotContain("ENC1", row.ToString(), StringComparison.Ordinal);
        Assert.True(row.ToCamera().HasPassword);
    }

    internal static VmsServerDraft Server(string host, string name = "VMS") => new(name, host, VmsServerDraft.DefaultApiPort, "cms");
}
