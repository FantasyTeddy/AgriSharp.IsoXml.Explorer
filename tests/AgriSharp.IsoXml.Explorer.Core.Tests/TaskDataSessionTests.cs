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

    [Fact]
    public async Task Validating_adds_the_result_to_the_open_set()
    {
        var session = new TaskDataSession();
        var zip = await ExampleFiles.ProblemsZipAsync();
        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 8, 14, 30, 0, TimeSpan.Zero));

        await session.ValidateAsync(clock);

        var current = session.Current!;
        Assert.Equal(8, current.ValidationDiagnostics?.Count);
        Assert.Equal(clock.GetUtcNow(), current.ValidatedAt);
        Assert.Equal(11, current.Diagnostics.Count);
        Assert.All(current.Diagnostics.Take(8), e => Assert.Equal(DiagnosticOrigin.Validation, e.Origin));
        Assert.All(current.Diagnostics.Skip(8), e => Assert.Equal(DiagnosticOrigin.Loading, e.Origin));
        Assert.False(session.Validating);
        Assert.Null(session.ValidationFailure);
    }

    [Fact]
    public async Task Refuses_to_open_while_validating_and_says_why()
    {
        var session = new TaskDataSession();
        var zip = await ExampleFiles.ProblemsZipAsync();
        await session.OpenAsync("problems.zip", () => TaskDataOpener.OpenFileAsync("problems.zip", zip.Length, new MemoryStream(zip)));
        var first = session.Current;

        var validating = session.ValidateAsync();
        var opened = await session.OpenAsync("other.zip", () => throw new InvalidOperationException("must not be called"));
        await validating;

        Assert.False(opened);
        Assert.Same(first, session.Current);
        Assert.Equal("other.zip", session.Failure?.Name);
        Assert.Contains("validated", session.Failure?.Error, StringComparison.Ordinal);
        Assert.NotNull(first!.ValidatedAt);
    }

    [Fact]
    public async Task Validating_without_an_open_set_does_nothing()
    {
        var session = new TaskDataSession();
        var changes = 0;
        session.Changed += () => changes++;

        await session.ValidateAsync();

        Assert.Equal(0, changes);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
