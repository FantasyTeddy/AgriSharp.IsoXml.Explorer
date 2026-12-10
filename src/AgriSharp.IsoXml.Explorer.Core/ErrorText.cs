namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Turns an exception into a sentence for the user.</summary>
public static class ErrorText
{
    /// <summary>What the page says when the browser tab runs out of memory, e.g. saving a set of several hundred MB.</summary>
    public const string OutOfMemory =
        "The browser tab ran out of memory: the task data is too large to handle in a browser. The rest of the page still works.";

    /// <summary>
    /// The library's own message, which is written for the user; the app's own for running out of memory; for anything
    /// else, e.g. the browser failing to read a file, "Something went wrong" with the first line of the message: a
    /// browser error carries its script's stack after it.
    /// </summary>
    public static string For(Exception exception) => exception switch
    {
        IsoXmlException => exception.Message,
        OutOfMemoryException => OutOfMemory,
        _ => "Something went wrong: " + exception.Message.Split('\n')[0].TrimEnd(),
    };
}
