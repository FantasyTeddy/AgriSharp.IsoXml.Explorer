namespace AgriSharp.IsoXml.Explorer.Examples;

/// <summary>The example sets as the zip files a user would choose.</summary>
public static class ExampleFiles
{
    /// <summary>The file name of the example.</summary>
    public const string ExampleName = "example.zip";

    /// <summary>The file name of the example with problems.</summary>
    public const string ProblemsName = "example-problems.zip";

    /// <summary>The file name of the example converted to version 3.</summary>
    public const string ExampleV3Name = "example-v3.zip";

    /// <summary>The file name of one of the examples.</summary>
    public static string Name(bool withProblems) => withProblems ? ProblemsName : ExampleName;

    /// <summary>The example as a zip archive.</summary>
    public static async Task<byte[]> ExampleAsync(CancellationToken cancellationToken = default)
    {
        using var zip = new MemoryStream();
        var set = await ExampleSet.CreateAsync(cancellationToken).ConfigureAwait(false);
        (await set.SaveZipAsync(zip, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfErrors();
        return zip.ToArray();
    }

    /// <summary>
    /// The example converted to version 3 with the library, as a zip archive; what the conversion reports is
    /// <see cref="ExampleSet.ConversionToV3"/>.
    /// </summary>
    public static async Task<byte[]> ExampleV3Async(CancellationToken cancellationToken = default)
    {
        var set = await ExampleSet.CreateAsync(cancellationToken).ConfigureAwait(false);
        (await set.ConvertAsync(IsoVersion.V3, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfErrors();
        using var zip = new MemoryStream();
        (await set.SaveZipAsync(zip, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfErrors();
        return zip.ToArray();
    }

    /// <summary>The example with problems (see <see cref="ProblemsVariant"/>) as a zip archive.</summary>
    public static async Task<byte[]> ProblemsAsync(CancellationToken cancellationToken = default)
    {
        using var zip = new MemoryStream();
        var set = await ExampleSet.CreateAsync(cancellationToken).ConfigureAwait(false);
        await ProblemsVariant.WriteAsync(set, zip, cancellationToken).ConfigureAwait(false);
        return zip.ToArray();
    }
}
