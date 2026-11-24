namespace CmsAlarmNext.Core.Common;

public enum LookupState
{
    /// <summary>Danh mục chưa nạp — không biết có hay không. Không bao giờ được coi là <see cref="Missing"/>.</summary>
    Unknown,

    /// <summary>Danh mục đã nạp và không có.</summary>
    Missing,

    Found,
}

/// <summary>Kết quả tra một tham chiếu ở danh mục của vai trò khác. Giá trị mặc định là "chưa rõ".</summary>
public readonly record struct Lookup<T>
    where T : class
{
    private Lookup(LookupState state, T? value)
    {
        State = state;
        Value = value;
    }

    public static Lookup<T> Unknown => default;

    public static Lookup<T> Missing => new(LookupState.Missing, null);

    public LookupState State { get; }

    /// <summary>Khác null khi và chỉ khi <see cref="LookupState.Found"/>.</summary>
    public T? Value { get; }

    public static Lookup<T> Found(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new Lookup<T>(LookupState.Found, value);
    }
}
