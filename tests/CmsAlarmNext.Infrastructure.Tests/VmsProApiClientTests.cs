using System.Net;
using System.Text;
using System.Text.Json;
using CmsAlarmNext.Core.Media.Model;
using CmsAlarmNext.Core.Media.Ports;
using CmsAlarmNext.Infrastructure.Media;

namespace CmsAlarmNext.Infrastructure.Tests;

/// <summary>CAM-03: client VMS Pro với tầng HTTP giả — phiên, 401 / 403 / 503, trả lời hỏng, không lộ mật khẩu. Không mở kết nối thật.</summary>
public sealed class VmsProApiClientTests : IAsyncDisposable
{
    private const string Password = "mat-khau-bi-mat";
    private static readonly VmsProCredential Credential = new("10.1.1.1", 10243, "cms", Password);

    private readonly FakeVms _vms = new();
    private readonly FakeClock _clock = new();
    private readonly VmsProApiClient _client;

    public VmsProApiClientTests() => _client = new VmsProApiClient(_vms, _clock);

    public ValueTask DisposeAsync() => _client.DisposeAsync();

    [Fact]
    public async Task Camera_list_is_read_with_the_bare_token_and_pascal_case_fields()
    {
        var id = Guid.NewGuid();
        _vms.Cameras = $$"""
            {"code":0,"msg":"success","data":[
              {"Id":"{{id}}","Name":" Cổng ","IpAddress":"10.0.0.5","Codec":"H265","Codec2":"H264","Enable":true,"LicenseLimited":false,"CanPtz":true,"Status":2,
               "LiveVideoUrl":"rtsp://admin:secret@10.0.0.5/x"},
              {"id":"khong phai guid","Name":"bỏ"}, 5],"revision":7}
            """;

        var channels = await _client.GetChannelsAsync(Credential, true, default);

        Assert.Equal([new VmsProChannel(id, "Cổng", "10.0.0.5", "H265", "H264", true, false, true, VmsChannelState.Recording)], channels);
        Assert.Equal(["POST /vms/get_token", "GET /vms/get_camera_list"], _vms.Calls);
        Assert.Equal(["", "token-1"], _vms.Tokens);                     // token trần, không có "Bearer"
        Assert.All(_vms.ClientTypes, t => Assert.Equal("CmsAlarmNext", t));
        using var body = JsonDocument.Parse(_vms.LoginBodies[0]);
        Assert.Equal(("cms", Password), (body.RootElement.GetProperty("username").GetString(), body.RootElement.GetProperty("password").GetString()));
    }

    [Theory]
    [InlineData("\"Enable\":true", true)]
    [InlineData("\"Enable\":false", false)]
    [InlineData("\"Enable\":null", false)]   // VMS coi null là tắt
    [InlineData("\"Name\":\"x\"", true)]     // bản VMS cũ không có trường này
    public async Task Enable_flag_follows_vms(string field, bool expected)
    {
        _vms.Cameras = $$"""{"code":0,"data":[{"Id":"{{Guid.NewGuid()}}",{{field}}}]}""";

        Assert.Equal(expected, Assert.Single(await _client.GetChannelsAsync(Credential, true, default)).EnabledOnVms);
    }

    [Theory]
    [InlineData("-1", VmsChannelState.Offline)]
    [InlineData("0", VmsChannelState.Starting)]
    [InlineData("1", VmsChannelState.Connected)]
    [InlineData("2", VmsChannelState.Recording)]
    [InlineData("9", VmsChannelState.Unknown)]
    [InlineData("null", VmsChannelState.Unknown)]
    [InlineData("\"1\"", VmsChannelState.Unknown)]
    public async Task States_are_mapped_and_strange_values_stay_unknown(string value, VmsChannelState expected)
    {
        var id = Guid.NewGuid();
        _vms.States = $$"""{"code":0,"data":[{"Id":"{{id}}","CurrentState":{{value}}}]}""";

        Assert.Equal(expected, (await _client.GetStatesAsync(Credential, false, default))[id]);
    }

    [Fact]
    public async Task One_session_is_shared_by_every_command_even_in_parallel()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => i % 2 == 0
            ? (Task)_client.GetChannelsAsync(Credential, false, default)
            : _client.GetStatesAsync(Credential, true, default)));

        Assert.Single(_vms.LoginBodies);
    }

    [Fact]
    public async Task Another_password_gets_its_own_session_and_does_not_drop_the_first()
    {
        await _client.GetStatesAsync(Credential, true, default);
        await _client.GetStatesAsync(Credential with { Password = "khác" }, true, default);
        await _client.GetStatesAsync(Credential, true, default);

        Assert.Equal(2, _vms.LoginBodies.Count);
        Assert.Equal("token-1", _vms.Tokens[^1]);
    }

    [Fact]
    public async Task Lost_session_signs_in_again_once()
    {
        await _client.GetStatesAsync(Credential, true, default);
        _vms.ValidTokens.Clear();   // VMS khởi động lại: mất mọi phiên

        await _client.GetStatesAsync(Credential, false, default);

        Assert.Equal(2, _vms.LoginBodies.Count);
        Assert.Equal("token-2", _vms.Tokens[^1]);
    }

    [Fact]
    public async Task Session_refused_twice_is_an_error_not_a_loop()
    {
        _vms.RejectEveryToken = true;

        Assert.Equal(VmsProError.SessionRejected, await ErrorAsync(() => _client.GetStatesAsync(Credential, true, default)));
        Assert.Equal(2, _vms.LoginBodies.Count);
    }

    [Fact]
    public async Task Refused_login_stops_automatic_attempts_but_not_the_user()
    {
        _vms.LoginStatus = HttpStatusCode.Forbidden;

        Assert.Equal(VmsProError.LoginRefused, await ErrorAsync(() => _client.GetStatesAsync(Credential, false, default)));
        Assert.Equal(VmsProError.LoginRefused, await ErrorAsync(() => _client.GetStatesAsync(Credential, false, default)));
        Assert.Single(_vms.LoginBodies);                                   // hỏi định kỳ không thử lại (tránh khoá tài khoản VMS)
        Assert.Equal(VmsProError.LoginRefused, await ErrorAsync(() => _client.GetChannelsAsync(Credential, true, default)));
        Assert.Equal(2, _vms.LoginBodies.Count);                           // người dùng bấm thì thử

        _clock.Advance(VmsProApiClient.RefusedLoginHold + TimeSpan.FromSeconds(1));
        _vms.LoginStatus = HttpStatusCode.OK;
        await _client.GetStatesAsync(Credential, false, default);
        Assert.Equal(3, _vms.LoginBodies.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, VmsProError.Busy)]
    [InlineData(HttpStatusCode.NotFound, VmsProError.NotSupported)]
    [InlineData(HttpStatusCode.Forbidden, VmsProError.Rejected)]
    [InlineData(HttpStatusCode.InternalServerError, VmsProError.InvalidResponse)]
    [InlineData(HttpStatusCode.Redirect, VmsProError.InvalidResponse)]   // không theo chuyển hướng
    public async Task Http_errors_are_told_apart(HttpStatusCode status, VmsProError expected)
    {
        _vms.DataStatus = status;

        Assert.Equal(expected, await ErrorAsync(() => _client.GetChannelsAsync(Credential, true, default)));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, VmsProError.Busy)]
    [InlineData(HttpStatusCode.Unauthorized, VmsProError.LoginRefused)]
    public async Task Login_errors_are_told_apart(HttpStatusCode status, VmsProError expected)
    {
        _vms.LoginStatus = status;

        Assert.Equal(expected, await ErrorAsync(() => _client.GetChannelsAsync(Credential, true, default)));
    }

    [Theory]
    [InlineData("<html>proxy</html>", VmsProError.InvalidResponse)]
    [InlineData("", VmsProError.InvalidResponse)]
    [InlineData("[]", VmsProError.InvalidResponse)]
    [InlineData("{\"data\":[]}", VmsProError.InvalidResponse)]
    [InlineData("{\"code\":0}", VmsProError.InvalidResponse)]              // thiếu danh sách ≠ không có camera
    [InlineData("{\"code\":0,\"data\":null}", VmsProError.InvalidResponse)]
    [InlineData("{\"code\":-1,\"msg\":\"Không có quyền truy cập Site này\"}", VmsProError.Rejected)]
    public async Task Broken_answers_never_become_an_empty_list(string body, VmsProError expected)
    {
        _vms.Cameras = body;

        Assert.Equal(expected, await ErrorAsync(() => _client.GetChannelsAsync(Credential, true, default)));
    }

    [Fact]
    public async Task Empty_list_is_a_valid_answer()
    {
        _vms.Cameras = "{\"code\":0,\"data\":[]}";

        Assert.Empty(await _client.GetChannelsAsync(Credential, true, default));
    }

    [Fact]
    public async Task Oversized_answer_is_refused()
    {
        _vms.Cameras = new string('x', VmsProApiClient.MaxResponseBytes + 1);

        Assert.Equal(VmsProError.InvalidResponse, await ErrorAsync(() => _client.GetChannelsAsync(Credential, true, default)));
    }

    [Fact]
    public async Task Connection_failure_and_timeout_are_told_apart_from_the_caller_cancelling()
    {
        _vms.Throw = new HttpRequestException(HttpRequestError.ConnectionError, "từ chối kết nối");
        Assert.Equal(VmsProError.Unreachable, await ErrorAsync(() => _client.GetStatesAsync(Credential, true, default)));

        _vms.Throw = new TaskCanceledException("hết giờ");
        Assert.Equal(VmsProError.Timeout, await ErrorAsync(() => _client.GetStatesAsync(Credential, true, default)));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _client.GetStatesAsync(Credential, true, cancelled.Token));
    }

    [Fact]
    public async Task Login_without_a_token_is_an_error()
    {
        _vms.LoginBody = "{\"code\":0,\"data\":{}}";

        Assert.Equal(VmsProError.InvalidResponse, await ErrorAsync(() => _client.GetStatesAsync(Credential, true, default)));
    }

    [Fact]
    public async Task Errors_never_contain_the_password_or_the_token()
    {
        var messages = new List<string>();
        foreach (var status in new[] { HttpStatusCode.ServiceUnavailable, HttpStatusCode.NotFound, HttpStatusCode.Forbidden, HttpStatusCode.BadGateway })
        {
            _vms.DataStatus = status;
            messages.Add((await Assert.ThrowsAsync<VmsProException>(() => _client.GetStatesAsync(Credential, true, default))).ToString());
        }

        _vms.LoginStatus = HttpStatusCode.Forbidden;
        messages.Add((await Assert.ThrowsAsync<VmsProException>(
            () => _client.GetStatesAsync(Credential with { Username = "khác" }, true, default))).ToString());

        Assert.All(messages, m =>
        {
            Assert.DoesNotContain(Password, m, StringComparison.Ordinal);
            Assert.DoesNotContain("token-", m, StringComparison.Ordinal);
            Assert.Contains("10.1.1.1:10243", m, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Idle_session_is_signed_out_and_the_next_call_signs_in_again()
    {
        await _client.GetStatesAsync(Credential, true, default);
        await _client.LogoutIdleAsync();
        Assert.DoesNotContain("POST /vms/logout", _vms.Calls);

        _clock.Advance(VmsProApiClient.IdleLogout);
        await _client.LogoutIdleAsync();
        await _client.LogoutIdleAsync();

        Assert.Single(_vms.Calls, c => c == "POST /vms/logout");
        Assert.Equal("token-1", _vms.Tokens[^1]);
        await _client.GetStatesAsync(Credential, true, default);
        Assert.Equal(2, _vms.LoginBodies.Count);
    }

    [Fact]
    public async Task Closing_signs_out_once_and_a_dead_server_does_not_block_it()
    {
        await _client.GetStatesAsync(Credential, true, default);
        _vms.Throw = new HttpRequestException("máy chủ đã tắt");

        await _client.DisposeAsync();
        await _client.DisposeAsync();

        Assert.Single(_vms.Calls, c => c == "POST /vms/logout");
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _client.GetStatesAsync(Credential, true, default));
    }

    private static async Task<VmsProError> ErrorAsync(Func<Task> call) => (await Assert.ThrowsAsync<VmsProException>(call)).Error;

    private sealed class FakeClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FakeVms : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private int _tokens;

        public string Cameras { get; set; } = "{\"code\":0,\"data\":[]}";

        public string States { get; set; } = "{\"code\":0,\"data\":[]}";

        public string? LoginBody { get; set; }

        public HttpStatusCode LoginStatus { get; set; } = HttpStatusCode.OK;

        public HttpStatusCode DataStatus { get; set; } = HttpStatusCode.OK;

        public bool RejectEveryToken { get; set; }

        public Exception? Throw { get; set; }

        public HashSet<string> ValidTokens { get; } = [];

        public List<string> Calls { get; } = [];

        public List<string> Tokens { get; } = [];

        public List<string> ClientTypes { get; } = [];

        public List<string> LoginBodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = request.RequestUri!.AbsolutePath;
            var token = request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : string.Empty;
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            await Task.Yield();
            lock (_gate)
            {
                Calls.Add($"{request.Method} {path}");
                Tokens.Add(token);
                ClientTypes.Add(request.Headers.GetValues("X-Client-Type").Single());
                if (Throw is not null)
                {
                    throw Throw;
                }

                if (path == "/vms/get_token")
                {
                    LoginBodies.Add(body);
                    if (LoginStatus != HttpStatusCode.OK)
                    {
                        return new HttpResponseMessage(LoginStatus);
                    }

                    var issued = $"token-{++_tokens}";
                    ValidTokens.Add(issued);
                    return Json(LoginBody ?? $$"""{"code":0,"msg":"","data":{"token":"{{issued}}","expires_in":360} }""");
                }

                if (path == "/vms/logout")
                {
                    ValidTokens.Remove(token);
                    return Json("{\"code\":0,\"msg\":\"\"}");
                }

                if (RejectEveryToken || !ValidTokens.Contains(token))
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                return DataStatus != HttpStatusCode.OK
                    ? new HttpResponseMessage(DataStatus)
                    : Json(path == "/vms/get_camera_list" ? Cameras : States);
            }
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
