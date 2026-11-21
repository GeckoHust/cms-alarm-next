using CmsAlarmNext.Server.Ui.Data;

namespace CmsAlarmNext.Server.Ui.Tests;

public sealed class SequencedBufferTests
{
    private static LogEntry Entry(long seq, string message) =>
        new(seq, DateTimeOffset.UnixEpoch, UiLogLevel.Information, "Test", message);

    [Fact]
    public void Returns_only_entries_after_the_given_sequence()
    {
        var buffer = new SequencedBuffer<LogEntry>(10);
        for (var i = 0; i < 5; i++)
        {
            var text = "m" + i;
            buffer.Append(seq => Entry(seq, text));
        }

        var after2 = buffer.GetSince(2);

        Assert.Equal([3L, 4L, 5L], after2.Select(e => e.Sequence));
        Assert.Empty(buffer.GetSince(5));
        Assert.Empty(buffer.GetSince(99));
    }

    [Fact]
    public void Drops_oldest_entries_beyond_capacity()
    {
        var buffer = new SequencedBuffer<LogEntry>(3);
        for (var i = 0; i < 10; i++)
        {
            buffer.Append(seq => Entry(seq, "x"));
        }

        Assert.Equal(3, buffer.Count);
        Assert.Equal([8L, 9L, 10L], buffer.GetSince(0).Select(e => e.Sequence));
    }

    [Fact]
    public void Rejects_entries_with_a_different_sequence()
    {
        var buffer = new SequencedBuffer<LogEntry>(3);

        Assert.Throws<InvalidOperationException>(() => buffer.Append(_ => Entry(42, "sai")));
        Assert.Equal(0, buffer.Count);
    }

    [Fact]
    public async Task Concurrent_writers_get_unique_increasing_sequences()
    {
        var buffer = new SequencedBuffer<LogEntry>(100_000);
        var writers = Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                buffer.Append(seq => Entry(seq, "c"));
            }
        }));

        await Task.WhenAll(writers);
        var all = buffer.GetSince(0);

        Assert.Equal(8000, all.Count);
        Assert.Equal(Enumerable.Range(1, 8000).Select(i => (long)i), all.Select(e => e.Sequence));
    }
}
