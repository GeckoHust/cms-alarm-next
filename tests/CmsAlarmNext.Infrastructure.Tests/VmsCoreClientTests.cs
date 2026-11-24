using System.Net;
using System.Text;
using System.Text.Json;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Infrastructure.Media;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>CAM-04: API VMS Core với tầng HTTP giả.</summary>
public sealed class VmsCoreClientTests : IDisposable
{
    private readonly FakeCore _core = new();
    private readonly VmsCoreClient _client;

    public VmsCoreClientTests() => _client = new VmsCoreClient(12345, "bi-mat", _core);

    public void Dispose() => _client.Dispose();

    [Fact]
    public async Task Secret_and_camera_link_travel_in_the_body_not_in_the_address()
    {
        _core.Body = "{\"code\":0}";

        Assert.Equal(AddProxyOutcome.Ok, (await _client.AddProxyAsync("cam1", "rtsp://admin:mk@10.0.0.1/live?channel=1&subtype=0", default)).Outcome);

        Assert.Equal("http://127.0.0.1:12345/index/api/addStreamProxy", _core.Addresses.Single());
        using var body = JsonDocument.Parse(_core.Requests.Single());
        Assert.Equal("bi-mat", body.RootElement.GetProperty("secret").GetString());
        Assert.Equal("rtsp://admin:mk@10.0.0.1/live?channel=1&subtype=0", body.RootElement.GetProperty("url").GetString());
        Assert.Equal(("cms", "cam1", 0), (
            body.RootElement.GetProperty("app").GetString(), body.RootElement.GetProperty("stream").GetString(), body.RootElement.GetProperty("rtp_type").GetInt32()));
    }

    [Fact]
    public async Task Every_request_has_a_content_length_core_cannot_read_chunked_bodies()
    {
        // Đo trên Core thật 2026-11-24: thân chunked ⇒ Core không trả lời
        await _client.PingAsync(default);
        await _client.AddProxyAsync("cam1", "rtsp://h/x", default);
        await _client.RemoveProxyAsync("cam1", default);
        await _client.GetStreamsAsync(default);

        Assert.Equal(4, _core.Lengths.Count);
        Assert.All(_core.Lengths, length => Assert.True(length > 0));
    }

    [Fact]
    public async Task Remove_names_the_full_key()
    {
        _core.Body = "{\"code\":0,\"data\":{\"flag\":true}}";

        Assert.True(await _client.RemoveProxyAsync("cam1", default));

        using var body = JsonDocument.Parse(_core.Requests.Single());
        Assert.Equal("__defaultVhost__/cms/cam1", body.RootElement.GetProperty("key").GetString());
        _core.Body = "{\"code\":-300,\"msg\":\"Please login first\"}";
        Assert.False(await _client.RemoveProxyAsync("cam1", default));
    }

    [Fact]
    public async Task Stream_list_reads_the_video_track()
    {
        _core.Body = """
            {"code":0,"data":[
              {"stream":"cam1","tracks":[{"codec_type":1,"codec_id_name":"mpeg4-generic"},{"codec_type":0,"codec_id_name":"H265","width":1920,"height":1080}]},
              {"stream":"cam2","tracks":[]},
              {"stream":"cam3"}, {"app":"x"}]}
            """;

        var streams = await _client.GetStreamsAsync(default);

        Assert.Equal(
            [new VmsCoreStream("cam1", "H265", 1920, 1080, true), new VmsCoreStream("cam2", "", 0, 0, false), new VmsCoreStream("cam3", "", 0, 0, false)],
            streams!.Values.OrderBy(s => s.Name));
    }

    [Theory]
    [InlineData("{\"code\":0}", true)]                 // Core bỏ "data" khi không có luồng nào — câu trả lời hợp lệ
    [InlineData("{\"code\":0,\"data\":[]}", true)]
    [InlineData("{\"code\":-1}", false)]
    [InlineData("", false)]
    [InlineData("<html>", false)]
    [InlineData("[]", false)]
    public async Task Failed_listing_is_null_never_an_empty_list(string body, bool valid)
    {
        _core.Body = body;

        var streams = await _client.GetStreamsAsync(default);

        Assert.Equal(valid, streams is not null);
        Assert.True(streams is null || streams.Count == 0);
    }

    [Fact]
    public async Task Network_failure_and_http_errors_are_unknown_not_failed()
    {
        _core.Throw = new HttpRequestException("Core vừa chết");
        Assert.Equal(AddProxyOutcome.Unknown, (await _client.AddProxyAsync("cam1", "rtsp://h/x", default)).Outcome);
        Assert.Null(await _client.GetStreamsAsync(default));
        Assert.False(await _client.PingAsync(default));
        Assert.False(await _client.RemoveProxyAsync("cam1", default));

        _core.Throw = null;
        _core.Status = HttpStatusCode.InternalServerError;
        Assert.Equal(AddProxyOutcome.Unknown, (await _client.AddProxyAsync("cam1", "rtsp://h/x", default)).Outcome);
    }

    [Fact]
    public async Task Ping_needs_code_zero()
    {
        _core.Body = "{\"code\":0,\"data\":[{}]}";
        Assert.True(await _client.PingAsync(default));
        _core.Body = "{\"code\":-100}";
        Assert.False(await _client.PingAsync(default));
    }

    [Fact]
    public async Task Caller_cancelling_is_not_swallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _client.GetStreamsAsync(cancelled.Token));
    }

    private sealed class FakeCore : HttpMessageHandler
    {
        public string Body { get; set; } = "{\"code\":0}";

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public Exception? Throw { get; set; }

        public List<string> Addresses { get; } = [];

        public List<string> Requests { get; } = [];

        public List<long?> Lengths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Addresses.Add(request.RequestUri!.AbsoluteUri);
            Lengths.Add(request.Headers.TransferEncodingChunked == true ? null : request.Content!.Headers.ContentLength);
            Requests.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return Throw is null
                ? new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") }
                : throw Throw;
        }
    }
}
