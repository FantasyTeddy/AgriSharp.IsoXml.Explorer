using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ScopeSourceTests
{
    [Fact]
    public async Task Builds_the_index_once_per_revision_and_again_with_the_logged_devices()
    {
        var session = new TaskDataSession();
        var zip = await TestFiles.ZipAsync();
        await session.OpenAsync("example.zip", () => TaskDataOpener.OpenFileAsync("example.zip", zip.Length, new MemoryStream(zip)));
        var set = session.Current!;
        var mowing = set.Set.TaskData.Tasks.Single(t => t.Designator == "Mowing");
        var tractor = set.Set.TaskData.Devices.Single(d => d.Designator == "Tractor");
        mowing.DeviceAllocations.Clear();
        // The source is made for the browser's single thread: the devices are read when the test says so, on its thread.
        var logged = await ScopeIndex.LoggedDevicesAsync(set.Set, cancellationToken: TestContext.Current.CancellationToken);
        var read = new TaskCompletionSource<IReadOnlyDictionary<IsoTask, IReadOnlyList<IsoDevice>>>();
        using var source = new ScopeSource((_, _) => read.Task);
        var changes = 0;
        source.Changed += () => changes++;

        // Asked again for the same revision and scope, the same index and contents.
        var first = source.Of(set);
        Assert.Same(first, source.Of(set));
        Assert.Same(first.Of(tractor), first.Of(tractor));

        // Once the TimeLogs are read, mowing relates to the tractor it logs.
        Assert.Equal(0, changes);
        read.SetResult(logged);
        Assert.Equal(1, changes);
        Assert.Contains(mowing, source.Of(set).Of(tractor).Tasks.Select(t => t.Task));

        // A rename changes no link: the index and the contents stay.
        var named = source.Of(set);
        var contents = named.Of(tractor);
        Assert.Null(await session.RenameAsync(NameEdits.Of(mowing).Single(), "Hay cut"));
        Assert.Same(named, source.Of(set));
        Assert.Same(contents, source.Of(set).Of(tractor));

        // The set shown keeps its index; once another is, it is forgotten.
        var kept = source.Of(set);
        source.Keep(set);
        Assert.Same(kept, source.Of(set));
        source.Keep(null);
        Assert.NotSame(kept, source.Of(set));
    }
}
