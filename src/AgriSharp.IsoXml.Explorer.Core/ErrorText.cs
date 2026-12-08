namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>Turns an exception into a sentence for the user.</summary>
internal static class ErrorText
{
    /// <summary>
    /// The library's own message, which is written for the user; for anything else, e.g. the browser failing to read a
    /// file, "Something went wrong" with the first line of the message: a browser error carries its script's stack
    /// after it.
    /// </summary>
    public static string For(Exception exception) =>
        exception is IsoXmlException
            ? exception.Message
            : "Something went wrong: " + exception.Message.Split('\n')[0].TrimEnd();
}
