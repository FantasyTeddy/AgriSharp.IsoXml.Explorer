using System.Globalization;
using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>
/// What the app says about a problem. The library words its messages for developers: they name its classes and repeat
/// the title of the problem. The common problems with values and references have a shorter text here, every other one
/// keeps the library's message; both name a value as the Properties do, with its attribute, e.g. "Designator (FRM.B)".
/// </summary>
public static partial class ProblemText
{
    /// <summary>The texts by the code of the problem, with the placeholders of the library's message for that code.</summary>
    internal static IReadOnlyDictionary<string, string> Texts { get; } = new Dictionary<string, string>
    {
        [IsoXmlDiagnostics.InvalidAttributeValue.Id] = "{1} is {0}, which is not {2}; it is kept as written",
        [IsoXmlDiagnostics.UndefinedEnumValue.Id] = "{1} is '{0}', which the standard does not define",
        [IsoXmlDiagnostics.MissingRequiredAttribute.Id] = "{0} is required but missing",
        [IsoXmlDiagnostics.ValueOutOfRange.Id] = "{0} is {1}; it must be from {2} to {3}{4}",
        [IsoXmlDiagnostics.TextTooLong.Id] = "{0} has {1} characters; at most {2} are allowed",
        [IsoXmlDiagnostics.PatternMismatch.Id] = "{0} is '{1}', which does not match the pattern {2}",
        [IsoXmlDiagnostics.UnresolvedReference.Id] = "{0} refers to {1}, which does not exist",
        [IsoXmlDiagnostics.ReferenceTypeMismatch.Id] = "{0} refers to {1}, which is a {2}, not a {3}",
        [IsoXmlDiagnostics.ReferenceTargetWithoutId.Id] = "{0} refers to an element that has no ID",
        [IsoXmlDiagnostics.ReferenceMatchedNumerically.Id] = "{0} refers to {1}, which matches {2} only by its number",
        [IsoXmlDiagnostics.UnresolvedObjectId.Id] = "{0} refers to object ID {1}, which {2} does not have",
        [IsoXmlDiagnostics.ObjectTypeMismatch.Id] = "{0} refers to object ID {1}, which is a {3} in {2}, not a {4}",
    };

    /// <summary>The text for a problem, e.g. "Designator (FRM.B) has 49 characters; at most 32 are allowed".</summary>
    public static string Of(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        if (Texts.TryGetValue(diagnostic.Code, out var text) && diagnostic.Arguments.Count > 0)
        {
            return string.Format(CultureInfo.InvariantCulture, text, Values(diagnostic));
        }

        // Only within the values that name an attribute: the rest of the message can quote the file.
        var message = diagnostic.Message;
        foreach (var named in diagnostic.Arguments.OfType<string>())
        {
            var shorter = WithoutClass(named);
            if (shorter != named)
            {
                message = message.Replace(named, shorter, StringComparison.Ordinal);
            }
        }

        return message;
    }

    private static object?[] Values(Diagnostic diagnostic)
    {
        object?[] values = [.. diagnostic.Arguments.Select(a => a is string words ? WithoutClass(words) : a)];
        if (diagnostic.Descriptor == IsoXmlDiagnostics.InvalidAttributeValue && values is [string written, _, string type])
        {
            values[0] = written.Length == 0 ? "empty" : $"'{written}'";
            // For an enumeration the library gives the name of its type, e.g. "IsoTaskStatus".
            values[2] = type.StartsWith("Iso", StringComparison.Ordinal) ? "one of its values" : "a valid " + type;
        }

        return values;
    }

    private static string WithoutClass(string words) => ClassName().Replace(words, "");

    // The class before a property and its attribute, e.g. "IsoTask." in "Value 9 of IsoTask.Status (TSK.G) of TSK1"; the
    // element is named as in the file, so the root is "ISO11783_TaskData".
    [GeneratedRegex(@"\bIso[A-Za-z]+\.(?=[A-Za-z]+ \([A-Za-z0-9_]+\.[A-Za-z]+\))", RegexOptions.CultureInvariant)]
    private static partial Regex ClassName();
}
