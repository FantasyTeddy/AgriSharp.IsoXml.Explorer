namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class TaskDataSessionTests
{
    [Fact]
    public async Task A_failed_attempt_keeps_the_open_set()
    {
        var session = new TaskDataSession();
        var zip = await ExampleFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var first = session.Current;

        var opened = await session.OpenAsync("empty.xml", () => TaskDataOpener.OpenFileAsync("empty.xml", 0, new MemoryStream()));

        Assert.False(opened);
        Assert.Same(first, session.Current);
        Assert.Equal("empty.xml", session.Failure?.Name);
    }

    [Fact]
    public async Task Ignores_a_second_request_while_reading()
    {
        var session = new TaskDataSession();
        var reading = new TaskCompletionSource<OpenOutcome>();
        var first = session.OpenAsync("slow.zip", () => reading.Task);

        var second = await session.OpenAsync("other.zip", () => throw new InvalidOperationException("must not be called"));

        Assert.False(second);
        Assert.Equal("slow.zip", session.Reading);
        reading.SetResult(new OpenOutcome("slow.zip", null, "failed"));
        await first;
        Assert.Null(session.Reading);
    }

    [Fact]
    public async Task Reports_each_change()
    {
        var session = new TaskDataSession();
        var changes = 0;
        session.Changed += () => changes++;

        await session.OpenAsync("x.zip", () => Task.FromResult(new OpenOutcome("x.zip", null, "failed")));

        Assert.Equal(2, changes);
    }
}
