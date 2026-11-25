using CmsAlarmNext.Core.Common;
using CmsAlarmNext.Core.Maps.Model;
using CmsAlarmNext.Core.Maps.Ports;

namespace CmsAlarmNext.Core.Maps.UseCases;

/// <summary>
/// Bảng báo động đang giữ cho bản đồ (kế hoạch bản đồ mục 3.5). Nhận tín hiệu từ luồng xử lý sự kiện, giao diện đọc từ luồng của nó. Thời gian giữ tính theo đồng hồ đơn điệu.
/// </summary>
public sealed class MapAlarmBoard : IMapAlarmSource
{
    public static readonly TimeSpan DefaultHold = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan MinHold = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxHold = TimeSpan.FromSeconds(3600);

    private readonly Lock _gate = new();
    private readonly TimeProvider _time;
    private readonly long _started;
    private MapAlarmState _state = MapAlarmState.Empty;
    private TimeSpan _hold = DefaultHold;
    private long _version = 1;

    public MapAlarmBoard(TimeProvider time)
    {
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _started = time.GetTimestamp();
    }

    /// <summary>Thời gian giữ nhấp nháy, kẹp 5–3600 giây.</summary>
    public TimeSpan Hold
    {
        get
        {
            lock (_gate)
            {
                return _hold;
            }
        }

        set
        {
            lock (_gate)
            {
                _hold = TimeSpan.FromTicks(Math.Clamp(value.Ticks, MinHold.Ticks, MaxHold.Ticks));
            }
        }
    }

    public long Version
    {
        get
        {
            lock (_gate)
            {
                Prune();
                return _version;
            }
        }
    }

    public void Raise(MapAlarmSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        lock (_gate)
        {
            Publish(_state.Raise(signal, Now));
        }
    }

    /// <summary>DISARM một site, từ mọi nguồn; null = nhóm "Chưa có site".</summary>
    public void Disarm(Guid? siteId)
    {
        lock (_gate)
        {
            Publish(_state.Disarm(siteId));
        }
    }

    public ValueList<MapAlarm> GetActive()
    {
        lock (_gate)
        {
            Prune();
            return _state.Active(Now, _hold);
        }
    }

    private TimeSpan Now => _time.GetElapsedTime(_started);

    private void Prune() => Publish(_state.Prune(Now, _hold));

    private void Publish(MapAlarmState next)
    {
        if (!ReferenceEquals(next, _state))
        {
            _state = next;
            _version++;
        }
    }
}
