using System.Buffers.Binary;
using System.Net.Sockets;

namespace CmsAlarmNext.DeviceGateway.Drivers.Adam;

/// <summary>Thiết bị trả mã lỗi Modbus (yêu cầu đã tới thiết bị và bị từ chối).</summary>
public sealed class ModbusException(byte functionCode, byte exceptionCode)
    : Exception($"Thiết bị trả lỗi Modbus: hàm 0x{functionCode:X2}, mã lỗi {exceptionCode}")
{
    public byte FunctionCode { get; } = functionCode;

    public byte ExceptionCode { get; } = exceptionCode;
}

/// <summary>
/// Client Modbus TCP tối thiểu (FC01 đọc coil, FC05 ghi một coil). Địa chỉ là địa chỉ giao thức, đánh số từ 0.
/// Các yêu cầu được tuần tự hoá — vòng đọc và lệnh dùng chung một socket. Lỗi mạng / hết giờ / sai khung → kết nối bị đóng,
/// mọi yêu cầu sau ném <see cref="IOException"/> (người dùng tạo kết nối mới).
/// </summary>
public sealed class ModbusTcpClient : IAsyncDisposable
{
    private const byte ReadCoils = 0x01;
    private const byte WriteSingleCoil = 0x05;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeSpan _requestTimeout;
    private readonly byte _unitId;
    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private ushort _transactionId;
    private bool _broken;

    /// <param name="requestTimeout">Thời gian chờ mỗi yêu cầu (driver cũ: 1 s).</param>
    /// <param name="unitId">Unit id trong khung MBAP (ADAM-6000: 1).</param>
    public ModbusTcpClient(TimeSpan requestTimeout, byte unitId = 1)
    {
        _requestTimeout = requestTimeout;
        _unitId = unitId;
    }

    public bool IsConnected => _stream is not null && !_broken;

    public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            await tcp.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }

        _tcp = tcp;
        _stream = tcp.GetStream();
        _broken = false;
    }

    /// <summary>FC01: đọc <paramref name="count"/> coil từ địa chỉ <paramref name="address"/>.</summary>
    public async Task<bool[]> ReadCoilsAsync(ushort address, ushort count, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfZero(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, (ushort)2000);

        var request = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(0), address);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2), count);
        var response = await SendAsync(ReadCoils, request, cancellationToken).ConfigureAwait(false);

        var byteCount = (count + 7) / 8;
        if (response.Length != 1 + byteCount || response[0] != byteCount)
        {
            Break();
            throw new IOException($"Phản hồi FC01 sai độ dài: {response.Length} byte cho {count} coil");
        }

        var values = new bool[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = (response[1 + (i / 8)] & (1 << (i % 8))) != 0;
        }

        return values;
    }

    /// <summary>FC05: ghi một coil.</summary>
    public async Task WriteSingleCoilAsync(ushort address, bool value, CancellationToken cancellationToken)
    {
        var request = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(0), address);
        BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2), value ? (ushort)0xFF00 : (ushort)0x0000);
        var response = await SendAsync(WriteSingleCoil, request, cancellationToken).ConfigureAwait(false);

        // Thiết bị phản hồi lặp lại địa chỉ + giá trị.
        if (!response.AsSpan().SequenceEqual(request))
        {
            Break();
            throw new IOException("Phản hồi FC05 không khớp yêu cầu");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            Break();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<byte[]> SendAsync(byte function, byte[] payload, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var stream = _stream;
            if (stream is null || _broken)
            {
                throw new IOException("Kết nối Modbus đã đóng");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_requestTimeout);
            try
            {
                var id = unchecked(++_transactionId);
                var frame = new byte[8 + payload.Length];
                BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(0), id);
                BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2), 0); // protocol id
                BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4), (ushort)(2 + payload.Length));
                frame[6] = _unitId;
                frame[7] = function;
                payload.CopyTo(frame, 8);
                await stream.WriteAsync(frame, timeout.Token).ConfigureAwait(false);

                var header = new byte[8];
                await stream.ReadExactlyAsync(header, timeout.Token).ConfigureAwait(false);
                var responseId = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(0));
                var protocol = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2));
                var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
                if (responseId != id || protocol != 0 || length < 2 || length > 256)
                {
                    throw new IOException($"Khung MBAP sai (id {responseId}/{id}, protocol {protocol}, length {length})");
                }

                var body = new byte[length - 2];
                await stream.ReadExactlyAsync(body, timeout.Token).ConfigureAwait(false);

                var responseFunction = header[7];
                if (responseFunction == (function | 0x80))
                {
                    // Thiết bị từ chối rõ ràng — kết nối vẫn dùng được.
                    throw new ModbusException(function, body.Length > 0 ? body[0] : (byte)0);
                }

                if (responseFunction != function)
                {
                    throw new IOException($"Phản hồi sai mã hàm 0x{responseFunction:X2}, chờ 0x{function:X2}");
                }

                return body;
            }
            catch (ModbusException)
            {
                throw;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Hết giờ: khung phản hồi có thể tới muộn và lệch với yêu cầu sau → đóng kết nối.
                Break();
                throw new TimeoutException($"Thiết bị không phản hồi trong {_requestTimeout.TotalMilliseconds:0} ms");
            }
            catch
            {
                Break();
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Break()
    {
        _broken = true;
        _stream?.Dispose();
        _tcp?.Dispose();
        _stream = null;
        _tcp = null;
    }
}
