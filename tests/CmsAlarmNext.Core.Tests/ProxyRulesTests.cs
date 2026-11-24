using CmsAlarmNext.Core.Media.Model;

namespace CmsAlarmNext.Core.Tests;

/// <summary>CAM-04: luật đăng ký luồng với VMS Core (các ca của <c>CoreRestartRules.Tests</c> bên VMSPro) và luật hook người xem.</summary>
public sealed class ProxyRulesTests
{
    private const string Url = "rtsp://admin:mk@10.0.0.1/live";
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, "{\"code\":0}", AddProxyOutcome.Ok, null)]
    [InlineData(true, "{\n\t\"code\" : 0,\n\t\"data\" : { \"key\" : \"x\" } }", AddProxyOutcome.Ok, null)]
    [InlineData(true, "{\"code\":-1,\"msg\":\"This stream already exists\"}", AddProxyOutcome.AlreadyExists, null)]
    [InlineData(true, "{\"code\":-1,\"msg\":\"OPTIONS:401 Unauthorized\"}", AddProxyOutcome.Failed, StreamFailure.Unauthorized)]
    [InlineData(true, "{\"code\":-1,\"msg\":\"DESCRIBE:404 Stream Not Found\"}", AddProxyOutcome.Failed, StreamFailure.NotFound)]
    [InlineData(true, "{\"code\":-1,\"msg\":\"connection refused\"}", AddProxyOutcome.Failed, StreamFailure.Refused)]
    [InlineData(true, "{\"code\":-1,\"msg\":\"play rtsp timeout\"}", AddProxyOutcome.Failed, StreamFailure.Timeout)]
    [InlineData(true, "{\"code\":-1}", AddProxyOutcome.Failed, StreamFailure.Other)]
    [InlineData(true, "", AddProxyOutcome.Unknown, null)]
    [InlineData(true, "<html>", AddProxyOutcome.Unknown, null)]
    [InlineData(true, "{\"code\":\"0\"}", AddProxyOutcome.Unknown, null)]
    [InlineData(true, "[]", AddProxyOutcome.Unknown, null)]
    [InlineData(false, "{\"code\":0}", AddProxyOutcome.Unknown, null)]   // không có trả lời HTTP thành công ⇒ không rõ, không phải hỏng
    public void Add_replies_are_classified(bool httpOk, string content, AddProxyOutcome outcome, StreamFailure? failure)
    {
        Assert.Equal(new AddProxyReply(outcome, failure), ProxyRules.Classify(httpOk, content));
    }

    [Theory]
    [InlineData(1, Url, true, null, AlreadyExistsDecision.Accept)]
    [InlineData(1, Url, false, true, AlreadyExistsDecision.Accept)]                          // chưa xác nhận nhưng đang có hình
    [InlineData(1, Url, false, false, AlreadyExistsDecision.RetryLater)]                     // có thể còn ở lần kéo đầu
    [InlineData(1, Url, false, null, AlreadyExistsDecision.RetryLater)]                      // không hỏi được ⇒ không gỡ
    [InlineData(0, Url, true, true, AlreadyExistsDecision.Replace)]                          // sổ của phiên Core cũ
    [InlineData(1, "rtsp://admin:KHAC@10.0.0.1/live", true, true, AlreadyExistsDecision.Replace)]   // cùng địa chỉ, khác mật khẩu
    public void Already_exists_is_trusted_only_when_our_book_matches(
        long bookSession, string bookUrl, bool confirmed, bool? online, AlreadyExistsDecision expected)
    {
        Assert.Equal(expected, ProxyRules.DecideAlreadyExists(new ProxyRecord(bookSession, bookUrl, confirmed), 1, Url, online));
        Assert.Equal(AlreadyExistsDecision.Replace, ProxyRules.DecideAlreadyExists(null, 1, Url, online));
    }

    [Fact]
    public void Unknown_result_never_hides_evidence_of_an_older_proxy()
    {
        var old = new ProxyRecord(1, "rtsp://cu/live", true);

        Assert.Equal(new ProxyRecord(1, Url, false), ProxyRules.MergeUnknownAdd(null, 1, Url));
        Assert.Equal(new ProxyRecord(2, Url, false), ProxyRules.MergeUnknownAdd(old, 2, Url));
        Assert.Same(old, ProxyRules.MergeUnknownAdd(old, 1, Url));
        // Chuỗi: A xác nhận → thêm B chưa rõ → thử B gặp "already exists" ⇒ phải thay, không được coi là B
        Assert.Equal(AlreadyExistsDecision.Replace, ProxyRules.DecideAlreadyExists(ProxyRules.MergeUnknownAdd(old, 1, Url), 1, Url, true));
    }

    [Fact]
    public void Accepted_stream_is_not_added_again_when_it_goes_missing()
    {
        Assert.False(ProxyRules.ShouldAdd(new ProxyRecord(1, Url, true), 1, Url, null, Now));
        Assert.True(ProxyRules.ShouldAdd(new ProxyRecord(1, Url, true), 2, Url, null, Now));      // Core khởi động lại
        Assert.True(ProxyRules.ShouldAdd(new ProxyRecord(1, "khác", true), 1, Url, null, Now));   // cấu hình đổi
        Assert.True(ProxyRules.ShouldAdd(null, 1, Url, null, Now));
        Assert.False(ProxyRules.ShouldAdd(null, 1, Url, Now.AddSeconds(1), Now));
        Assert.True(ProxyRules.ShouldAdd(null, 1, Url, Now, Now));
        Assert.True(ProxyRules.ShouldAdd(new ProxyRecord(1, Url, false), 1, Url, Now, Now));      // chưa rõ: đối chiếu lại khi tới hẹn
    }

    [Fact]
    public void Wrong_account_is_retried_rarely_and_everything_has_jitter()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), ProxyRules.RetryDelay(StreamFailure.Timeout, 0));
        Assert.Equal(TimeSpan.FromSeconds(75), ProxyRules.RetryDelay(null, 1));
        Assert.Equal(TimeSpan.FromSeconds(75), ProxyRules.RetryDelay(null, 9));
        Assert.Equal(TimeSpan.FromMinutes(10), ProxyRules.RetryDelay(StreamFailure.Unauthorized, 0));
    }

    [Fact]
    public void Book_does_not_print_the_account()
    {
        Assert.DoesNotContain("mk", new ProxyRecord(1, Url, true).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Stream_names_round_trip()
    {
        var id = Guid.NewGuid();

        Assert.True(CoreStreamName.TryParse(CoreStreamName.Of(id), out var main));
        Assert.True(CoreStreamName.TryParse(CoreStreamName.Of(id, sub: true), out var sub));
        Assert.Equal((id, id), (main, sub));
        Assert.EndsWith("_sub", CoreStreamName.Of(id, sub: true), StringComparison.Ordinal);
        Assert.False(CoreStreamName.TryParse(CoreStreamName.ForTest(id), out _));
        Assert.False(CoreStreamName.TryParse("cam1", out _));
        Assert.False(CoreStreamName.TryParse(null, out _));
    }

    // ───────────── Hook người xem RTSP

    [Theory]
    [InlineData("127.0.0.1", "")]
    [InlineData("::1", "")]
    [InlineData("::ffff:127.0.0.1", "")]
    [InlineData("192.168.1.20", "cms")]
    [InlineData("", "cms")]
    [InlineData(null, "cms")]
    public void Viewers_outside_this_machine_must_authenticate(string? ip, string realm)
    {
        var id = Guid.NewGuid();

        Assert.Equal(realm, CoreHookRules.RealmFor("cms", CoreStreamName.Of(id), ip, _ => Camera("admin", "mk")));
    }

    [Fact]
    public void Open_camera_stays_open_but_anything_doubtful_is_locked()
    {
        var stream = CoreStreamName.Of(Guid.NewGuid());
        string Realm(string? app, string? name, HookCamera? camera) => CoreHookRules.RealmFor(app, name, "192.168.1.20", _ => camera);

        Assert.Equal("", Realm("cms", stream, Camera("", null)));                                                 // camera không có tài khoản: như CMS cũ
        Assert.Equal("cms", Realm("cms", stream, null));                                                         // camera lạ
        Assert.Equal("cms", Realm("cms", stream, Camera("", null) with { Enabled = false }));                    // camera tắt
        Assert.Equal("cms", Realm("cms", stream, new HookCamera(true, "", new SecretValue(SecretState.Undecryptable, ""))));
        Assert.Equal("cms", Realm("live", stream, Camera("", null)));                                            // app khác
        Assert.Equal("cms", Realm("cms", "test123", Camera("", null)));                                          // luồng tạm
    }

    [Fact]
    public void Only_the_cameras_own_account_gets_a_digest_and_never_the_password()
    {
        var stream = CoreStreamName.Of(Guid.NewGuid());
        string? Ha1(string? user, HookCamera? camera, string realm = "cms", string? name = null) =>
            CoreHookRules.Ha1For("cms", name ?? stream, user, realm, _ => camera);

        var ha1 = Ha1("admin", Camera("admin", "mk"));
        Assert.Equal(CoreHookRules.Ha1("admin", "mk"), ha1);
        Assert.Matches("^[0-9a-f]{32}$", ha1);
        Assert.Null(Ha1("Admin", Camera("admin", "mk")));
        Assert.Null(Ha1(null, Camera("admin", "mk")));
        Assert.Null(Ha1("", Camera("", null)));
        Assert.Null(Ha1("admin", null));
        Assert.Null(Ha1("admin", Camera("admin", "mk") with { Enabled = false }));
        Assert.Null(Ha1("admin", new HookCamera(true, "admin", new SecretValue(SecretState.Undecryptable, ""))));
        Assert.Null(Ha1("admin", Camera("admin", "mk"), realm: "khác"));
        Assert.Null(Ha1("admin", Camera("admin", "mk"), name: "test1"));
        Assert.NotNull(Ha1("admin", Camera("admin", null)));   // có tài khoản, mật khẩu trống thật (khác "không giải mã được")
    }

    [Fact]
    public void Ha1_is_md5_of_user_realm_password()
    {
        // Giá trị độc lập: md5("admin:cms:mk")
        Assert.Equal(
            Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData("admin:cms:mk"u8)), CoreHookRules.Ha1("admin", "mk"));
    }

    private static HookCamera Camera(string user, string? password) =>
        new(true, user, password is null ? new SecretValue(SecretState.None, "") : new SecretValue(SecretState.Available, password));
}
