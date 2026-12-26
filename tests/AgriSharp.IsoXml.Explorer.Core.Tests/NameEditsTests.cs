using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core.Tests;

public class NameEditsTests
{
    private const string Root = "<ISO11783_TaskData VersionMajor=\"4\" VersionMinor=\"3\" ManagementSoftwareManufacturer=\"Test\" ManagementSoftwareVersion=\"1\" DataTransferOrigin=\"1\">";

    // Made up: a partfield with a boundary, in an external file with content the library does not know, a task naming it, and an
    // unknown element of the root.
    private const string TaskData = Root
        + "<CTR A=\"CTR1\" B=\"Made-up customer\"/>"
        + "<XFR A=\"PFD00001\" B=\"1\"/>"
        + "<TSK A=\"TSK1\" B=\"Made-up task\" E=\"PFD1\" G=\"1\" PMadeUp=\"task\"/>"
        + "<PMadeUpRoot A=\"1\"><PMadeUpChild/></PMadeUpRoot>"
        + "</ISO11783_TaskData>";

    private const string Partfields = "<XFC>"
        + "<PFD A=\"PFD1\" C=\"A made-up partfield name that is too long\" D=\"10000\" PMadeUp=\"field\"><PMadeUpNote B=\"kept\"/>"
        + "<PLN A=\"1\"><LSG A=\"1\">"
        + "<PNT A=\"2\" C=\"52.0000\" D=\"11.0000\"/><PNT A=\"2\" C=\"52.0009\" D=\"11.0000\"/>"
        + "<PNT A=\"2\" C=\"52.0009\" D=\"11.00146\"/><PNT A=\"2\" C=\"52.0000\" D=\"11.00146\"/>"
        + "<PNT A=\"2\" C=\"52.0000\" D=\"11.0000\"/></LSG></PLN></PFD>"
        + "</XFC>";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Offers_the_names_the_task_overview_shows()
    {
        Assert.Equal(["Last name", "First name"], NameEdits.Of(new IsoCustomer()).Select(f => f.Label));
        Assert.Equal(["Last name", "First name"], NameEdits.Of(new IsoWorker()).Select(f => f.Label));
        Assert.Equal([true, false], NameEdits.Of(new IsoWorker()).Select(f => f.Required));
        Assert.Equal(["Designator"], NameEdits.Of(new IsoFarm()).Select(f => f.Property));
        Assert.Equal(["Designator"], NameEdits.Of(new IsoPartfield()).Select(f => f.Property));
        Assert.Equal(["Designator"], NameEdits.Of(new IsoProduct()).Select(f => f.Property));
        Assert.False(Assert.Single(NameEdits.Of(new IsoTask())).Required);
        Assert.Empty(NameEdits.Of(new IsoDevice()));
    }

    [Fact]
    public async Task Lists_a_change_once_and_drops_it_when_the_name_is_back()
    {
        var session = await OpenAsync();
        var field = Name(session, s => s.TaskData.Tasks[0]);

        Assert.Null(await session.RenameAsync(field, "  First  "));
        await session.RenameAsync(field, "Second");

        var change = Assert.Single(session.Current!.Changes);
        Assert.Equal(("Made-up task", "Second"), (change.Before, change.After));
        Assert.Equal("Second", session.Current.Set.TaskData.Tasks[0].Designator);
        Assert.Equal(2, session.Current.EditCount);

        await session.RenameAsync(field, "Made-up task");
        Assert.Empty(session.Current.Changes);
    }

    [Fact]
    public async Task Undoing_puts_the_name_back()
    {
        var session = await OpenAsync();
        var field = Name(session, s => s.TaskData.Customers[0], "First name");
        await session.RenameAsync(field, "Anna");

        await session.UndoAsync(session.Current!.Changes[0]);

        Assert.Empty(session.Current.Changes);
        Assert.Null(session.Current.Set.TaskData.Customers[0].FirstName);
    }

    [Fact]
    public async Task A_required_name_cannot_be_emptied_an_optional_one_is_removed()
    {
        var session = await OpenAsync();
        var partfield = Name(session, s => s.TaskData.Partfields[0]);
        var task = Name(session, s => s.TaskData.Tasks[0]);

        Assert.Equal("The name cannot be empty.", await session.RenameAsync(partfield, "   "));
        Assert.Empty(session.Current!.Changes);

        Assert.Null(await session.RenameAsync(task, ""));
        Assert.Null(session.Current.Set.TaskData.Tasks[0].Designator);
        Assert.Null(Assert.Single(session.Current.Changes).After);
    }

    [Fact]
    public async Task Each_change_is_checked_at_once_and_a_name_read_too_long_is_no_longer_reported()
    {
        var session = await OpenAsync();
        var field = Name(session, s => s.TaskData.Partfields[0]);
        Assert.Contains(session.Current!.Diagnostics, e => e.Diagnostic.Descriptor == IsoXmlDiagnostics.TextTooLong && field.IsAbout(e.Diagnostic));

        await session.RenameAsync(field, "North field");

        Assert.NotNull(session.Current.ValidationDiagnostics);
        Assert.DoesNotContain(session.Current.Diagnostics, e => field.IsAbout(e.Diagnostic));
        Assert.DoesNotContain(session.Current.Diagnostics, e => e.Diagnostic.Descriptor == IsoXmlDiagnostics.TextTooLong);

        await session.RenameAsync(field, new string('x', 40));

        var tooLong = Assert.Single(session.Current.Diagnostics, e => field.IsAbout(e.Diagnostic));
        Assert.Equal(IsoXmlDiagnostics.TextTooLong, tooLong.Diagnostic.Descriptor);
        Assert.Equal(SessionActivity.None, session.Activity);
    }

    [Fact]
    public async Task A_conversion_keeps_the_changes_and_going_back_drops_them()
    {
        var session = await OpenAsync();
        await session.RenameAsync(Name(session, s => s.TaskData.Partfields[0]), "North field");

        await session.ConvertAsync(IsoVersion.V3);

        var revision = session.Current!;
        Assert.NotNull(revision.Conversion);
        Assert.Equal("North field", Assert.Single(revision.Changes).After);

        await session.OpenAsync(revision.Name, () => TaskDataOpener.ReopenAsync(revision));

        Assert.Empty(session.Current!.Changes);
        Assert.Equal("A made-up partfield name that is too long", session.Current.Set.TaskData.Partfields[0].Designator);
    }

    [Fact]
    public async Task Renamed_names_and_unknown_content_survive_a_zip_download_and_reopening()
    {
        var session = await OpenAsync();
        await session.RenameAsync(Name(session, s => s.TaskData.Partfields[0]), "North field");
        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying");
        await session.RenameAsync(Name(session, s => s.TaskData.Customers[0], "First name"), "Anna");

        var saved = await session.SaveAsync(DownloadFormat.Zip);

        var reopened = (await TaskDataOpener.OpenFileAsync(saved!.FileName, saved.Content.Length, new MemoryStream(saved.Content), Token)).Opened!;
        var root = reopened.Set.TaskData;
        var partfield = root.Partfields[0];
        Assert.Equal("North field", partfield.Designator);
        Assert.Equal("Spraying", root.Tasks[0].Designator);
        Assert.Equal("Anna", root.Customers[0].FirstName);

        // The partfield stays in its own file, with what the library does not know.
        Assert.Equal("PFD00001", reopened.Set.GetExternalFile(partfield));
        Assert.Equal("field", partfield.GetUnknownAttributes()[XName.Get("PMadeUp")]);
        Assert.Equal("kept", Assert.Single(partfield.GetUnknownElements()).Attribute("B")?.Value);
        Assert.Equal("task", root.Tasks[0].GetUnknownAttributes()[XName.Get("PMadeUp")]);
        var unknownRoot = Assert.Single(root.GetUnknownElements());
        Assert.Equal("PMadeUpRoot", unknownRoot.Name.LocalName);
        Assert.Single(unknownRoot.Elements("PMadeUpChild"));
        Assert.DoesNotContain(reopened.Diagnostics, e => e.Diagnostic.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Renamed_names_survive_a_conversion_a_download_and_reopening()
    {
        var session = await OpenAsync();
        await session.RenameAsync(Name(session, s => s.TaskData.Partfields[0]), "North field");
        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying");
        await session.ConvertAsync(IsoVersion.V3);

        var saved = await session.SaveAsync(DownloadFormat.Zip);

        Assert.Equal("made-up-v3-edited.zip", saved!.FileName);
        var reopened = (await TaskDataOpener.OpenFileAsync(saved.FileName, saved.Content.Length, new MemoryStream(saved.Content), Token)).Opened!;
        Assert.Equal(IsoVersion.V3, reopened.Set.TaskData.VersionMajor);
        Assert.Equal("North field", reopened.Set.TaskData.Partfields[0].Designator);
        Assert.Equal("Spraying", reopened.Set.TaskData.Tasks[0].Designator);
    }

    [Fact]
    public async Task A_renamed_partfield_of_an_external_file_survives_an_xml_download()
    {
        var session = await OpenAsync();
        await session.RenameAsync(Name(session, s => s.TaskData.Partfields[0]), "North field");

        var saved = await session.SaveAsync(DownloadFormat.Xml);

        Assert.Equal("TASKDATA.XML", saved!.FileName);
        var reopened = (await TaskDataOpener.OpenFileAsync(saved.FileName, saved.Content.Length, new MemoryStream(saved.Content), Token)).Opened!;
        var partfield = reopened.Set.TaskData.Partfields[0];
        Assert.Equal("North field", partfield.Designator);
        Assert.Equal("field", partfield.GetUnknownAttributes()[XName.Get("PMadeUp")]);
    }

    [Fact]
    public async Task Names_saved_together_are_changed_all_or_none()
    {
        var session = await OpenAsync();
        var last = Name(session, s => s.TaskData.Customers[0], "Last name");
        var first = Name(session, s => s.TaskData.Customers[0], "First name");

        var refused = await session.RenameAsync([(last, "Smith"), (first, "An\vna")]);

        Assert.Null(refused[0]);
        Assert.Contains("cannot hold", refused[1], StringComparison.Ordinal);
        Assert.Empty(session.Current!.Changes);
        Assert.Equal("Made-up customer", session.Current.Set.TaskData.Customers[0].LastName);

        var validatedBefore = session.Current.ValidationDiagnostics;
        var edits = session.Current.EditCount;
        Assert.All(await session.RenameAsync([(last, "Smith"), (first, "Anna")]), Assert.Null);

        Assert.Equal(2, session.Current.Changes.Count);
        Assert.Equal(edits + 2, session.Current.EditCount);
        Assert.NotSame(validatedBefore, session.Current.ValidationDiagnostics);
    }

    // Keeps the session busy, reading a file, until what it returns is called; the file is then not opened.
    private static Func<Task> KeepBusy(TaskDataSession session)
    {
        var file = new TaskCompletionSource<OpenOutcome>();
        var reading = session.OpenAsync("slow.zip", () => file.Task);
        return () =>
        {
            file.SetResult(new OpenOutcome("slow.zip", null, "failed"));
            return reading;
        };
    }

    [Fact]
    public async Task Names_saved_together_are_all_refused_while_busy_or_for_a_set_no_longer_open()
    {
        var session = await OpenAsync();
        var last = Name(session, s => s.TaskData.Customers[0], "Last name");
        var first = Name(session, s => s.TaskData.Customers[0], "First name");
        var finish = KeepBusy(session);

        var refused = await session.RenameAsync([(last, "Smith"), (first, "Anna")]);
        await finish();

        Assert.Contains("busy", refused[0], StringComparison.Ordinal);
        Assert.Null(refused[1]);
        Assert.Empty(session.Current!.Changes);

        var current = session.Current;
        await session.OpenAsync(current.Name, () => TaskDataOpener.ReopenAsync(current));
        refused = await session.RenameAsync([(last, "Smith"), (first, "Anna")]);
        Assert.Contains("no longer part", refused[0], StringComparison.Ordinal);
        Assert.Empty(session.Current!.Changes);
    }

    [Fact]
    public async Task Says_which_changes_no_download_holds_and_names_a_download_with_changes()
    {
        var session = await OpenAsync();
        Assert.False(session.Current!.HasChangesNotDownloaded);
        Assert.Equal("made-up.zip", TaskDataDownload.FileName(session.Current, DownloadFormat.Zip));

        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying");
        Assert.True(session.Current.HasChangesNotDownloaded);
        Assert.Equal("made-up-edited.zip", TaskDataDownload.FileName(session.Current, DownloadFormat.Zip));

        await session.SaveAsync(DownloadFormat.Zip);
        Assert.False(session.Current.HasChangesNotDownloaded);

        session.DownloadFailed("Refused.");
        Assert.True(session.Current.HasChangesNotDownloaded);

        // A refused download after one the browser took: that one still holds the change.
        await session.SaveAsync(DownloadFormat.Zip);
        await session.SaveAsync(DownloadFormat.Xml);
        session.DownloadFailed("Refused.");
        Assert.False(session.Current.HasChangesNotDownloaded);
        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying again");
        Assert.True(session.Current.HasChangesNotDownloaded);

        await session.SaveAsync(DownloadFormat.Xml);
        await session.UndoAsync(session.Current.Changes[0]);
        Assert.False(session.Current.HasChangesNotDownloaded);
    }

    [Fact]
    public async Task A_change_closes_a_conversion_preview()
    {
        var session = await OpenAsync();
        await session.PreviewConversionAsync(IsoVersion.V3);
        Assert.NotNull(session.Preview);

        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying");

        Assert.Null(session.Preview);
        Assert.Null(session.ConversionFailure);
    }

    [Fact]
    public async Task A_missing_required_name_can_be_set_but_only_going_back_makes_it_missing_again()
    {
        var session = await OpenAsync(Root + "<CTR A=\"CTR1\"/></ISO11783_TaskData>");
        var field = Name(session, s => s.TaskData.Customers[0], "Last name");
        Assert.Contains(session.Current!.Diagnostics, e => e.Diagnostic.Descriptor == IsoXmlDiagnostics.MissingRequiredAttribute && field.IsAbout(e.Diagnostic));

        await session.RenameAsync(field, "Smith");

        var change = Assert.Single(session.Current.Changes);
        Assert.True(change.WasMissing);
        Assert.False(change.CanUndo);
        Assert.DoesNotContain(session.Current.Diagnostics, e => field.IsAbout(e.Diagnostic));

        await session.UndoAsync(change);
        Assert.Equal("Smith", session.Current.Set.TaskData.Customers[0].LastName);
        Assert.Single(session.Current.Changes);
    }

    [Fact]
    public async Task Refuses_a_name_with_a_character_a_file_cannot_hold()
    {
        var session = await OpenAsync();
        var field = Name(session, s => s.TaskData.Partfields[0]);

        Assert.Contains("cannot hold", await session.RenameAsync(field, "North\vfield"), StringComparison.Ordinal);
        Assert.Contains("cannot hold", await session.RenameAsync(field, "North \uD800"), StringComparison.Ordinal);
        Assert.Null(await session.RenameAsync(field, "Nord \U0001F33E feld"));
    }

    [Fact]
    public async Task Says_why_a_name_was_not_changed_while_busy_or_for_a_set_no_longer_open()
    {
        var session = await OpenAsync();
        var old = Name(session, s => s.TaskData.Partfields[0]);
        var finish = KeepBusy(session);

        Assert.Contains("busy", await session.RenameAsync(old, "North field"), StringComparison.Ordinal);
        await finish();

        var current = session.Current!;
        await session.OpenAsync(current.Name, () => TaskDataOpener.ReopenAsync(current));
        Assert.Contains("no longer part", await session.RenameAsync(old, "North field"), StringComparison.Ordinal);
        Assert.Empty(session.Current!.Changes);
    }

    [Fact]
    public async Task The_map_and_its_pickers_show_the_new_names()
    {
        var session = await OpenAsync();
        var opened = session.Current!;
        var state = new MapState();
        state.Show(opened, null);
        state.FieldsSent(state.Changes());
        var fields = opened.Fields;

        await session.RenameAsync(Name(session, s => s.TaskData.Tasks[0]), "Spraying");
        Assert.Same(fields, opened.Fields);
        Assert.False(state.Changes().Fields);

        await session.RenameAsync(Name(session, s => s.TaskData.Partfields[0]), "North field");
        Assert.NotSame(fields, opened.Fields);
        Assert.Contains("North field", opened.Fields.GeoJson, StringComparison.Ordinal);
        Assert.True(state.Changes().Fields);

        Assert.Equal("Spraying", new GridChoice(opened.Set.TaskData.Tasks[0], new IsoGrid(), null).Title);
        Assert.StartsWith("Spraying", new TrackChoice(opened.Set.TaskData.Tasks[0], new IsoTimeLog()).Title, StringComparison.Ordinal);
    }

    [Fact]
    public void Names_an_element_without_a_name_or_ID_by_its_kind()
    {
        Assert.Equal("Task without a name", ModelTree.Name(new IsoTask()));
        Assert.Equal("Worker without a name", ModelTree.Name(new IsoWorker()));
        Assert.Equal("TSK4", ModelTree.Name(new IsoTask { Id = new IsoId("TSK", 4) }));
    }

    private static NameField Name(TaskDataSession session, Func<TaskDataSet, IsoElement> element, string label = "Name") =>
        NameEdits.Of(element(session.Current!.Set)).Single(f => f.Label == label);

    private static async Task<TaskDataSession> OpenAsync(string taskData = TaskData)
    {
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, xml) in new[] { ("TASKDATA/TASKDATA.XML", taskData), ("TASKDATA/PFD00001.XML", Partfields) })
            {
                await using var stream = await archive.CreateEntry(name).OpenAsync(Token);
                await stream.WriteAsync(Encoding.UTF8.GetBytes(xml), Token);
            }
        }

        var bytes = zip.ToArray();
        var session = new TaskDataSession();
        Assert.True(await session.OpenAsync("made-up.zip", () => TaskDataOpener.OpenFileAsync("made-up.zip", bytes.Length, new MemoryStream(bytes), Token)));
        return session;
    }
}
