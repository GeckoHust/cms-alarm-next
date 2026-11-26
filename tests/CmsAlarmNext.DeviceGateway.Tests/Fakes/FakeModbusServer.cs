using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace CmsAlarmNext.DeviceGateway.Tests.Fakes;

/// <summary>
/// Modbus TCP server giả trên loopback (cổng ngẫu nhiên): FC01 đọc coil, FC05 ghi coil. Không mở cổng ra mạng ngoài.
/// </summary>
internal sealed class FakeModbusServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accept;

    public FakeModbusServer()
    {
        _listener.Start();
        _accept = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Coil theo địa chỉ giao thức (đánh số từ 0). Mặc định 64 coil = off.</summary>
    public bool[] Coils { get; } = new bool[64];

    /// <summary>Yêu cầu đã nhận: (function, địa chỉ, số lượng / giá trị).</summary>
    public ConcurrentQueue<(byte Function, ushort Address, ushort Value)> Requests { get; } = new();

    /// <summary>Trả mã lỗi Modbus cho FC05 (vd 2 = địa chỉ không hợp lệ).</summary>
    public byte? WriteException { get; set; }

    /// <summary>Không trả lời FC05 (mô phỏng thiết bị treo).</summary>
    public bool HangOnWrite { get; set; }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        try
        {
            await _accept;
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token);
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var header = new byte[8];
                    await stream.ReadExactlyAsync(header, _stop.Token);
                    var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
                    var body = new byte[length - 2];
                    await stream.ReadExactlyAsync(body, _stop.Token);

                    var function = header[7];
                    var address = BinaryPrimitives.ReadUInt16BigEndian(body.AsSpan(0));
                    var value = BinaryPrimitives.ReadUInt16BigEndian(body.AsSpan(2));
                    Requests.Enqueue((function, address, value));

                    byte[] response;
                    if (function == 0x01)
                    {
                        var byteCount = (value + 7) / 8;
                        response = new byte[1 + byteCount];
                        response[0] = (byte)byteCount;
                        for (var i = 0; i < value; i++)
                        {
                            if (Coils[address + i])
                            {
                                response[1 + (i / 8)] |= (byte)(1 << (i % 8));
                            }
                        }
                    }
                    else if (function == 0x05)
                    {
                        if (HangOnWrite)
                        {
                            continue;
                        }

                        if (WriteException is { } code)
                        {
                            await WriteAsync(stream, header, 0x85, [code]);
                            continue;
                        }

                        Coils[address] = value == 0xFF00;
                        response = body;
                    }
                    else
                    {
                        await WriteAsync(stream, header, (byte)(function | 0x80), [1]);
                        continue;
                    }

                    await WriteAsync(stream, header, function, response);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or EndOfStreamException or ObjectDisposedException)
            {
                // Client đóng kết nối hoặc server dừng.
            }
        }
    }

    private async Task WriteAsync(NetworkStream stream, byte[] requestHeader, byte function, byte[] payload)
    {
        var frame = new byte[8 + payload.Length];
        requestHeader.AsSpan(0, 4).CopyTo(frame);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4), (ushort)(2 + payload.Length));
        frame[6] = requestHeader[6];
        frame[7] = function;
        payload.CopyTo(frame, 8);
        await stream.WriteAsync(frame, _stop.Token);
    }
}
