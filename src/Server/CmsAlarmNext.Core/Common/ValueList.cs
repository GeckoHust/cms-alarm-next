using System.Collections;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace CmsAlarmNext.Core.Common;

/// <summary>
/// Danh sách bất biến so <b>theo nội dung</b> (đúng thứ tự). Dùng làm trường của <c>record</c>: danh sách thường so theo tham chiếu nên hai bản cấu hình giống hệt
/// vẫn bị coi là khác (lưu thừa, tăng <c>revision</c> vô cớ).
/// </summary>
[CollectionBuilder(typeof(ValueList), nameof(ValueList.Create))]
public sealed class ValueList<T> : IReadOnlyList<T>, IEquatable<ValueList<T>>
    where T : notnull
{
    private readonly ImmutableArray<T> _items;

    internal ValueList(ImmutableArray<T> items) => _items = items;

    public int Count => _items.Length;

    public T this[int index] => _items[index];

    public bool Equals(ValueList<T>? other) =>
        other is not null && (ReferenceEquals(this, other) || _items.AsSpan().SequenceEqual(other._items.AsSpan()));

    public override bool Equals(object? obj) => Equals(obj as ValueList<T>);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => "[" + string.Join(", ", _items) + "]";
}

public static class ValueList
{
    public static ValueList<T> Create<T>(ReadOnlySpan<T> items)
        where T : notnull => new([.. items]);

    public static ValueList<T> ToValueList<T>(this IEnumerable<T> items)
        where T : notnull => new([.. items]);
}
