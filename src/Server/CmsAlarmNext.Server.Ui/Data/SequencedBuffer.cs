namespace CmsAlarmNext.Server.Ui.Data;

/// <summary>
/// Bộ đệm vòng có số thứ tự, an toàn nhiều luồng: luồng nền ghi (<see cref="Append"/>), luồng giao diện đọc
/// (<see cref="GetSince"/>). Quá <c>capacity</c> thì bỏ mục cũ nhất — không phình bộ nhớ khi log dồn.
/// </summary>
public sealed class SequencedBuffer<T>
    where T : ISequenced
{
    private readonly object _gate = new();
    private readonly Queue<T> _items;
    private readonly int _capacity;
    private long _lastSequence;

    public SequencedBuffer(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _capacity = capacity;
        _items = new Queue<T>(capacity);
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _items.Count;
            }
        }
    }

    /// <summary>Thêm mục; <paramref name="create"/> nhận số thứ tự mới (tăng dần, bắt đầu từ 1).</summary>
    public T Append(Func<long, T> create)
    {
        ArgumentNullException.ThrowIfNull(create);
        lock (_gate)
        {
            var item = create(_lastSequence + 1);
            if (item.Sequence != _lastSequence + 1)
            {
                throw new InvalidOperationException("Mục mới phải mang đúng số thứ tự được cấp");
            }

            _lastSequence = item.Sequence;
            _items.Enqueue(item);
            while (_items.Count > _capacity)
            {
                _items.Dequeue();
            }

            return item;
        }
    }

    /// <summary>Các mục có số thứ tự lớn hơn <paramref name="afterSequence"/>, theo thứ tự tăng dần.</summary>
    public IReadOnlyList<T> GetSince(long afterSequence)
    {
        lock (_gate)
        {
            if (afterSequence >= _lastSequence)
            {
                return [];
            }

            return _items.Where(i => i.Sequence > afterSequence).ToArray();
        }
    }
}
