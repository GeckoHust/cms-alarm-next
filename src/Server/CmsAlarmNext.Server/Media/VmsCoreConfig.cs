using System.Globalization;

namespace CmsAlarmNext.Server.Media;

/// <summary>
/// Nội dung <c>config.ini</c> của VMS Core (theo cấu hình CMS cũ): chỉ RTSP, mọi giao thức khác tắt (cổng 0), API chỉ nhận máy này, không ghi log API, hook về CMS.
/// Khác CMS cũ: <c>on_publish</c> có hook (luôn từ chối) — để trống thì Core cho bất kỳ ai trong LAN đẩy luồng vào.
/// </summary>
internal static class VmsCoreConfig
{
    /// <param name="loopbackOnly">true = cả RTSP cũng chỉ nghe 127.0.0.1 (chạy thử).</param>
    /// <param name="hookBase">Địa chỉ gốc của hook, kết thúc bằng <c>/</c>.</param>
    public static string Build(string secret, int httpPort, int rtspPort, Uri hookBase, bool loopbackOnly)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        ArgumentNullException.ThrowIfNull(hookBase);
        return Template
            .Replace("{SECRET}", secret, StringComparison.Ordinal)
            .Replace("{HTTP_PORT}", httpPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{RTSP_PORT}", rtspPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{LISTEN}", loopbackOnly ? "127.0.0.1" : "::", StringComparison.Ordinal)
            .Replace("{HOOK}", hookBase.AbsoluteUri, StringComparison.Ordinal)
            .ReplaceLineEndings("\r\n");
    }

    private const string Template = """
        ; Ghi bởi CMS Alarm Next mỗi lần chạy VMS Core — không sửa tay
        [api]
        apiDebug=0
        defaultSnap=./www/logo.png
        downloadRoot=./www
        secret={SECRET}
        snapRoot=./www/snap/

        [ffmpeg]
        bin=
        restart_sec=0

        [general]
        enableVhost=0
        enable_ffmpeg_log=0
        flowThreshold=1024
        listen_ip={LISTEN}
        maxStreamWaitMS=15000
        mediaServerId=cms_alarm_next
        mergeWriteMS=0
        resetWhenRePlay=1
        streamNoneReaderDelayMS=60000
        unready_frame_cache=100
        wait_add_track_ms=3000
        wait_track_ready_ms=10000

        [hook]
        alive_interval=30.000000
        enable=1
        on_flow_report=
        on_http_access=
        on_play=
        on_publish={HOOK}on_publish
        on_record_mp4=
        on_record_ts=
        on_rtp_server_timeout=
        on_rtsp_auth={HOOK}on_rtsp_auth
        on_rtsp_realm={HOOK}on_rtsp_realm
        on_send_rtp_stopped=
        on_server_exited=
        on_server_keepalive=
        on_server_started=
        on_shell_login=
        on_stream_changed=
        on_stream_none_reader=
        on_stream_not_found=
        retry=1
        retry_delay=3.000000
        timeoutSec=10

        [http]
        allow_cross_domains=0
        allow_ip_range=::1,127.0.0.1
        charSet=utf-8
        dirMenu=0
        keepAliveSecond=15
        maxReqSize=40960
        port={HTTP_PORT}
        rootPath=./www
        sendBufSize=65536
        sslport=0

        [onvif]
        port=0

        [protocol]
        add_mute_audio=0
        auto_close=0
        continue_push_ms=15000
        enable_audio=0
        enable_fmp4=0
        enable_hls=0
        enable_hls_fmp4=0
        enable_mp4=0
        enable_rtmp=0
        enable_rtsp=1
        enable_ts=0
        modify_stamp=2
        rtsp_demand=0

        [rtc]
        port=0
        tcpPort=0
        icePort=0
        iceTcpPort=0
        signalingPort=0
        signalingSslPort=0
        enableTurn=0

        [rtmp]
        port=0
        sslport=0

        [rtp_proxy]
        port=0

        [rtsp]
        authBasic=0
        directProxy=1
        handshakeSecond=30
        keepAliveSecond=30
        lowLatency=0
        port={RTSP_PORT}
        rtpTransportType=-1
        sslport=0

        [shell]
        port=0

        [srt]
        port=0

        """;
}
