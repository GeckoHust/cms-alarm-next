using CmsAlarmNext.Core.Common;

namespace CmsAlarmNext.Core.Tests;

/// <summary>LCB-01: danh sách so theo nội dung, kết quả tra tham chiếu.</summary>
public sealed class CatalogCommonTests
{
    [Fact]
    public void Value_list_compares_content_in_order()
    {
        ValueList<int> a = [1, 2];
        ValueList<int> b = [1, 2];

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, [2, 1]);
        Assert.NotEqual(a, [1, 2, 3]);
        Assert.Equal(new Holder("x", a), new Holder("x", b));   // dùng làm trường của record
        Assert.Equal("[1, 2]", a.ToString());
        Assert.Equal([1, 2], new[] { 1, 2 }.ToValueList());
    }

    [Fact]
    public void Default_lookup_is_unknown_not_missing()
    {
        Lookup<string> lookup = default;

        Assert.Equal(LookupState.Unknown, lookup.State);
        Assert.Null(lookup.Value);
        Assert.NotEqual(Lookup<string>.Missing, lookup);
        Assert.Equal(("a", LookupState.Found), (Lookup<string>.Found("a").Value, Lookup<string>.Found("a").State));
        Assert.Throws<ArgumentNullException>(() => Lookup<string>.Found(null!));
    }

    private sealed record Holder(string Name, ValueList<int> Items);
}
