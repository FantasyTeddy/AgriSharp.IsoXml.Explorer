using System.IO.Compression;
using AgriSharp.IsoXml.Explorer.ExampleData;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

/// <summary>The example sets as the bytes of the files a user would choose.</summary>
internal static class ExampleFiles
{
    public static async Task<byte[]> ZipAsync()
    {
        using var zip = new MemoryStream();
        (await ExampleSet.Create().SaveZipAsync(zip, cancellationToken: TestContext.Current.CancellationToken)).ThrowIfErrors();
        return zip.ToArray();
    }

    public static async Task<byte[]> ProblemsZipAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"explorer-tests-{Guid.NewGuid():N}.zip");
        try
        {
            await ProblemsVariant.WriteAsync(ExampleSet.Create(), path);
            return await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>The files of the example zip as a folder of this name would give them, with their relative paths.</summary>
    public static async Task<List<FolderFile>> FolderAsync(string folder)
    {
        using var zip = new ZipArchive(new MemoryStream(await ZipAsync()), ZipArchiveMode.Read);
        var files = new List<FolderFile>();
        foreach (var entry in zip.Entries)
        {
            using var content = new MemoryStream();
            await using (var input = await entry.OpenAsync(TestContext.Current.CancellationToken))
            {
                await input.CopyToAsync(content, TestContext.Current.CancellationToken);
            }

            files.Add(Entry(folder + "/" + entry.FullName, content.ToArray()));
        }

        return files;
    }

    public static FolderFile Entry(string relativePath, byte[] content) =>
        new(relativePath, content.Length, () => new MemoryStream(content, writable: false));
}
