using System.Text.RegularExpressions;
using AgriSharp.IsoXml.Diagnostics;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public sealed partial class ProblemTextTests
{
    [Theory]
    [InlineData("ISOX1001", "Area (PFD.D) is '10 ha', which is not a valid unsignedLong; it is kept as written", "10 ha", "IsoPartfield.Area (PFD.D)", "unsignedLong")]
    [InlineData("ISOX1001", "Area (PFD.D) is empty, which is not a valid unsignedLong; it is kept as written", "", "IsoPartfield.Area (PFD.D)", "unsignedLong")]
    [InlineData("ISOX1001", "Status (TSK.G) is 'done', which is not one of its values; it is kept as written", "done", "IsoTask.Status (TSK.G)", "IsoTaskStatus")]
    [InlineData("ISOX1002", "Status (TSK.G) is '9', which the standard does not define", "9", "IsoTask.Status (TSK.G)")]
    [InlineData("ISOX1005", "LastName (CTR.B) is required but missing", "IsoCustomer.LastName (CTR.B)")]
    [InlineData("ISOX1005", "VersionMajor (ISO11783_TaskData.VersionMajor) is required but missing", "IsoTaskData.VersionMajor (ISO11783_TaskData.VersionMajor)")]
    [InlineData("ISOX1010", "Area (PFD.D) is -1; it must be from 0 to 100", "IsoPartfield.Area (PFD.D)", -1, 0, 100, "")]
    [InlineData("ISOX1010", "North (PNT.C) is 91; it must be from -90 to 90 (degrees)", "IsoPoint.North (PNT.C)", 91, -90, 90, " (degrees)")]
    [InlineData("ISOX1011", "Designator (FRM.B) has 49 characters; at most 32 are allowed", "IsoFarm.Designator (FRM.B)", 49, 32)]
    [InlineData("ISOX1012", "Id (TSK.A) is 'X1', which does not match the pattern TSK[0-9]+", "IsoTask.Id (TSK.A)", "X1", "TSK[0-9]+")]
    [InlineData("ISOX2001", "Partfield (TSK.E) refers to PFD9, which does not exist", "IsoTask.Partfield (TSK.E)", "PFD9")]
    [InlineData("ISOX2003", "Partfield (TSK.E) refers to CTR1, which is a CTR, not a PFD", "IsoTask.Partfield (TSK.E)", "CTR1", "CTR", "PFD")]
    [InlineData("ISOX2004", "Farm (TSK.D) refers to an element that has no ID", "IsoTask.Farm (TSK.D)")]
    [InlineData("ISOX2006", "Farm (TSK.D) refers to FRM01, which matches FRM1 only by its number", "IsoTask.Farm (TSK.D)", "FRM01", "FRM1")]
    [InlineData("ISOX2007", "ObjectId (DOR.A) refers to object ID 7, which DVC DVC1 does not have", "IsoDeviceObjectReference.ObjectId (DOR.A)", 7, "DVC DVC1")]
    [InlineData("ISOX2008", "ObjectId (DOR.A) refers to object ID 7, which is a DET in DVC DVC1, not a DVP", "IsoDeviceObjectReference.ObjectId (DOR.A)", 7, "DVC DVC1", "DET", "DVP")]
    public void Words_the_common_problems_without_the_class_and_the_title(string code, string expected, params object?[] arguments) =>
        Assert.Equal(expected, Text(Library[code], arguments));

    [Fact]
    public void Keeps_the_librarys_message_for_the_others_but_names_no_class()
    {
        Assert.Equal(
            "Value 9 of Status (TSK.G) of TSK1 is not defined in ISOXML version 3 (introduced in version 4)",
            Text(IsoXmlDiagnostics.NotDefinedInVersion, "Value 9 of IsoTask.Status (TSK.G) of TSK1", 3, 4));

        var other = Diagnostic.Create(IsoXmlDiagnostics.DuplicateId, DiagnosticLocation.None, "TSK1");
        Assert.Equal(other.Message, ProblemText.Of(other));
    }

    [Fact]
    public void Keeps_what_a_file_holds_as_it_is()
    {
        // Braces are no placeholders, and what only looks like a class stays.
        Assert.Equal(
            "Status (TSK.G) is '{5} IsoTask.Status', which the standard does not define",
            Text(IsoXmlDiagnostics.UndefinedEnumValue, "{5} IsoTask.Status", "IsoTask.Status (TSK.G)"));
    }

    [Fact]
    public void Keeps_the_message_of_a_problem_without_arguments() =>
        Assert.Equal("As it is", ProblemText.Of(new Diagnostic(IsoXmlDiagnostics.TextTooLong, DiagnosticSeverity.Error, "As it is", DiagnosticLocation.None)));

    // A text that leaves out or adds a placeholder no longer fits the library's message, e.g. after an update of it.
    [Fact]
    public void Has_texts_with_the_placeholders_of_the_librarys_messages()
    {
        Assert.NotEmpty(ProblemText.Texts);
        Assert.All(ProblemText.Texts, t => Assert.Equal(Placeholders(Library[t.Key].MessageFormat), Placeholders(t.Value)));
    }

    private static Dictionary<string, DiagnosticDescriptor> Library { get; } = typeof(IsoXmlDiagnostics).GetProperties()
        .Select(p => p.GetValue(null)).OfType<DiagnosticDescriptor>().ToDictionary(d => d.Id);

    private static string Text(DiagnosticDescriptor descriptor, params object?[] arguments) =>
        ProblemText.Of(Diagnostic.Create(descriptor, DiagnosticLocation.None, arguments));

    private static IEnumerable<string> Placeholders(string format) => Placeholder().Matches(format).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal);

    [GeneratedRegex(@"\{[0-9]+")]
    private static partial Regex Placeholder();
}
