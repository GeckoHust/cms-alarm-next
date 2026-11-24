using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-03: đối chiếu danh sách kênh VMS Pro với danh mục camera.</summary>
public sealed class VmsChannelPlannerTests
{
    private static readonly Guid Server = Guid.NewGuid();

    [Fact]
    public void Channels_are_classified_and_sorted_by_name()
    {
        var added = Guid.NewGuid();
        var missing = Guid.NewGuid();
        var catalog = Catalog(
            Row(RtspUrlsTests.Vms(Server, added, "Đã thêm")),
            Row(RtspUrlsTests.Vms(Server, missing, "Z mất")),
            Row(RtspUrlsTests.Vendor(CameraType.Hikvision, "10.0.0.7", 554, 1) with { Name = "Trực tiếp 7" }));

        var plan = VmsChannelPlanner.Plan(catalog, Server,
            [Channel(Guid.NewGuid(), "C mới", "10.0.0.9"), Channel(added, "B", "10.0.0.8"), Channel(Guid.NewGuid(), "A trùng", "10.0.0.7")]);

        Assert.Equal(["A trùng", "B", "C mới", "Z mất"], plan.Select(p => p.Name));
        Assert.Equal(
            [VmsChannelAvailability.SameIpAsDirect, VmsChannelAvailability.Added, VmsChannelAvailability.New, VmsChannelAvailability.MissingOnVms],
            plan.Select(p => p.Availability));
        Assert.Equal([true, false, true, false], plan.Select(p => p.CanAdd));
        Assert.Equal("Trực tiếp 7", plan[0].OtherCameraName);
        Assert.NotNull(plan[1].CameraId);
        Assert.Equal((missing, VmsChannelState.Unknown), (plan[3].ChannelId, plan[3].State));
    }

    [Fact]
    public void Deleted_camera_and_camera_of_another_server_do_not_block_the_channel()
    {
        var channel = Guid.NewGuid();
        var catalog = Catalog(
            Row(RtspUrlsTests.Vms(Server, channel)) with { Deleted = true },
            Row(RtspUrlsTests.Vms(Guid.NewGuid(), channel)),
            Row(RtspUrlsTests.Vendor(CameraType.Dahua, "10.0.0.7", 554, 1)) with { Deleted = true });

        Assert.Equal(VmsChannelAvailability.New, Assert.Single(VmsChannelPlanner.Plan(catalog, Server, [Channel(channel, "K", "10.0.0.7")])).Availability);
    }

    [Fact]
    public void Same_ip_is_found_for_link_cameras_and_empty_ip_never_matches()
    {
        var catalog = Catalog(Row(RtspUrlsTests.Custom("rtsp://10.0.0.7:8554/live")));

        Assert.Equal(
            [VmsChannelAvailability.SameIpAsDirect, VmsChannelAvailability.New],
            VmsChannelPlanner.Plan(catalog, Server, [Channel(Guid.NewGuid(), "A", "10.0.0.7"), Channel(Guid.NewGuid(), "B", "")]).Select(p => p.Availability));
    }

    [Fact]
    public void Repeated_ids_from_vms_are_listed_once()
    {
        var id = Guid.NewGuid();

        Assert.Single(VmsChannelPlanner.Plan(CameraCatalogState.Empty, Server, [Channel(id, "A", ""), Channel(id, "A", "")]));
    }

    [Theory]
    [InlineData("  Cổng chính ", "10.0.0.1", "Cổng chính")]
    [InlineData("  ", "10.0.0.1", "10.0.0.1")]
    public void Draft_takes_the_channel_name(string name, string ip, string expected)
    {
        var site = Guid.NewGuid();
        var choice = Assert.Single(VmsChannelPlanner.Plan(CameraCatalogState.Empty, Server, [Channel(Guid.NewGuid(), name, ip)]));

        var draft = VmsChannelPlanner.ToDraft(Server, choice, site);

        Assert.Equal((expected, CameraType.VmsPro, site, true), (draft.Name, draft.Type, draft.SiteId!.Value, draft.Enabled));
        Assert.Equal(new VmsProConnection(Server, choice.ChannelId), draft.Connection);
        Assert.Empty(CameraRules.Validate(CameraRules.Normalize(draft)));
    }

    [Fact]
    public void Long_or_nameless_channels_still_give_a_valid_name()
    {
        var choice = new VmsChannelChoice(Guid.NewGuid(), new string('x', 500), "", "", VmsChannelState.Unknown, VmsChannelAvailability.New);

        Assert.Equal(CameraDraft.MaxNameLength, VmsChannelPlanner.ToDraft(Server, choice, null).Name.Length);
        Assert.Equal(choice.ChannelId.ToString(), VmsChannelPlanner.ToDraft(Server, choice with { Name = "" }, null).Name);
    }

    private static CameraCatalogState Catalog(params CameraRow[] rows) => CameraCatalogState.Create(rows, []);

    private static CameraRow Row(CameraDraft draft) => new(Guid.NewGuid(), 1, draft, null, false);

    private static VmsProChannel Channel(Guid id, string name, string ip) =>
        new(id, name, ip, "H264", "H264", true, false, false, VmsChannelState.Connected);
}
