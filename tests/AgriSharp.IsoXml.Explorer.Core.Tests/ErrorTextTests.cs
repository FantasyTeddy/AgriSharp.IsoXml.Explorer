namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class ErrorTextTests
{
    [Fact]
    public void Words_running_out_of_memory_itself()
    {
        // The runtime throws it when the browser cannot give more memory; created here only to be worded.
#pragma warning disable CA2201
        Assert.Equal(ErrorText.OutOfMemory, ErrorText.For(new OutOfMemoryException("Out of memory")));
#pragma warning restore CA2201
        Assert.Equal(ErrorText.OutOfMemory, ErrorText.For(new InsufficientMemoryException()));
        Assert.Equal("Something went wrong: The file is gone.", ErrorText.For(new InvalidOperationException("The file is gone.\n   at x.js:1")));
    }
}
