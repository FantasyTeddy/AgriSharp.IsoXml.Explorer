using System.Globalization;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>What a download writes.</summary>
public enum DownloadFormat
{
    /// <summary>A zip file with every file of the set.</summary>
    Zip,

    /// <summary>Only TASKDATA.XML, with the elements of external files merged in.</summary>
    Xml,
}

/// <summary>A file saved for the user to download, with what saving reported.</summary>
/// <param name="FileName">The name to download it as.</param>
/// <param name="Content">The file's content.</param>
/// <param name="Report">What saving reported. The file is written as the set is, problems included.</param>
public sealed record SavedFile(string FileName, byte[] Content, IReadOnlyList<DiagnosticEntry> Report);

/// <summary>Saves an opened set as a file to download.</summary>
public static class TaskDataDownload
{
    /// <summary>
    /// The name to download a set as: for a zip file, the opened name (a folder's with <c>.zip</c>), marked with the
    /// version after a conversion and with <c>-edited</c> if names were changed, e.g. <c>example-v3.zip</c> or
    /// <c>example-v3-edited.zip</c>; a set out of several has its folder in the name, e.g. <c>usb-2024-CCI.zip</c>; for the XML, <c>TASKDATA.XML</c>, the name the standard gives it.
    /// </summary>
    public static string FileName(OpenedTaskData opened, DownloadFormat format)
    {
        ArgumentNullException.ThrowIfNull(opened);
        if (format == DownloadFormat.Xml)
        {
            return "TASKDATA.XML";
        }

        var name = opened.Sets?.Name ?? opened.Name;
        foreach (var extension in (string[])[".zip", ".xml"])
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^extension.Length];
                break;
            }
        }

        // It holds one set of several: not named as if it held them all.
        if (opened.Chosen is { } chosen)
        {
            name += "-" + chosen.Label.Replace('/', '-').Replace(' ', '-');
        }

        if (opened.Conversion is { } conversion)
        {
            name = string.Create(CultureInfo.InvariantCulture, $"{name}-v{(int)conversion.To}");
        }

        // Set apart from the file opened, which the browser might otherwise save over or beside it as "(1)".
        return name + (opened.Changes.Count > 0 ? "-edited.zip" : ".zip");
    }

    /// <summary>Saves the set into memory as the format asks.</summary>
    internal static async Task<SavedFile> SaveAsync(OpenedTaskData opened, DownloadFormat format, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var output = new PausingStream(buffer);
        var result = format == DownloadFormat.Xml
            ? await opened.Set.SaveXmlAsync(output, cancellationToken: cancellationToken).ConfigureAwait(false)
            : await opened.Set.SaveZipAsync(output, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new SavedFile(
            FileName(opened, format),
            buffer.ToArray(),
            [.. result.Diagnostics.Select(d => new DiagnosticEntry(d, DiagnosticOrigin.Saving))]);
    }

    /// <summary>
    /// Pauses every megabyte written (after compression), so that a single-threaded host such as the browser can update
    /// the page during a long save; as the library's storage guide shows.
    /// </summary>
    private sealed class PausingStream(Stream inner) : Stream
    {
        private long _sincePause;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
            _sincePause += buffer.Length;
            if (_sincePause >= 1024 * 1024)
            {
                _sincePause = 0;
                await Task.Delay(1, cancellationToken).ConfigureAwait(false);
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
