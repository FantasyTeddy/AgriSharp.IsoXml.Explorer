using System.Globalization;
using AgriSharp.IsoXml.DataDictionary;
using AgriSharp.IsoXml.Diagnostics;
using AgriSharp.IsoXml.Model;

namespace AgriSharp.IsoXml.Explorer.Core;

/// <summary>A text that may lead to an element of the model tree.</summary>
/// <param name="Text">The text, e.g. "North field".</param>
/// <param name="Target">The element it names, if the tree shows it.</param>
/// <param name="Note">
/// What the app adds about it, e.g. "responsible" for a worker, the area of a partfield or where a farm is.
/// </param>
public sealed record Named(string Text, IsoElement? Target = null, string? Note = null);

/// <summary>A product allocated to a task.</summary>
/// <param name="Product">The product.</param>
/// <param name="Amount">How much, if stated, in the unit of the allocation's value presentation.</param>
/// <param name="Mode">The transfer mode, e.g. "filling", if stated.</param>
/// <param name="Ddi">What the amount is, as its DDI, if stated.</param>
public sealed record ProductUse(Named Product, ProductAmount? Amount, string? Mode, DdiLabel? Ddi);

/// <summary>An amount of a product.</summary>
/// <param name="Number">The number, e.g. "1200".</param>
/// <param name="Unit">Its unit, e.g. "l", if known.</param>
/// <param name="ByDictionary">Whether the data dictionary scaled it, as the allocation's value presentation does not.</param>
public sealed record ProductAmount(string Number, string? Unit, bool ByDictionary);

/// <summary>When a task was worked on, short enough for one line.</summary>
/// <param name="Text">
/// The period with what repeats said once, e.g. "16 Mar 2027, 09:00–09:21"; the offset is left out when
/// <paramref name="Offset"/> gives it. With several periods and no <paramref name="Timeline"/>, it says how many.
/// </param>
/// <param name="Offset">
/// The offset of the times the text shows, short, e.g. "UTC+1", for a chip after them; <see langword="null"/> for none, and
/// when words follow the times, as the text then writes the offset itself.
/// </param>
/// <param name="Timeline">
/// Its periods along the time from the first start to the last stop, for two or more periods that all state a stop at
/// or after their start, all in one offset, over a span of some length; else <see langword="null"/>.
/// </param>
/// <param name="Periods">How many periods it was worked in.</param>
public sealed record WorkedSpan(string Text, string? Offset, WorkedTimeline? Timeline, int Periods);

/// <summary>Worked periods along the time from the first start to the last stop.</summary>
/// <param name="Dates">The day, e.g. "1 Aug 2027", or the first and last day, e.g. "1 Aug 2027 – 2 Aug 2027".</param>
/// <param name="From">The first start's time of day, e.g. "09:30".</param>
/// <param name="To">The last stop's time of day.</param>
/// <param name="Pieces">The periods in the order they start.</param>
public sealed record WorkedTimeline(string Dates, string From, string To, IReadOnlyList<WorkedPiece> Pieces);

/// <summary>A task controller's capabilities (TCC) at a glance.</summary>
/// <param name="Stage">
/// The stage of ISO 11783-10 it follows, said as what its label stands for, e.g. "Second edition", with
/// the label below, e.g. "of ISO 11783-10 (E2.FDIS)"; none if it cannot be read or the schema does not label it.
/// </param>
/// <param name="Capabilities">The capabilities it announces, each with its bit; empty if none; null if they cannot be read.</param>
/// <param name="SectionControl">
/// Its booms and sections for section control, e.g. "6 booms, 254 sections", with its control channels below, as
/// written; none if none of them can be read.
/// </param>
public sealed record ControllerSummary(SummaryLine? Stage, IReadOnlyList<Capability>? Capabilities, SummaryLine? SectionControl);

/// <summary>A capability a task controller announces.</summary>
/// <param name="Name">Its name, e.g. "Documentation", or "Reserved".</param>
/// <param name="Bit">Its bit, 0 to 7.</param>
public sealed record Capability(string Name, int Bit);

/// <summary>A base station (BSN) at a glance.</summary>
/// <param name="Position">Where it is, e.g. "52.34424° N, 7.234353° E", the degrees as the file gives them; none if they cannot be read.</param>
/// <param name="Altitude">
/// Its altitude, e.g. "altitude 0.4 m", from millimetres as the implementations we know read it (the schema gives no
/// unit); none if it cannot be read.
/// </param>
/// <param name="Partfields">
/// The partfields whose guidance patterns name it, each with its distance from the station to its boundary, if it has
/// one, and the patterns, e.g. "14.8 km away, GuidancePattern", as the note.
/// </param>
public sealed record StationSummary(string? Position, string? Altitude, IReadOnlyList<Named> Partfields);

/// <summary>A coded comment (CCT) at a glance.</summary>
/// <param name="Scope">Its scope as the schema names it, e.g. "Global scope"; none if it cannot be read.</param>
/// <param name="Values">The names of its list values, which have no page of their own.</param>
/// <param name="Group">Its group, if it names one.</param>
/// <param name="Tasks">
/// The tasks that use it, naming it or one of its values, each with what was chosen there: the value and the free text,
/// e.g. "Dry, Edge of the pond left standing"; none if neither.
/// </param>
public sealed record CommentSummary(string? Scope, IReadOnlyList<string> Values, Named? Group, IReadOnlyList<(IsoTask Task, string? Chosen)> Tasks);

/// <summary>A group of coded comments (CCG) at a glance.</summary>
/// <param name="Comments">Its coded comments, each with its scope, e.g. "Global", as the note.</param>
public sealed record CommentGroupSummary(IReadOnlyList<Named> Comments);

/// <summary>A colour legend (CLD) at a glance.</summary>
/// <param name="Pieces">The ranges along a bar, in the order of their lowest values; none without ranges.</param>
/// <param name="Ranges">The ranges as lines, in the same order, e.g. "0 to 300" with "colour 1".</param>
/// <param name="Default">The default colour, with "Default" as its text, if the legend states one.</param>
/// <param name="Presentations">The value presentations that use the legend, each by its unit as its page is headed, else by its name.</param>
public sealed record ColourLegendSummary(IReadOnlyList<LegendPiece> Pieces, IReadOnlyList<ColourLine> Ranges, ColourLine? Default, IReadOnlyList<Named> Presentations);

/// <summary>A colour of a colour legend with what it stands for.</summary>
/// <param name="Text">What it stands for, e.g. "0 to 300" or "Default".</param>
/// <param name="Code">Its colour code, e.g. "colour 1", or "colour 240, proprietary" for one the app cannot know.</param>
/// <param name="Colour">Its colour as CSS, e.g. "#009900"; none for a proprietary colour code.</param>
public sealed record ColourLine(string Text, string Code, string? Colour);

/// <summary>A crop type (CTP) at a glance.</summary>
/// <param name="Varieties">Its varieties, each with its product where it names one; varieties have no page of their own.</param>
/// <param name="Group">Its product group, if it names one.</param>
/// <param name="Partfields">The partfields growing it, each with its variety, if named, as the note, e.g. "variety PopCorn".</param>
public sealed record CropSummary(IReadOnlyList<CropVarietyLine> Varieties, Named? Group, IReadOnlyList<Named> Partfields);

/// <summary>A variety of a crop type.</summary>
/// <param name="Name">Its name, e.g. "PopCorn".</param>
/// <param name="Product">Its product, if it names one.</param>
public sealed record CropVarietyLine(string Name, Named? Product);

/// <summary>A product group (PGP) at a glance.</summary>
/// <param name="Products">The products in it.</param>
/// <param name="CropTypes">The crop types in it.</param>
public sealed record ProductGroupSummary(IReadOnlyList<Named> Products, IReadOnlyList<Named> CropTypes);

/// <summary>An attached file (AFE) at a glance.</summary>
/// <param name="Holds">
/// What the file is: "Link list" with its groups and links, e.g. "2 groups, 4 links", "empty" or "could not be read";
/// another file's size, e.g. "400 B", or "In the set" where its size is not known, with "could not be read" below if
/// the set cannot use it; or "Not in the set" with the length the attached file states.
/// </param>
/// <param name="Kept">Whether the task controller keeps it, e.g. "Kept by the task controller"; none if not stated.</param>
public sealed record AttachedFileSummary(SummaryLine Holds, SummaryLine? Kept);

/// <summary>A cultural practice (CPC) or an operation technique (OTQ) at a glance.</summary>
/// <param name="RelatedKind">What <paramref name="Related"/> lists: "Operation techniques" or "Cultural practices".</param>
/// <param name="Related">A practice's operation techniques, or the practices a technique belongs to.</param>
/// <param name="Tasks">
/// The tasks that name it, each with the other half where the task names it, e.g. "with Deep Drilling" for a practice or
/// "for Drilling" for a technique.
/// </param>
public sealed record PracticeSummary(string RelatedKind, IReadOnlyList<Named> Related, IReadOnlyList<(IsoTask Task, string? With)> Tasks);

/// <summary>A colour legend with its ranges along a bar from the lowest value to the highest.</summary>
/// <param name="Legend">The colour legend.</param>
/// <param name="From">The lowest value of its ranges, as the file states it, e.g. "0"; none without ranges.</param>
/// <param name="To">The highest value, e.g. "1300".</param>
/// <param name="Pieces">The ranges in the order of their lowest values; none without ranges, e.g. if the legend is not found.</param>
public sealed record LegendBar(Named Legend, string? From, string? To, IReadOnlyList<LegendPiece> Pieces);

/// <summary>A range of a colour legend on its bar.</summary>
/// <param name="From">Where it starts, as a share from 0 to 1 of the bar.</param>
/// <param name="To">Where it stops, as a share.</param>
/// <param name="Colour">Its colour as CSS, e.g. "#009900"; none for a proprietary colour code.</param>
/// <param name="Text">What it says, e.g. "301 to 600: colour 2".</param>
public sealed record LegendPiece(double From, double To, string? Colour, string Text);

/// <summary>A worked period on a timeline.</summary>
/// <param name="From">Where it starts, as a share from 0 to 1 of the timeline.</param>
/// <param name="To">Where it stops, as a share.</param>
/// <param name="Times">When, e.g. "09:30–12:00", with dates when the timeline spans days.</param>
public sealed record WorkedPiece(double From, double To, string Times);

/// <summary>How to reach a customer, as the file states it; at least one is given.</summary>
public sealed record CustomerContact(string? Phone, string? Mobile, string? EMail);

/// <summary>Two devices of a task that its connections join, as positions in its list of devices.</summary>
public sealed record DeviceLink(int First, int Second);

/// <summary>A device of a task, as its position in <see cref="TaskCard.Devices"/>, with the devices connected to it.</summary>
public sealed record DeviceNode(int Device, IReadOnlyList<DeviceNode> Connected);

/// <summary>A task as a reader would describe it: what, where, for whom, when, with what.</summary>
/// <param name="Task">The task.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Id">Its ID, if it has one.</param>
/// <param name="Status">Its status.</param>
/// <param name="Field">The partfield it is for, with its stated area.</param>
/// <param name="Farm">
/// The farm the task names, with where it is as the note if the file states it, e.g. "12345 Greenfield".
/// </param>
/// <param name="Customer">The customer the task names, with where they are as the note if the file states it.</param>
/// <param name="Contact">How to reach that customer, if the file states it.</param>
/// <param name="Planned">When it is planned to start.</param>
/// <param name="PlannedAt">
/// The same as a point in time, in ticks since 0001-01-01 UTC, for sorting; a time without an offset is read with the
/// offset most times of the set state.
/// </param>
/// <param name="Worked">When it was worked on, as a period.</param>
/// <param name="WorkedFor">
/// How long it was worked on: the periods' lengths from start to stop, or else their stated durations; pauses between
/// periods are not counted.
/// </param>
/// <param name="WorkedFrom">When the work started, as written.</param>
/// <param name="WorkedAt">The same as a point in time like <paramref name="PlannedAt"/>, for sorting.</param>
/// <param name="Rates">The values its treatment zones set, one line each.</param>
/// <param name="Products">The products allocated to it.</param>
/// <param name="Workers">The responsible worker and the allocated ones.</param>
/// <param name="Devices">The allocated devices.</param>
/// <param name="Links">The devices its connections join.</param>
/// <param name="Grids">How many grids (e.g. a prescription map) it has.</param>
/// <param name="TimeLogs">How many TimeLogs (recorded data) it has.</param>
/// <param name="TimesNotRead">
/// How many of its times have a start that is missing or cannot be read; they are left out of <paramref name="Planned"/>
/// and <paramref name="Worked"/>.
/// </param>
/// <param name="Zones">The values its treatment zones set, as <paramref name="Rates"/> gives them, with their size.</param>
/// <param name="Progress">
/// How far it got, for a status line; <see langword="null"/> for a status the standard does not define.
/// </param>
public sealed record TaskCard(
    IsoTask Task,
    string Title,
    string? Id,
    string Status,
    Named? Field,
    Named? Farm,
    Named? Customer,
    CustomerContact? Contact,
    string? Planned,
    long? PlannedAt,
    WorkedSpan? Worked,
    TimeSpan? WorkedFor,
    string? WorkedFrom,
    long? WorkedAt,
    IReadOnlyList<string> Rates,
    IReadOnlyList<ProductUse> Products,
    IReadOnlyList<Named> Workers,
    IReadOnlyList<Named> Devices,
    IReadOnlyList<DeviceLink> Links,
    int Grids,
    int TimeLogs,
    int TimesNotRead,
    IReadOnlyList<ZoneRate> Zones,
    TaskProgress? Progress);

/// <summary>A value a treatment zone of a task sets, e.g. for a bar by rate.</summary>
/// <param name="Code">The zone's code, as the cells of a type 1 grid name it.</param>
/// <param name="Zone">The zone, e.g. "Zone 1 Low (default)".</param>
/// <param name="Value">The product, if any, and the value, e.g. "Urea, Setpoint Mass Per Area = 150 kg/ha".</param>
/// <param name="Share">
/// The value as a share of the largest value the task's zones set for the same DDI, from 0 to 1; 0 for a value of 0 or
/// less. <see langword="null"/> if no other zone value has the DDI: values of different DDIs are not compared.
/// </param>
public sealed record ZoneRate(byte Code, string Zone, string Value, double? Share);

/// <summary>How far a step of a task's status line got.</summary>
public enum StepState
{
    /// <summary>Passed.</summary>
    Done,

    /// <summary>Where the task is.</summary>
    Current,

    /// <summary>Not reached.</summary>
    Ahead,

    /// <summary>Where the task is, paused.</summary>
    Paused,

    /// <summary>Where the task ended, canceled.</summary>
    Canceled,
}

/// <summary>A step of a task's status line.</summary>
/// <param name="Label">E.g. "Running", or "Paused" in its place.</param>
/// <param name="State">How far it got.</param>
/// <param name="When">When the task reached it, if the task's times say so.</param>
public sealed record TaskStep(string Label, StepState State, string? When);

/// <summary>
/// A task's status (ISO 11783-10 TSK.G) as a line of steps: planned, running, completed. A paused task is in the
/// running step, paused; a canceled one ends where it got. A template has no steps, only a note.
/// </summary>
/// <param name="Steps">The steps, in order; none for a template.</param>
/// <param name="Note">What the status means when there are no steps, e.g. for a template.</param>
public sealed record TaskProgress(IReadOnlyList<TaskStep> Steps, string? Note);

/// <summary>A partfield with what it belongs to and the tasks for it.</summary>
/// <param name="Partfield">The partfield.</param>
/// <param name="Title">Its name, or its ID if it has none.</param>
/// <param name="Area">
/// Its stated area in hectares (see <see cref="TaskOverview.Area"/>), or what the diagnostics say about it, e.g.
/// "missing".
/// </param>
/// <param name="BoundaryArea">
/// The area of its boundary as the library computes it, compared with the stated area (see <see cref="AreaText.Of"/>);
/// <see langword="null"/> if it has no boundary or the map was not read.
/// </param>
/// <param name="Field">The field it is part of (PFD.I), itself a partfield.</param>
/// <param name="Farm">The farm.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Tasks">The tasks that refer to it.</param>
/// <param name="StatedSquareMetres">
/// The stated area in square metres, to compare; <see langword="null"/> if it is missing, cannot be read or is 0.
/// </param>
/// <param name="BoundarySquareMetres">The area of its boundary in square metres, if it has one and the map was read.</param>
public sealed record FieldRow(
    IsoPartfield Partfield,
    string Title,
    string Area,
    string? BoundaryArea,
    Named? Field,
    Named? Farm,
    Named? Customer,
    IReadOnlyList<IsoTask> Tasks,
    double? StatedSquareMetres,
    double? BoundarySquareMetres);

/// <summary>A partfield at a glance, for its details: a line per subject, each only if the file says something.</summary>
/// <param name="Area">The area as a figure, with how the boundary's area compares.</param>
/// <param name="Field">The field it is part of (PFD.I), itself a partfield.</param>
/// <param name="Farm">The farm, with where it is as its note.</param>
/// <param name="Customer">The customer, with where they are as its note.</param>
/// <param name="Contact">How to reach the customer, if the file says.</param>
/// <param name="Crop">The crop type.</param>
/// <param name="Variety">The crop variety.</param>
/// <param name="Areas">What its polygons are, e.g. "boundary, 2 obstacles".</param>
/// <param name="Others">What else it holds for the map, e.g. "3 guidance patterns, 4 points".</param>
/// <param name="Tasks">Its tasks as given, each with its status and the day its work began, e.g. "running, 16 Mar 2027".</param>
public sealed record FieldSummary(
    AreaLine Area,
    Named? Field,
    Named? Farm,
    Named? Customer,
    CustomerContact? Contact,
    Named? Crop,
    Named? Variety,
    string? Areas,
    string? Others,
    IReadOnlyList<(TaskCard Card, string Note)> Tasks);

/// <summary>An area as a figure, e.g. "5.81 ha", with a note on how it was found or compares, e.g. "boundary 5.79 ha, matches".</summary>
public sealed record AreaLine(string Figure, string? Note);

/// <summary>The partfields that refer to a farm or a customer, with their area together.</summary>
/// <param name="Area">
/// Their area together as the figure, as for a set; the note says when only some have one, e.g. "area of 2 of 3";
/// <see langword="null"/> if none has an area.
/// </param>
/// <param name="Shown">The first of them, each with its area as the note, as its own summary gives it.</param>
/// <param name="All">All of them.</param>
public sealed record PartfieldList(AreaLine? Area, IReadOnlyList<Named> Shown, IReadOnlyList<IsoPartfield> All)
{
    /// <summary>How many there are.</summary>
    public int Count => All.Count;
}

/// <summary>A farm at a glance, for its details: a line per subject, each only if the set says something.</summary>
/// <param name="Address">
/// Its street and PO box; below, postal code and city, state and country, which lead when there is neither.
/// </param>
/// <param name="Customer">Its customer, with where they are as the note.</param>
/// <param name="Contact">How to reach the customer, if the file says.</param>
/// <param name="Partfields">The partfields that refer to it.</param>
/// <param name="Tasks">The tasks that refer to it.</param>
public sealed record FarmSummary(SummaryLine? Address, Named? Customer, CustomerContact? Contact, PartfieldList Partfields, IReadOnlyList<IsoTask> Tasks);

/// <summary>What a customer's number is, as the file states it (CTR.J, K and L).</summary>
public enum NumberKind
{
    /// <summary>A phone number.</summary>
    Phone,

    /// <summary>A mobile number.</summary>
    Mobile,

    /// <summary>A fax number.</summary>
    Fax,
}

/// <summary>A number to reach a customer by.</summary>
/// <param name="Number">The number, as the file states it.</param>
/// <param name="Kind">What it is.</param>
public sealed record ContactNumber(string Number, NumberKind Kind);

/// <summary>A customer at a glance, for their details: a line per subject, each only if the set says something.</summary>
/// <param name="Address">
/// Their street and PO box; below, postal code and city, state and country, which lead when there is neither.
/// </param>
/// <param name="Numbers">Their phone, mobile and fax numbers, in that order, those stated.</param>
/// <param name="EMail">Their e-mail address, if stated.</param>
/// <param name="Farms">The first farms that refer to them, each with where it is as the note.</param>
/// <param name="AllFarms">All farms that refer to them.</param>
/// <param name="Partfields">The partfields that refer to them.</param>
/// <param name="Tasks">The tasks that refer to them.</param>
public sealed record CustomerSummary(
    SummaryLine? Address,
    IReadOnlyList<ContactNumber> Numbers,
    string? EMail,
    IReadOnlyList<Named> Farms,
    IReadOnlyList<IsoFarm> AllFarms,
    PartfieldList Partfields,
    IReadOnlyList<IsoTask> Tasks);

/// <summary>What a mixture is made of, as the file states it (PDT.F, PDT.G and its PRN).</summary>
/// <param name="Kind">"Mixture" or "Temporary mixture".</param>
/// <param name="Total">Its recipe quantity (PDT.G), as stated.</param>
/// <param name="Ddi">The DDI its quantities are stated in (PDT.E), if stated.</param>
/// <param name="Parts">Its products, each with its quantity (PRN.B) as the note.</param>
public sealed record MixtureParts(string Kind, string? Total, DdiLabel? Ddi, IReadOnlyList<Named> Parts);

/// <summary>A mixture a product is part of.</summary>
/// <param name="Mixture">The mixture.</param>
/// <param name="Quantity">The product's quantity in it, as stated.</param>
/// <param name="Total">The mixture's recipe quantity, if stated.</param>
public sealed record MixtureUse(Named Mixture, string Quantity, string? Total);

/// <summary>A product at a glance, for its details: a line per subject, each only if the set says something.</summary>
/// <param name="Group">Its product group (PDT.C).</param>
/// <param name="CropType">Whether the group is a crop type (PGP.C, version 4).</param>
/// <param name="Mixture">For a mixture, what it is made of; <see langword="null"/> for a single product.</param>
/// <param name="PartOf">The mixtures it is part of.</param>
/// <param name="Tasks">The tasks that allocate it or whose treatment zones set a value for it.</param>
public sealed record ProductSummary(Named? Group, bool CropType, MixtureParts? Mixture, IReadOnlyList<MixtureUse> PartOf, IReadOnlyList<IsoTask> Tasks);

/// <summary>A worker at a glance, for their details: a line per subject, each only if the set says something.</summary>
/// <param name="Address">
/// Their street and PO box; below, postal code and city, state and country, which lead when there is neither.
/// </param>
/// <param name="Numbers">Their phone and mobile numbers, those stated.</param>
/// <param name="EMail">Their e-mail address, if stated.</param>
/// <param name="Licence">Their licence number (WKR.L), if stated.</param>
/// <param name="Tasks">The tasks they are responsible for or allocated to.</param>
/// <param name="Responsible">Of those, the ones that name them as the responsible worker (TSK.F).</param>
public sealed record WorkerSummary(
    SummaryLine? Address,
    IReadOnlyList<ContactNumber> Numbers,
    string? EMail,
    string? Licence,
    IReadOnlyList<IsoTask> Tasks,
    IReadOnlySet<IsoTask> Responsible);

/// <summary>A value presentation (VPN) at a glance.</summary>
/// <param name="Unit">Its unit as the page writes it, e.g. "L/ha", if stated.</param>
/// <param name="Steps">
/// How a stored value is calculated: what one step is worth, e.g. "Steps of 0.001 kg"; below, only with an offset,
/// where zero is stored, e.g. "stored 5 → 0.00 kg". None if the scale or offset is missing or cannot be read, or the
/// scale is not positive.
/// </param>
/// <param name="Shown">
/// How a value is written: its decimals, e.g. "Shown with 2 decimals"; below, an example, e.g. "e.g. stored 1005 →
/// 1.00 kg", unless it would show 0 or need a stored value no file can hold. None without <paramref name="Steps"/> or
/// if the decimals are missing or cannot be read.
/// </param>
/// <param name="Legend">Its colour legend, if it names one, with its ranges as a bar.</param>
/// <param name="Tasks">The tasks that use it, each with what in it does, e.g. "setpoints in 3 treatment zones".</param>
/// <param name="Products">The products whose quantities it shows.</param>
public sealed record PresentationSummary(
    string? Unit,
    SummaryLine? Steps,
    SummaryLine? Shown,
    LegendBar? Legend,
    IReadOnlyList<(IsoTask Task, string Uses)> Tasks,
    IReadOnlyList<Named> Products);

/// <summary>Where a set was written, as its origin (the root's DataTransferOrigin) says.</summary>
public enum SetOrigin
{
    /// <summary>In the office: by farm management software.</summary>
    Office,

    /// <summary>On the machine: by a task controller.</summary>
    Machine,

    /// <summary>An origin the standard does not define.</summary>
    Undefined,
}

/// <summary>A set at a glance, for its details: a line per subject, each only if the set says something.</summary>
/// <param name="Origin">Where it was written.</param>
/// <param name="Writer">The software that wrote it, by name if stated; below, where, the other software and the language.</param>
/// <param name="Work">Its tasks by status, e.g. "3 tasks planned, 1 running"; below, the days the work spans.</param>
/// <param name="Area">
/// The partfields' area together as the figure, e.g. "64.3 ha", each as its own summary gives it (the stated area, else
/// the boundary's), a field whose partfields the set holds left out for them; below, its partfields, farms and
/// customers. <see langword="null"/> if no partfield has an area.
/// </param>
/// <param name="Fields">Without an area: its partfields, farms and customers; <see langword="null"/> if it has none.</param>
/// <param name="Holds">Its devices, products and workers; below, the other kinds it holds.</param>
/// <param name="Files">How many files it has; below, the TimeLogs and grids its tasks refer to, and its link list.</param>
public sealed record SetSummary(
    SetOrigin Origin,
    SummaryLine Writer,
    SummaryLine Work,
    AreaLine? Area,
    SummaryLine? Fields,
    SummaryLine? Holds,
    SummaryLine Files);

/// <summary>The tasks and fields of a set, described for reading rather than as elements.</summary>
public static class TaskOverview
{
    /// <summary>The tasks, in the order of the set.</summary>
    /// <param name="set">The set.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: values they report as missing or unreadable are described as such, not as the
    /// default the model holds.
    /// </param>
    /// <param name="names">The data dictionary the user loaded, if any: DDI names, and units where the file states none.</param>
    public static IReadOnlyList<TaskCard> Tasks(TaskDataSet set, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        var marks = ValueMarks.From(diagnostics);
        var assumed = AssumedOffset(set);
        return [.. set.TaskData.Tasks.Select(t => Card(t, assumed, marks, names))];
    }

    /// <summary>Some tasks of the set, as <see cref="Tasks"/> describes them, e.g. those of a partfield.</summary>
    /// <param name="set">The set; its times decide the offset assumed for a time without one.</param>
    /// <param name="tasks">The tasks, in the order wanted.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public static IReadOnlyList<TaskCard> Cards(TaskDataSet set, IEnumerable<IsoTask> tasks, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(tasks);
        var marks = ValueMarks.From(diagnostics);
        var assumed = AssumedOffset(set);
        return [.. tasks.Select(t => Card(t, assumed, marks, names))];
    }

    /// <summary>One task of the set, as <see cref="Tasks"/> describes it.</summary>
    /// <param name="set">The set; its times decide the offset assumed for a time without one.</param>
    /// <param name="task">The task.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="names">The data dictionary the user loaded, if any.</param>
    public static TaskCard Task(TaskDataSet set, IsoTask task, IEnumerable<Diagnostic>? diagnostics = null, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(task);
        return Card(task, AssumedOffset(set), ValueMarks.From(diagnostics), names);
    }

    /// <summary>A partfield with what it belongs to and the tasks that refer to it, in the order of the set.</summary>
    /// <param name="set">The set.</param>
    /// <param name="partfield">The partfield.</param>
    /// <param name="diagnostics">The diagnostics shown for the set (see <see cref="Tasks"/>).</param>
    /// <param name="map">The partfields as read for the map, for the area of its boundary.</param>
    public static FieldRow Field(TaskDataSet set, IsoPartfield partfield, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(partfield);
        var marks = ValueMarks.From(diagnostics);
        return new FieldRow(
            partfield,
            ModelTree.Name(partfield),
            StatedArea(partfield, marks),
            BoundaryArea(partfield, marks, map),
            Name(partfield.Field),
            Name(partfield.Farm),
            Name(partfield.Customer),
            [.. set.TaskData.Tasks.Where(t => ReferenceEquals(t.Partfield?.Target, partfield))],
            marks.Of(partfield, nameof(partfield.Area)) is null && partfield.Area > 0 ? partfield.Area : null,
            map?.AreaOf(partfield));
    }

    /// <summary>A partfield at a glance, from its row and the cards of the tasks to show.</summary>
    /// <param name="set">The set.</param>
    /// <param name="row">The partfield, as <see cref="Field"/> gives it.</param>
    /// <param name="tasks">The cards of the tasks to show, as <see cref="Cards"/> gives them.</param>
    /// <param name="map">The partfields as read for the map.</param>
    public static FieldSummary Summary(TaskDataSet set, FieldRow row, IEnumerable<TaskCard> tasks, FieldMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tasks);
        var partfield = row.Partfield;
        var others = new List<string>();
        if (partfield.GuidanceGroups.Sum(g => g.Patterns.Count) is var patterns and > 0)
        {
            others.Add(Counts.Of(patterns, "guidance pattern", "guidance patterns"));
        }

        if (partfield.LineStrings.Count > 0)
        {
            others.Add(Counts.Of(partfield.LineStrings.Count, "line", "lines"));
        }

        if (partfield.Points.Count > 0)
        {
            others.Add(Counts.Of(partfield.Points.Count, "point", "points"));
        }

        // The polygons in the order the standard lists their types; types it does not define last.
        var areas = string.Join(", ", partfield.Polygons.GroupBy(p => p.Type)
            .OrderBy(g => Enum.IsDefined(g.Key) ? 0 : 1).ThenBy(g => g.Key).Select(g => Polygons(g.Key, g.Count())));
        return new FieldSummary(
            AreaOf(row, map?.CouldNotRead(partfield) == true),
            row.Field,
            partfield.Farm?.Target is { } farm ? row.Farm! with { Note = Place(farm.PostalCode, farm.City, farm.Country) } : row.Farm,
            partfield.Customer?.Target is { } customer
                ? row.Customer! with { Note = Place(customer.PostalCode, customer.City, customer.Country) }
                : row.Customer,
            partfield.Customer?.Target is { } reached ? Contact(reached) : null,
            Name(partfield.CropType),
            Name(partfield.CropVariety),
            areas.Length > 0 ? areas : null,
            others.Count > 0 ? string.Join(", ", others) : null,
            Noted(set, tasks));
    }

    // The stated area is the figure; with none that can be compared, the boundary's.
    private static AreaLine AreaOf(FieldRow row, bool unreadable)
    {
        const string NotRead = "boundary cannot be read (see the map)";
        if (row.StatedSquareMetres is { } stated)
        {
            return new AreaLine(row.Area, row.BoundarySquareMetres is { } boundary
                ? $"boundary {Hectares(boundary)}, {Compared(boundary, stated)}"
                : unreadable ? NotRead : "no boundary area to compare");
        }

        if (row.BoundarySquareMetres is { } computed)
        {
            return new AreaLine(Hectares(computed), row.Partfield.Area == 0 && row.Area == Area(0)
                ? "from the boundary; the file states 0"
                : $"from the boundary; stated area {row.Area}");
        }

        // A stated area that is missing or cannot be read says so, e.g. "stated area missing".
        return new AreaLine(row.Partfield.Area == 0 && row.Area == Area(0) ? row.Area : $"stated area {row.Area}", unreadable ? NotRead : null);
    }

    private static string Hectares(double squareMetres) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(squareMetres) / 10_000:0.####} ha");

    // As the library compares them for ISOX3004: the stated area against the boundary's, matching within 1 %; the
    // percentage then reads as the problem gives it.
    private static string Compared(double boundary, double stated)
    {
        var difference = (stated - boundary) / boundary * 100;
        return Math.Abs(difference) <= 1
            ? "matches"
            : string.Create(CultureInfo.InvariantCulture, $"stated {Math.Abs(difference):0.0} % {(difference > 0 ? "more" : "less")}");
    }

    private static string Polygons(IsoPolygonType type, int count) => type switch
    {
        IsoPolygonType.PartfieldBoundary => Counted(count, "boundary", "boundaries"),
        IsoPolygonType.TreatmentZone => Counts.Of(count, "treatment zone", "treatment zones"),
        IsoPolygonType.WaterSurface => Counts.Of(count, "water surface", "water surfaces"),
        IsoPolygonType.Building => Counts.Of(count, "building", "buildings"),
        IsoPolygonType.Road => Counts.Of(count, "road", "roads"),
        IsoPolygonType.Obstacle => Counts.Of(count, "obstacle", "obstacles"),
        IsoPolygonType.Flag => Counts.Of(count, "flag", "flags"),
        IsoPolygonType.Other => Counts.Of(count, "other area", "other areas"),
        IsoPolygonType.Mainfield => Counts.Of(count, "main field", "main fields"),
        IsoPolygonType.Headland => Counts.Of(count, "headland", "headlands"),
        IsoPolygonType.BufferZone => Counts.Of(count, "buffer zone", "buffer zones"),
        IsoPolygonType.Windbreak => Counts.Of(count, "windbreak", "windbreaks"),
        _ => Counts.Of(count, $"area of type {(byte)type}", $"areas of type {(byte)type}") + " (not defined by the standard)",
    };

    // One boundary is the usual case and reads without its count.
    private static string Counted(int count, string one, string many) => count == 1 ? one : Counts.Of(count, one, many);

    /// <summary>A set at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="facts">What it holds, as <see cref="TaskDataSummary.Create"/> gives it.</param>
    /// <param name="diagnostics">The diagnostics shown for the set: a stated area they mark is not counted.</param>
    /// <param name="map">The partfields as read for the map, for the area of their boundaries.</param>
    public static SetSummary Summary(TaskDataSet set, TaskDataSummary facts, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(facts);
        var root = set.TaskData;
        var (origin, writer) = Writer(root);
        var marks = ValueMarks.From(diagnostics);
        var together = Together(set, root.Partfields, marks, map);
        var partfields = Joined(", ", Kind(root.Partfields.Count, "partfield", "partfields"), together?.Note);

        var fields = Joined(
            "; ",
            partfields,
            Listed(Kind(root.Farms.Count, "farm", "farms"), Kind(root.Customers.Count, "customer", "customers")));
        var counts = facts.Elements.ToDictionary(e => e.Code, e => e.Count);
        var holds = Listed(Kinds(counts, Main));
        var others = Listed(Kinds(counts, Others));
        var timeLogs = root.Tasks.Sum(t => t.TimeLogs.Count);
        var grids = root.Tasks.Sum(t => t.Grids.Count);
        var data = Listed(
            Kind(timeLogs, "TimeLog", "TimeLogs"),
            Kind(grids, "grid", "grids"),
            facts.Files.Any(f => f.Kind == SetFileKind.LinkList) ? "1 link list" : null);
        return new SetSummary(
            origin,
            writer,
            Work(set, marks),
            together is { } area ? new AreaLine(area.Figure, fields) : null,
            together is null && fields is not null ? new SummaryLine(fields, null) : null,
            holds is not null ? new SummaryLine(holds, others) : others is not null ? new SummaryLine(others, null) : null,
            new SummaryLine(Counts.Of(facts.Files.Count, "file", "files"), data));
    }

    /// <summary>A farm at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="farm">The farm.</param>
    /// <param name="diagnostics">The diagnostics shown for the set: a stated area they mark is not counted.</param>
    /// <param name="map">The partfields as read for the map, for the area of their boundaries.</param>
    /// <param name="shown">How many partfields to list at most.</param>
    public static FarmSummary Summary(TaskDataSet set, IsoFarm farm, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null, int shown = 50)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(farm);
        var root = set.TaskData;
        var customer = farm.Customer?.Target is { } owner
            ? Name(farm.Customer)! with { Note = Place(owner.PostalCode, owner.City, owner.Country) }
            : Name(farm.Customer);
        return new FarmSummary(
            Address(farm.Street, farm.POBox, farm.PostalCode, farm.City, farm.State, farm.Country),
            customer,
            farm.Customer?.Target is { } reached ? Contact(reached) : null,
            Partfields(set, [.. root.Partfields.Where(p => ReferenceEquals(p.Farm?.Target, farm))], ValueMarks.From(diagnostics), map, shown),
            [.. root.Tasks.Where(t => ReferenceEquals(t.Farm?.Target, farm))]);
    }

    /// <summary>A customer at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="customer">The customer.</param>
    /// <param name="diagnostics">The diagnostics shown for the set: a stated area they mark is not counted.</param>
    /// <param name="map">The partfields as read for the map, for the area of their boundaries.</param>
    /// <param name="shown">How many farms and partfields to list at most.</param>
    public static CustomerSummary Summary(TaskDataSet set, IsoCustomer customer, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? map = null, int shown = 50)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(customer);
        var root = set.TaskData;
        var numbers = new (string? Number, NumberKind Kind)[] { (customer.Phone, NumberKind.Phone), (customer.Mobile, NumberKind.Mobile), (customer.Fax, NumberKind.Fax) }
            .Where(n => Given(n.Number) is not null)
            .Select(n => new ContactNumber(Given(n.Number)!, n.Kind))
            .ToList();
        var farms = root.Farms.Where(f => ReferenceEquals(f.Customer?.Target, customer)).ToList();
        return new CustomerSummary(
            Address(customer.Street, customer.POBox, customer.PostalCode, customer.City, customer.State, customer.Country),
            numbers,
            Given(customer.EMail),
            [.. farms.Take(shown).Select(f => new Named(ModelTree.Name(f), ModelTree.Shows(f) ? f : null, Place(f.PostalCode, f.City, f.Country)))],
            farms,
            Partfields(set, [.. root.Partfields.Where(p => ReferenceEquals(p.Customer?.Target, customer))], ValueMarks.From(diagnostics), map, shown),
            [.. root.Tasks.Where(t => ReferenceEquals(t.Customer?.Target, customer))]);
    }

    /// <summary>A product at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="product">The product.</param>
    /// <param name="names">The DDI names loaded, if any, for the DDI of a mixture.</param>
    public static ProductSummary Summary(TaskDataSet set, IsoProduct product, IDdiDictionary? names = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(product);
        var root = set.TaskData;
        var mixture = product.Type is IsoProductType.Mixture or IsoProductType.TemporaryMixture || product.ProductRelations.Count > 0
            ? new MixtureParts(
                product.Type == IsoProductType.TemporaryMixture ? "Temporary mixture" : "Mixture",
                product.MixtureRecipeQuantity?.ToString(CultureInfo.InvariantCulture),
                product.QuantityDdi is { } ddi ? ValueText.Label(ddi, names) : null,
                [.. product.ProductRelations.Select(r => (Name(r.Product) ?? new Named("product not stated")) with
                    { Note = r.QuantityValue.ToString(CultureInfo.InvariantCulture) })])
            : null;
        var partOf = root.Products
            .SelectMany(m => m.ProductRelations.Where(r => ReferenceEquals(r.Product?.Target, product)).Select(r => new MixtureUse(
                new Named(ModelTree.Name(m), ModelTree.Shows(m) ? m : null),
                r.QuantityValue.ToString(CultureInfo.InvariantCulture),
                m.MixtureRecipeQuantity?.ToString(CultureInfo.InvariantCulture))))
            .ToList();
        var tasks = root.Tasks.Where(t =>
            t.ProductAllocations.Any(a => ReferenceEquals(a.Product?.Target, product))
            || t.TreatmentZones.Any(z => Sets(z.ProcessDataVariables, product))).ToList();
        return new ProductSummary(
            Name(product.ProductGroup),
            product.ProductGroup?.Target?.Type == IsoProductGroupType.CropType,
            mixture,
            partOf,
            tasks);
    }

    // Whether process data, or the process data within them, set a value for the product.
    private static bool Sets(IEnumerable<IsoProcessDataVariable> values, IsoProduct product) =>
        values.Any(v => ReferenceEquals(v.Product?.Target, product) || Sets(v.ProcessDataVariables, product));

    /// <summary>A worker at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="worker">The worker.</param>
    public static WorkerSummary Summary(TaskDataSet set, IsoWorker worker)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(worker);
        var root = set.TaskData;
        var responsible = new HashSet<IsoTask>(root.Tasks.Where(t => ReferenceEquals(t.ResponsibleWorker?.Target, worker)), ReferenceEqualityComparer.Instance);
        var tasks = root.Tasks.Where(t => responsible.Contains(t) || t.WorkerAllocations.Any(a => ReferenceEquals(a.Worker?.Target, worker))).ToList();
        var numbers = new (string? Number, NumberKind Kind)[] { (worker.Phone, NumberKind.Phone), (worker.Mobile, NumberKind.Mobile) }
            .Where(n => Given(n.Number) is not null)
            .Select(n => new ContactNumber(Given(n.Number)!, n.Kind))
            .ToList();
        return new WorkerSummary(
            Address(worker.Street, worker.POBox, worker.PostalCode, worker.City, worker.State, worker.Country),
            numbers,
            Given(worker.EMail),
            Given(worker.LicenseNumber),
            tasks,
            responsible);
    }

    /// <summary>A value presentation at a glance.</summary>
    /// <param name="set">The set.</param>
    /// <param name="presentation">The value presentation.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: a value they report as missing or unreadable is not used, as the model holds a
    /// default in its place.
    /// </param>
    public static PresentationSummary Summary(TaskDataSet set, IsoValuePresentation presentation, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(presentation);
        var marks = ValueMarks.From(diagnostics).Of(presentation);
        var unit = marks.ContainsKey(nameof(presentation.UnitDesignator)) ? null : Given(presentation.UnitDesignator) is { } given ? ValueText.LitreAsL(given) : null;

        // Shown = (stored + offset) × scale, rounded to the decimals (ISO 11783-10, D.25).
        // The calculation (scale and offset) and how a value is written (decimals) apart; the offset and the example
        // alike as a stored value and what it shows, rounded as the app rounds every value.
        SummaryLine? steps = null;
        SummaryLine? shown = null;
        if (!marks.ContainsKey(nameof(presentation.Scale)) && !marks.ContainsKey(nameof(presentation.Offset))
            && presentation.GetDisplayValue(0) is not null && double.IsFinite(presentation.Scale))
        {
            var scale = ValueScale.Of(presentation, null, null);

            // A stored value as a file can hold it, a 32-bit integer, with what it shows; none outside that range.
            string? Shows(long stored) => stored is < int.MinValue or > int.MaxValue
                ? null
                : string.Create(CultureInfo.InvariantCulture, $"stored {stored} → {scale.Number(stored)}{(unit is null ? "" : " " + unit)}");

            // Exactly as stated, to 15 significant digits without an exponent; a scale too small for that, which loading
            // reports, as the shortest text that reads back the same.
            var size = presentation.Scale >= 1e-15
                ? decimal.Parse(presentation.Scale.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                : presentation.Scale.ToString("R", CultureInfo.InvariantCulture);
            steps = new SummaryLine(unit is null ? $"Steps of {size}" : $"Steps of {size} {unit}", presentation.Offset == 0 ? null : Shows(-(long)presentation.Offset));

            if (!marks.ContainsKey(nameof(presentation.NumberOfDecimals)))
            {
                // The stored value that shows as one unit, or as one step where no whole number of steps makes a unit.
                // An example that shows 0 at the decimals, e.g. one step of 0.3 as a whole number, is left out.
                var perUnit = 1 / presentation.Scale;
                var whole = Math.Round(perUnit);
                var count = presentation.Scale <= 1 && perUnit <= int.MaxValue && Math.Abs(perUnit - whole) < 1e-9 * perUnit ? (long)whole : 1;
                var stored = count - presentation.Offset;
                var example = Math.Round(scale.Value(stored), Math.Min((int)presentation.NumberOfDecimals, 15)) == 0 ? null : Shows(stored);
                shown = new SummaryLine(
                    presentation.NumberOfDecimals == 0 ? "Shown as whole numbers" : "Shown with " + Counts.Of(presentation.NumberOfDecimals, "decimal", "decimals"),
                    example is null ? null : "e.g. " + example);
            }
        }

        var root = set.TaskData;
        var tasks = new List<(IsoTask, string)>();
        foreach (var task in root.Tasks)
        {
            var uses = new List<string>();
            var zones = task.TreatmentZones.Count(z => Presents(z.ProcessDataVariables, presentation));
            if (zones > 0)
            {
                uses.Add("setpoints in " + Counts.Of(zones, "treatment zone", "treatment zones"));
            }

            var allocations = task.ProductAllocations.Count(a => ReferenceEquals(a.ValuePresentation?.Target, presentation));
            if (allocations > 0)
            {
                uses.Add(allocations == 1 ? "quantity of 1 product allocation" : $"quantities of {allocations} product allocations");
            }

            var triggers = task.DataLogTriggers.Count(t => ReferenceEquals(t.ValuePresentation?.Target, presentation));
            if (triggers > 0)
            {
                uses.Add("values of " + Counts.Of(triggers, "log trigger", "log triggers"));
            }

            if (uses.Count > 0)
            {
                tasks.Add((task, string.Join(", ", uses)));
            }
        }

        return new PresentationSummary(
            unit,
            steps,
            shown,
            Bar(presentation.ColourLegend),
            tasks,
            [.. root.Products.Where(p => ReferenceEquals(p.ValuePresentation?.Target, presentation)).Select(p => new Named(ModelTree.Name(p), p, "quantities"))]);
    }

    // The capabilities by bit. The schema gives TCC.D no meaning; isoxml-go calls it the bit field of the functions the
    // task controller announces on the bus, and AgIsoStack++ names the bits of that announcement as here, the last
    // three reserved.
    private static readonly string[] CapabilityNames =
    [
        "Documentation", "TC-GEO without position-based control", "TC-GEO with position-based control",
        "Peer control assignment", "Implement section control", "Reserved", "Reserved", "Reserved",
    ];

    /// <summary>
    /// A task controller's capabilities at a glance: the stage of ISO 11783-10 it follows, the capabilities it announces
    /// and what it offers for section control.
    /// </summary>
    /// <param name="capabilities">The task controller's capabilities.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: a value they report as missing or unreadable is not used, as the model holds a
    /// default in its place.
    /// </param>
    public static ControllerSummary Summary(IsoTaskControllerCapabilities capabilities, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        var marks = ValueMarks.From(diagnostics).Of(capabilities);
        bool Read(string name) => !marks.ContainsKey(name);

        // The schema's labels name stages of the standard; FDIS.2 and E2.FDIS stand for the published editions, as
        // AgIsoStack++ reads them.
        var stage = !Read(nameof(capabilities.VersionNumber)) ? null : capabilities.VersionNumber switch
        {
            IsoTaskControllerVersion.Dis1 => new SummaryLine("First edition, draft", "of ISO 11783-10 (DIS.1)"),
            IsoTaskControllerVersion.Fdis1 => new SummaryLine("First edition, final draft", "of ISO 11783-10 (FDIS.1)"),
            IsoTaskControllerVersion.Fdis2 => new SummaryLine("First edition", "of ISO 11783-10 (FDIS.2)"),
            IsoTaskControllerVersion.E2Dis => new SummaryLine("Second edition, draft", "of ISO 11783-10 (E2.DIS)"),
            IsoTaskControllerVersion.E2Fdis => new SummaryLine("Second edition", "of ISO 11783-10 (E2.FDIS)"),
            _ => null,
        };
        IReadOnlyList<Capability>? provided = Read(nameof(capabilities.ProvidedCapabilities))
            ? [.. Enumerable.Range(0, 8).Where(bit => (capabilities.ProvidedCapabilities >> bit & 1) == 1).Select(bit => new Capability(CapabilityNames[bit], bit))]
            : null;
        var booms = Read(nameof(capabilities.NumberOfBoomsSectionControl)) ? Counts.Of(capabilities.NumberOfBoomsSectionControl, "boom", "booms") : null;
        var sections = Read(nameof(capabilities.NumberOfSectionsSectionControl)) ? Counts.Of(capabilities.NumberOfSectionsSectionControl, "section", "sections") : null;
        var channels = Read(nameof(capabilities.NumberOfControlChannels)) ? Counts.Of(capabilities.NumberOfControlChannels, "control channel", "control channels") : null;
        var sectionControl = Joined(", ", booms, sections) is { } counts
            ? new SummaryLine(counts, channels)
            : channels is null ? null : new SummaryLine(channels, null);
        return new ControllerSummary(stage, provided, sectionControl);
    }

    /// <summary>A base station at a glance: where it is and the partfields whose guidance patterns name it.</summary>
    /// <param name="set">The set the station is in.</param>
    /// <param name="station">The base station.</param>
    /// <param name="diagnostics">
    /// The diagnostics shown for the set: a value they report as missing or unreadable is not used, as the model holds a
    /// default in its place.
    /// </param>
    /// <param name="fields">The partfields' boundaries as read, for the distances; none, no distances.</param>
    public static StationSummary Summary(TaskDataSet set, IsoBaseStation station, IEnumerable<Diagnostic>? diagnostics = null, FieldMap? fields = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(station);
        var marks = ValueMarks.From(diagnostics).Of(station);
        var placed = !marks.ContainsKey(nameof(station.Latitude)) && !marks.ContainsKey(nameof(station.Longitude))
            && double.IsFinite(station.Latitude) && double.IsFinite(station.Longitude);
        var position = placed
            ? string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(station.Latitude):0.#########}° {(station.Latitude < 0 ? "S" : "N")}, {Math.Abs(station.Longitude):0.#########}° {(station.Longitude < 0 ? "W" : "E")}")
            : null;
        var altitude = marks.ContainsKey(nameof(station.Altitude))
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"altitude {station.Altitude / 1000m:0.###} m");

        return new StationSummary(position, altitude, [.. set.TaskData.Partfields
            .Select(p => (Partfield: p, Patterns: p.GuidanceGroups.SelectMany(g => g.Patterns).Where(g => ReferenceEquals(g.BaseStation?.Target, station)).ToList()))
            .Where(p => p.Patterns.Count > 0)
            .Select(p => new Named(
                ModelTree.Name(p.Partfield),
                p.Partfield,
                Joined(", ", [placed && fields?.DistanceTo(p.Partfield, station.Latitude, station.Longitude) is { } metres ? Away(metres) : null,
                    .. p.Patterns.Select(ModelTree.Name).Distinct()])))]);
    }

    // A distance as far as it is, e.g. "800 m away" or "14.8 km away", the unit picked after rounding, so that 999.6 m
    // is "1.0 km away"; "in the field" if it is inside it.
    private static string Away(double metres)
    {
        if (metres == 0)
        {
            return "in the field";
        }

        var kilometres = Math.Round(metres / 100) / 10;
        return Math.Round(metres) < 1000
            ? string.Create(CultureInfo.InvariantCulture, $"{Math.Max(1, Math.Round(metres)):0} m away")
            : kilometres < 100
                ? string.Create(CultureInfo.InvariantCulture, $"{kilometres:0.0} km away")
                : string.Create(CultureInfo.InvariantCulture, $"{metres / 1000:0} km away");
    }

    /// <summary>A coded comment at a glance: its scope, its values, its group and the tasks that use it.</summary>
    /// <param name="set">The set the comment is in.</param>
    /// <param name="comment">The coded comment.</param>
    public static CommentSummary Summary(TaskDataSet set, IsoCodedComment comment)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(comment);

        // A scope that cannot be read is held as none the schema names, so it has no name.
        var scope = Scope(comment.Scope);

        // An allocation is the comment's if it names the comment or one of its values; it may name only either.
        bool Uses(IsoCommentAllocation a) =>
            ReferenceEquals(a.CodedComment?.Target, comment) || ReferenceEquals(a.ListValue?.Target?.Parent, comment);
        string? Chosen(IsoCommentAllocation a) => Joined(", ", Name(a.ListValue)?.Text, Given(a.FreeText));

        return new CommentSummary(
            scope is null ? null : scope + " scope",
            [.. comment.ListValues.Select(ModelTree.Name)],
            Name(comment.Group),
            [.. set.TaskData.Tasks
                .Where(t => t.CommentAllocations.Any(Uses))
                .Select(t => (t, Joined("; ", [.. t.CommentAllocations.Where(Uses).Select(Chosen).OfType<string>().Distinct()])))]);
    }

    /// <summary>A group of coded comments at a glance: its comments, each with its scope.</summary>
    /// <param name="set">The set the group is in.</param>
    /// <param name="group">The group.</param>
    public static CommentGroupSummary Summary(TaskDataSet set, IsoCodedCommentGroup group)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(group);
        return new CommentGroupSummary(
            [.. set.TaskData.CodedComments.Where(c => ReferenceEquals(c.Group?.Target, group)).Select(c => new Named(ModelTree.Name(c), c, Scope(c.Scope)))]);
    }

    // A coded comment's scope as the schema names it; none for a value the schema does not name.
    private static string? Scope(IsoCodedCommentScope scope) => scope switch
    {
        IsoCodedCommentScope.Point => "Point",
        IsoCodedCommentScope.Global => "Global",
        IsoCodedCommentScope.Continuous => "Continuous",
        _ => null,
    };

    /// <summary>A colour legend at a glance: its ranges with their colours, its default colour and who uses it.</summary>
    /// <param name="set">The set the legend is in.</param>
    /// <param name="legend">The colour legend.</param>
    public static ColourLegendSummary Summary(TaskDataSet set, IsoColourLegend legend)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(legend);
        var (ranges, pieces, _, _) = Spread(legend);
        return new ColourLegendSummary(
            pieces,
            [.. ranges.Select(r => Colour(string.Create(CultureInfo.InvariantCulture, $"{r.Minimum} to {r.Maximum}"), r.Colour))],
            legend.DefaultColour is { } code ? Colour("Default", code) : null,
            [.. set.TaskData.ValuePresentations.Where(v => ReferenceEquals(v.ColourLegend?.Target, legend)).Select(v => new Named(Given(v.UnitDesignator) is { } unit ? ValueText.LitreAsL(unit) : ModelTree.Name(v), v))]);
    }

    /// <summary>A crop type at a glance: its varieties, its product group and the partfields growing it.</summary>
    /// <param name="set">The set the crop type is in.</param>
    /// <param name="crop">The crop type.</param>
    public static CropSummary Summary(TaskDataSet set, IsoCropType crop)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(crop);
        return new CropSummary(
            [.. crop.Varieties.Select(v => new CropVarietyLine(ModelTree.Name(v), Name(v.Product)))],
            Name(crop.ProductGroup),
            [.. set.TaskData.Partfields
                .Where(p => ReferenceEquals(p.CropType?.Target, crop))
                .Select(p => new Named(ModelTree.Name(p), p, Name(p.CropVariety) is { } variety ? "variety " + variety.Text : null))]);
    }

    /// <summary>A product group at a glance: the products and the crop types in it.</summary>
    /// <param name="set">The set the group is in.</param>
    /// <param name="group">The product group.</param>
    public static ProductGroupSummary Summary(TaskDataSet set, IsoProductGroup group)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(group);
        return new ProductGroupSummary(
            [.. set.TaskData.Products.Where(p => ReferenceEquals(p.ProductGroup?.Target, group)).Select(p => new Named(ModelTree.Name(p), p))],
            [.. set.TaskData.CropTypes.Where(c => ReferenceEquals(c.ProductGroup?.Target, group)).Select(c => new Named(ModelTree.Name(c), c))]);
    }

    /// <summary>An attached file at a glance: what the file is and whether the task controller keeps it.</summary>
    /// <param name="set">The set the file is attached to.</param>
    /// <param name="file">The attached file.</param>
    /// <param name="diagnostics">What loading reported, which says whether a link list could not be read.</param>
    public static AttachedFileSummary Summary(TaskDataSet set, IsoAttachedFile file, IEnumerable<Diagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(file);
        var stated = file.FileLength is { } length ? "stated as " + Counts.Of(length, "byte", "bytes") : null;
        SummaryLine holds;
        if (string.Equals(file.FileNameWithExtension, "LINKLIST.XML", StringComparison.OrdinalIgnoreCase))
        {
            // The set holds the link list apart from its other files, read; one it cannot read or open, e.g. a damaged
            // zip entry, it keeps unread.
            holds = set.LinkList is { } list
                ? new SummaryLine("Link list", list.Groups.Count == 0
                    ? "empty"
                    : Counts.Of(list.Groups.Count, "group", "groups") + ", " + Counts.Of(list.Groups.Sum(g => g.Links.Count), "link", "links"))
                : diagnostics?.Any(d => d.Descriptor == IsoXmlDiagnostics.LinkListUnreadable
                    || (d.Descriptor == IsoXmlDiagnostics.FileUnavailable
                        && string.Equals(Path.GetFileName(d.Location.FilePath), "LINKLIST.XML", StringComparison.OrdinalIgnoreCase))) == true
                    ? new SummaryLine("Link list", "could not be read")
                    : new SummaryLine("Not in the set", stated);
        }
        else
        {
            holds = set.Files.Find(file.FileNameWithExtension) is { } found
                ? new SummaryLine(found.Length is { } size ? Counts.Size(size) : "In the set", found.IsAvailable ? null : "could not be read")
                : new SummaryLine("Not in the set", stated);
        }

        var kept = file.Preserve switch
        {
            IsoAttachedFilePreserve.PreserveAndReturn => new SummaryLine("Kept by the task controller", "and sent back to the farm management software"),
            IsoAttachedFilePreserve.NotRequired => new SummaryLine("May be discarded", "the task controller need not keep it"),
            _ => null,
        };
        return new AttachedFileSummary(holds, kept);
    }

    /// <summary>A cultural practice at a glance: its operation techniques, each once, and the tasks that name it.</summary>
    /// <param name="set">The set the practice is in.</param>
    /// <param name="practice">The cultural practice.</param>
    public static PracticeSummary Summary(TaskDataSet set, IsoCulturalPractice practice)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(practice);
        return new PracticeSummary(
            "Operation techniques",
            [.. practice.OperationTechniqueReferences.Select(r => Name(r.OperationTechnique)).OfType<Named>().Distinct()],
            Naming(set, o => ReferenceEquals(o.CulturalPractice?.Target, practice), o => o.OperationTechnique, "with "));
    }

    /// <summary>An operation technique at a glance: the cultural practices it belongs to and the tasks that name it.</summary>
    /// <param name="set">The set the technique is in.</param>
    /// <param name="technique">The operation technique.</param>
    public static PracticeSummary Summary(TaskDataSet set, IsoOperationTechnique technique)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(technique);
        return new PracticeSummary(
            "Cultural practices",
            [.. set.TaskData.CulturalPractices
                .Where(c => c.OperationTechniqueReferences.Any(r => ReferenceEquals(r.OperationTechnique?.Target, technique)))
                .Select(c => new Named(ModelTree.Name(c), c))],
            Naming(set, o => ReferenceEquals(o.OperationTechnique?.Target, technique), o => o.CulturalPractice, "for "));
    }

    // The tasks with a practice and technique (OTP) that names the element, each with the other half they name, e.g.
    // "with Deep Drilling"; none where they name none.
    private static List<(IsoTask, string?)> Naming<T>(
        TaskDataSet set, Func<IsoOperationTechniquePractice, bool> names, Func<IsoOperationTechniquePractice, Ref<T>?> other, string lead)
        where T : IsoElement
    {
        var tasks = new List<(IsoTask, string?)>();
        foreach (var task in set.TaskData.Tasks)
        {
            var practices = task.OperationTechniquePractices.Where(names).ToList();
            if (practices.Count > 0)
            {
                var others = practices.Select(o => Name(other(o))?.Text).OfType<string>().Distinct().ToList();
                tasks.Add((task, others.Count == 0 ? null : lead + string.Join(", ", others)));
            }
        }

        return tasks;
    }

    // A colour legend's ranges along a bar, each as wide as the values it covers; a range's highest value covers up to
    // the next, so that ranges that follow on, e.g. 0 to 300 and 301 to 600, meet. A range whose highest value is below
    // its lowest has no width, at its lowest value. Of ranges that start together the wider comes first, so that the
    // narrower, drawn over it, still shows.
    private static LegendBar? Bar(Ref<IsoColourLegend>? reference)
    {
        if (Name(reference) is not { } name)
        {
            return null;
        }

        if (reference?.Target is not { Ranges.Count: > 0 } legend)
        {
            return new LegendBar(name, null, null, []);
        }

        var (_, pieces, lowest, highest) = Spread(legend);
        return new LegendBar(name, lowest.ToString(CultureInfo.InvariantCulture), highest.ToString(CultureInfo.InvariantCulture), pieces);
    }

    // A colour legend's ranges in the order of their lowest values and their pieces along a bar, with the lowest and the
    // highest value; no ranges, no pieces.
    private static (IReadOnlyList<IsoColourRange> Ranges, IReadOnlyList<LegendPiece> Pieces, long Lowest, long Highest) Spread(IsoColourLegend legend)
    {
        if (legend.Ranges.Count == 0)
        {
            return ([], [], 0, 0);
        }

        var ranges = legend.Ranges.OrderBy(r => r.Minimum).ThenByDescending(r => r.Maximum).ToList();
        long lowest = ranges[0].Minimum;
        long highest = ranges.Max(r => Math.Max(r.Maximum, r.Minimum));
        double span = highest + 1 - lowest;
        var pieces = ranges.Select(r => new LegendPiece(
            (r.Minimum - lowest) / span,
            (Math.Max(r.Maximum, r.Minimum - 1L) + 1 - lowest) / span,
            TerminalColours.Of(r.Colour),
            string.Create(CultureInfo.InvariantCulture, $"{r.Minimum} to {r.Maximum}: colour {r.Colour}"))).ToList();
        return (ranges, pieces, lowest, highest);
    }

    // A colour code with what it stands for, in its colour from the app's own table; a proprietary code is said to be one.
    private static ColourLine Colour(string text, int code) => TerminalColours.Of(code) is { } css
        ? new ColourLine(text, string.Create(CultureInfo.InvariantCulture, $"colour {code}"), css)
        : new ColourLine(text, string.Create(CultureInfo.InvariantCulture, $"colour {code}, proprietary"), null);

    // Whether process data, or the process data within them, are shown with the value presentation.
    private static bool Presents(IEnumerable<IsoProcessDataVariable> values, IsoValuePresentation presentation) =>
        values.Any(v => ReferenceEquals(v.ValuePresentation?.Target, presentation) || Presents(v.ProcessDataVariables, presentation));

    // Street and PO box first; below, postal code with city, state and country. Without the first, the second leads. A
    // PO box that says so, e.g. "PO Box 12", is shown as written; else it is said to be one, e.g. "PO box 12A".
    private static SummaryLine? Address(string? street, string? box, string? postalCode, string? city, string? state, string? country)
    {
        var first = Joined(", ", Given(street), Given(box) is { } number ? (SaysBox(number) ? number : $"PO box {number}") : null);
        var town = Given(city) is { } name ? (Given(postalCode) is { } code ? $"{code} {name}" : name) : Given(postalCode);
        var second = Joined(", ", town, Given(state), Given(country));
        return first is not null ? new SummaryLine(first, second) : second is not null ? new SummaryLine(second, null) : null;
    }

    private static bool SaysBox(string text) =>
        text.Contains("box", StringComparison.OrdinalIgnoreCase)
        || text.Contains("postfach", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("P.O", StringComparison.OrdinalIgnoreCase);

    private static PartfieldList Partfields(TaskDataSet set, IReadOnlyList<IsoPartfield> partfields, ValueMarks marks, FieldMap? map, int shown) => new(
        Together(set, partfields, marks, map),
        [.. partfields.Take(shown).Select(p => new Named(
            ModelTree.Name(p),
            ModelTree.Shows(p) ? p : null,
            AreaOf(p, marks, map) is { } area ? Hectares(area) : null))],
        partfields);

    // The area of partfields together, each as its own summary gives it; a field (PFD.I) is counted by its partfields,
    // not twice, when all of them that the set holds are among them. Null if none has an area.
    private static AreaLine? Together(TaskDataSet set, IReadOnlyList<IsoPartfield> partfields, ValueMarks marks, FieldMap? map)
    {
        var listed = partfields.ToHashSet(ReferenceEqualityComparer.Instance);
        var wholes = set.TaskData.Partfields
            .Where(p => p.Field?.Target is { } whole && !ReferenceEquals(whole, p))
            .GroupBy(p => p.Field!.Target!, ReferenceEqualityComparer.Instance)
            .Where(g => listed.Contains(g.Key) && g.All(listed.Contains))
            .Select(g => g.Key)
            .ToHashSet(ReferenceEqualityComparer.Instance);
        var counted = partfields.Where(p => !wholes.Contains(p)).ToList();
        var areas = counted.Select(p => AreaOf(p, marks, map)).OfType<double>().ToList();
        return areas.Count == 0 ? null : new AreaLine(
            Hectares(areas.Sum()),
            areas.Count < counted.Count ? string.Create(CultureInfo.InvariantCulture, $"area of {areas.Count} of {counted.Count}") : null);
    }

    // As a partfield's summary takes it: the stated area, unless 0 or marked, else its boundary's.
    private static double? AreaOf(IsoPartfield partfield, ValueMarks marks, FieldMap? map) =>
        marks.Of(partfield, nameof(partfield.Area)) is null && partfield.Area > 0 ? partfield.Area : map?.AreaOf(partfield);

    // The software the origin points at, by name; the kind when it is not stated.
    private static (SetOrigin Origin, SummaryLine Writer) Writer(IsoTaskData root)
    {
        var office = Software(root.ManagementSoftwareManufacturer, root.ManagementSoftwareVersion);
        var machine = Software(root.TaskControllerManufacturer, root.TaskControllerVersion);
        var language = string.IsNullOrWhiteSpace(root.Language) ? null : $"language {root.Language}";
        return root.DataTransferOrigin switch
        {
            IsoDataTransferOrigin.Fmis => (SetOrigin.Office, new SummaryLine(
                office ?? "Farm management software",
                Joined("; ", "written in the office", office is null ? "name not stated" : null, machine is null ? null : $"task controller {machine}", language))),
            IsoDataTransferOrigin.Mics => (SetOrigin.Machine, new SummaryLine(
                machine ?? "Task controller",
                Joined("; ", "written on the machine", office is null ? null : $"farm software {office}", language))),
            var other => (SetOrigin.Undefined, new SummaryLine(
                "Origin not known",
                Joined(
                    "; ",
                    $"origin {((int)other).ToString(CultureInfo.InvariantCulture)} (not defined by the standard)",
                    office is null ? null : $"farm software {office}",
                    machine is null ? null : $"task controller {machine}",
                    language))),
        };
    }

    private static string? Software(string? manufacturer, string? version) =>
        string.Join(" ", new[] { manufacturer, version }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } text ? text : null;

    // The tasks by status, in the standard's order, the first naming them; below, the days of their effective times,
    // only from the first while a task is running.
    private static SummaryLine Work(TaskDataSet set, ValueMarks marks)
    {
        var tasks = set.TaskData.Tasks;
        if (tasks.Count == 0)
        {
            return new SummaryLine("No tasks", null);
        }

        var statuses = tasks.GroupBy(t => marks.Of(t, nameof(t.Status)) is null ? (int)t.Status : -1)
            .OrderBy(g => g.Key < 0 ? 2 : Enum.IsDefined((IsoTaskStatus)g.Key) ? 0 : 1).ThenBy(g => g.Key).ToList();
        var line = string.Join(", ", statuses.Select((g, i) =>
            (i == 0 ? Counts.Of(g.Count(), "task", "tasks") : g.Count().ToString(CultureInfo.InvariantCulture))
            + " " + StatusWords(g.Key)));
        var assumed = AssumedOffset(set);
        var periods = tasks.SelectMany(t => t.Times).Where(t => t.Type == IsoTimeType.Effective && t.Start != default).ToList();
        if (periods.Count == 0)
        {
            return new SummaryLine(line, null);
        }

        var start = periods.MinBy(t => Instant(t.Start, assumed))!.Start;
        if (tasks.Any(t => t.Status == IsoTaskStatus.Running))
        {
            return new SummaryLine(line, $"from {Day(start)}");
        }

        // A period ends at its stop, else after its stated duration, else where it starts.
        var end = periods.Select(t => t.Stop ?? (t.Duration is { } duration ? new IsoDateTime(t.Start.Value + duration, t.Start.Offset) : t.Start))
            .MaxBy(t => Instant(t, assumed));
        // As written, each in its own offset: a last day that reads before the first is not shown.
        return new SummaryLine(line, end.Value.Date > start.Value.Date ? $"{Day(start)} – {Day(end)}" : Day(start));
    }

    // A status as the line says it: by name, else as the value with what is wrong with it.
    private static string StatusWords(int status) => status switch
    {
        < 0 => "with status missing or unreadable",
        _ when Enum.IsDefined((IsoTaskStatus)status) => ((IsoTaskStatus)status).ToString().ToLowerInvariant(),
        _ => $"with status {ModelTree.EnumText((IsoTaskStatus)status)}",
    };

    private static readonly (string Code, string One, string Many)[] Main =
    [
        ("DVC", "device", "devices"), ("PDT", "product", "products"), ("WKR", "worker", "workers"),
    ];

    // The kinds the other rows do not name, in the order of the set's counts.
    private static readonly (string Code, string One, string Many)[] Others =
    [
        ("AFE", "attached file", "attached files"), ("BSN", "base station", "base stations"),
        ("CCG", "coded comment group", "coded comment groups"), ("CCT", "coded comment", "coded comments"),
        ("CLD", "colour legend", "colour legends"), ("CPC", "cultural practice", "cultural practices"),
        ("CTP", "crop type", "crop types"), ("OTQ", "operation technique", "operation techniques"),
        ("PGP", "product group", "product groups"), ("TCC", "task controller capability", "task controller capabilities"),
        ("VPN", "value presentation", "value presentations"),
    ];

    private static IEnumerable<string?> Kinds(Dictionary<string, int> counts, (string Code, string One, string Many)[] kinds) =>
        kinds.Select(k => Kind(counts.GetValueOrDefault(k.Code), k.One, k.Many));

    private static string? Kind(int count, string one, string many) => count > 0 ? Counts.Of(count, one, many) : null;

    // The parts stated, after one another; null if none is.
    private static string? Listed(params IEnumerable<string?> parts) => Joined(", ", parts);

    private static string? Joined(string separator, params IEnumerable<string?> parts) =>
        string.Join(separator, parts.OfType<string>()) is { Length: > 0 } text ? text : null;

    /// <summary>Tasks, each with its status and the day its work began, e.g. "running, 16 Mar 2027".</summary>
    /// <param name="set">The set.</param>
    /// <param name="tasks">The cards of the tasks, as <see cref="Cards"/> gives them.</param>
    public static IReadOnlyList<(TaskCard Card, string Note)> Noted(TaskDataSet set, IEnumerable<TaskCard> tasks)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(tasks);
        var assumed = AssumedOffset(set);
        return [.. tasks.Select(card => (card, TaskNote(card, assumed)))];
    }

    // The status, and the day the work began when the task says.
    private static string TaskNote(TaskCard card, TimeSpan assumed)
    {
        var status = card.Status.ToLowerInvariant();
        var started = card.Task.Times.Where(t => t.Type == IsoTimeType.Effective && t.Start != default).MinBy(t => Instant(t.Start, assumed));
        return started is null ? status : $"{status}, {Day(started.Start)}";
    }

    /// <summary>The stated area of a partfield and the area of its boundary, as <see cref="FieldRow"/> gives them.</summary>
    /// <param name="partfield">The partfield.</param>
    /// <param name="diagnostics">The diagnostics shown for the set.</param>
    /// <param name="map">The partfields as read for the map.</param>
    public static (string Stated, string? Boundary) Areas(IsoPartfield partfield, IEnumerable<Diagnostic>? diagnostics, FieldMap map)
    {
        ArgumentNullException.ThrowIfNull(partfield);
        var marks = ValueMarks.From(diagnostics);
        return (StatedArea(partfield, marks), BoundaryArea(partfield, marks, map));
    }

    private static string StatedArea(IsoPartfield partfield, ValueMarks marks) =>
        marks.Of(partfield, nameof(partfield.Area)) is { } mark ? ValueMarks.Describe(mark) : Area(partfield.Area);

    // A stated area that is missing or cannot be read is not compared.
    private static string? BoundaryArea(IsoPartfield partfield, ValueMarks marks, FieldMap? map) =>
        map?.AreaOf(partfield) is { } computed
            ? AreaText.Of(computed, marks.Of(partfield, nameof(partfield.Area)) is null ? partfield.Area : null)
            : map?.CouldNotRead(partfield) == true ? "cannot be read (see the map)" : null;

    /// <summary>
    /// A stated area as hectares. The schema gives no unit; the implementations we know state square metres, so the
    /// page says that it reads them so.
    /// </summary>
    public static string Area(uint squareMetres) =>
        squareMetres == 0
            // The standard gives 0 no special meaning; some writers state it when the area is not known.
            ? "0 ha (stated; may mean not known)"
            : string.Create(CultureInfo.InvariantCulture, $"{squareMetres / 10_000.0:0.####} ha");

    private static TaskCard Card(IsoTask task, TimeSpan assumed, ValueMarks marks, IDdiDictionary? names)
    {
        var field = task.Partfield?.Target is { } partfield
            ? new Named(
                ModelTree.Name(partfield),
                partfield,
                marks.Of(partfield, nameof(partfield.Area)) is { } area
                    ? $"area {ValueMarks.Describe(area)}"
                    : Area(partfield.Area))
            : Name(task.Partfield);

        // A start that is missing or cannot be read holds the default (year 1), which would always come first.
        var times = task.Times.Where(t => t.Start != default).ToList();

        var workers = new List<Named>();
        if (Name(task.ResponsibleWorker) is { } responsible)
        {
            workers.Add(responsible with { Note = "responsible" });
        }

        // A worker or device may be allocated several times, e.g. once per working period: list each once.
        var workerKeys = new HashSet<object>();
        if (Key(task.ResponsibleWorker) is { } responsibleKey)
        {
            workerKeys.Add(responsibleKey);
        }

        foreach (var allocation in task.WorkerAllocations)
        {
            if (Name(allocation.Worker) is { } worker && Key(allocation.Worker) is { } key && workerKeys.Add(key))
            {
                workers.Add(worker);
            }
        }

        var devices = new List<Named>();
        var deviceKeys = new List<object>();
        foreach (var allocation in task.DeviceAllocations)
        {
            var key = Key(allocation.Device) ?? allocation.ClientName;
            if (!deviceKeys.Contains(key))
            {
                deviceKeys.Add(key);
                devices.Add(Name(allocation.Device) ?? new Named($"Device with client NAME {allocation.ClientName}"));
            }
        }

        // A connection joins two allocated devices; one that names a device the task does not allocate is left out.
        var links = new List<DeviceLink>();
        foreach (var connection in task.Connections)
        {
            var first = Position(connection.FirstDevice);
            var second = Position(connection.SecondDevice);
            if (first >= 0 && second >= 0 && first != second
                && !links.Exists(l => (l.First, l.Second) == (first, second) || (l.First, l.Second) == (second, first)))
            {
                links.Add(new DeviceLink(first, second));
            }
        }

        // Several allocations of one product are usual, e.g. a filling and an emptying: each is listed with its mode.
        // A connection names a device; an allocation may state only its client NAME.
        int Position(Ref<IsoDevice>? device) =>
            Key(device) is not { } key ? -1
            : deviceKeys.IndexOf(key) is var at and >= 0 ? at
            : device?.Target is { } target ? deviceKeys.IndexOf(target.ClientName)
            : -1;

        var products = new List<ProductUse>();
        foreach (var allocation in task.ProductAllocations)
        {
            if (Name(allocation.Product) is not { } product)
            {
                continue;
            }

            ProductAmount? amount = null;
            DdiLabel? label = null;
            if (allocation.QuantityDdi is { } ddi && allocation.QuantityValue is { } quantity)
            {
                var scale = ValueScale.Of(allocation.ValuePresentation?.Target, ddi, names);
                amount = new ProductAmount(scale.Number(quantity), scale.Unit, scale.Source == ValueSource.Dictionary);
                label = ValueText.Label(ddi, names);
            }

            var mode = allocation.TransferMode is { } transfer ? ModelTree.EnumText(transfer).ToLowerInvariant() : null;
            products.Add(new ProductUse(product, amount, mode, label));
        }

        var planned = Planned(times, assumed);
        var started = times.Where(t => t.Type == IsoTimeType.Effective).MinBy(t => Instant(t.Start, assumed));
        var zones = Zones(task, names);
        return new TaskCard(
            task,
            ModelTree.Name(task),
            task.Id?.ToString(),
            ModelTree.EnumText(task.Status),
            field,
            task.Farm?.Target is { } farm ? Name(task.Farm)! with { Note = Place(farm.PostalCode, farm.City, farm.Country) } : Name(task.Farm),
            task.Customer?.Target is { } customer
                ? Name(task.Customer)! with { Note = Place(customer.PostalCode, customer.City, customer.Country) }
                : Name(task.Customer),
            task.Customer?.Target is { } reached ? Contact(reached) : null,
            planned is null ? null : Format(planned.Start),
            planned is null ? null : Instant(planned.Start, assumed),
            Worked(times, assumed),
            // A worked period left out makes the sum too short: how long is then not known.
            task.Times.Any(t => t.Start == default && t.Type == IsoTimeType.Effective) ? null : WorkedFor(times, assumed),
            started is null ? null : Format(started.Start),
            started is null ? null : Instant(started.Start, assumed),
            [.. zones.Select(z => $"{z.Zone}: {z.Value}")],
            products,
            workers,
            devices,
            links,
            task.Grids.Count,
            task.TimeLogs.Count,
            task.Times.Count - times.Count,
            zones,
            Progress(task.Status, planned, times, assumed));
    }

    // The status as a line of steps, each with the time the task reached it, if its times say so.
    private static TaskProgress? Progress(IsoTaskStatus status, IsoTime? planned, List<IsoTime> times, TimeSpan assumed)
    {
        var periods = times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        var plannedAt = planned is null ? null : Format(planned.Start);
        var started = periods.Count == 0 ? null : Format(periods.MinBy(t => Instant(t.Start, assumed))!.Start);
        // The end, or for a paused task when it paused, only if every period states its stop, as for the worked period.
        var ended = periods.Count > 0 && periods.All(p => p.Stop is not null)
            ? Format(periods.Select(p => p.Stop!.Value).MaxBy(t => Instant(t, assumed)))
            : null;
        return status switch
        {
            IsoTaskStatus.Planned => new(
                [new("Planned", StepState.Current, plannedAt), new("Running", StepState.Ahead, null), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Running => new(
                [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Current, started), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Paused => new(
                [new("Planned", StepState.Done, plannedAt), new("Paused", StepState.Paused, ended), new("Completed", StepState.Ahead, null)], null),
            IsoTaskStatus.Completed => new(
                [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Done, started), new("Completed", StepState.Current, ended)], null),
            // Running only if it was worked on.
            IsoTaskStatus.Canceled => new(
                periods.Count > 0
                    ? [new("Planned", StepState.Done, plannedAt), new("Running", StepState.Done, started), new("Canceled", StepState.Canceled, null)]
                    : [new("Planned", StepState.Done, plannedAt), new("Canceled", StepState.Canceled, null)],
                null),
            IsoTaskStatus.Template => new([], "A template for creating new tasks"),
            _ => null,
        };
    }

    // Each value a treatment zone sets: the default zone first, then the others by code.
    private static List<ZoneRate> Zones(IsoTask task, IDdiDictionary? names)
    {
        // The zones a type 2 grid takes as its template: they say what each cell holds, the cells hold the values. A
        // template value of 0, which implementations read alike, is neither shown nor measured; implementations differ
        // on other values, so those are shown as they are. A zone the task also applies as its default, where the
        // position is lost or out of the field, applies its 0 there, so it is shown.
        var perCell = task.Grids.Where(g => g.Type == IsoGridType.Type2 && g.TreatmentZoneCode is not null)
            .Select(g => g.TreatmentZoneCode!.Value).ToHashSet();
        perCell.ExceptWith(new[] { task.DefaultTreatmentZoneCode, task.PositionLostTreatmentZoneCode, task.OutOfFieldTreatmentZoneCode }
            .OfType<byte>());
        bool PerCell(IsoTreatmentZone zone, IsoProcessDataVariable variable) => variable.Value == 0 && perCell.Contains(zone.Code);

        // The largest value of each DDI, which the bars of that DDI are measured against.
        var largest = new Dictionary<ushort, (long Most, int Count)>();
        foreach (var variable in task.TreatmentZones.SelectMany(z => z.ProcessDataVariables.Where(v => !PerCell(z, v))))
        {
            var (most, count) = largest.GetValueOrDefault(variable.Ddi.Value);
            largest[variable.Ddi.Value] = (Math.Max(most, variable.Value), count + 1);
        }

        var rates = new List<ZoneRate>();
        foreach (var zone in task.TreatmentZones.OrderBy(z => z.Code != task.DefaultTreatmentZoneCode).ThenBy(z => z.Code))
        {
            // What the task uses the zone for (TSK.H, TSK.I, TSK.J), if anything.
            var uses = new List<string>(3);
            if (zone.Code == task.DefaultTreatmentZoneCode)
            {
                uses.Add("default");
            }

            if (zone.Code == task.PositionLostTreatmentZoneCode)
            {
                uses.Add("position lost");
            }

            if (zone.Code == task.OutOfFieldTreatmentZoneCode)
            {
                uses.Add("out of field");
            }

            var label = string.Create(CultureInfo.InvariantCulture, $"Zone {zone.Code}")
                + (string.IsNullOrWhiteSpace(zone.Designator) ? "" : $" {zone.Designator}")
                + (uses.Count == 0 ? "" : $" ({string.Join(", ", uses)})");
            foreach (var variable in zone.ProcessDataVariables)
            {
                var product = Name(variable.Product) is { } p ? $"{p.Text}, " : "";
                if (PerCell(zone, variable))
                {
                    rates.Add(new ZoneRate(zone.Code, label, $"{product}{ValueText.Ddi(variable.Ddi, names)}, one value per cell of the grid", null));
                    continue;
                }

                var (most, count) = largest[variable.Ddi.Value];
                rates.Add(new ZoneRate(
                    zone.Code,
                    label,
                    $"{product}{ValueText.Quantity(variable, variable.Value, names)}",
                    count < 2 ? null : variable.Value > 0 && most > 0 ? variable.Value / (double)most : 0));
            }
        }

        return rates;
    }

    private static IsoTime? Planned(List<IsoTime> times, TimeSpan assumed) =>
        times.Where(t => t.Type == IsoTimeType.Planned).MinBy(t => Instant(t.Start, assumed));

    // The effective times: from the first start to the last stop, if every period states its stop. Otherwise the
    // stated durations: the standard does not say that start plus duration is the stop (a duration may leave out
    // pauses), so no end is computed from them. What repeats is said once: the date of a period within a day, and an
    // offset both ends share.
    private static WorkedSpan? Worked(List<IsoTime> times, TimeSpan assumed)
    {
        var periods = times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        if (periods.Count == 0)
        {
            return null;
        }

        var first = periods.MinBy(t => Instant(t.Start, assumed))!.Start;
        string when;
        var after = "";
        string? offset;
        WorkedTimeline? timeline = null;
        if (periods.All(p => p.Stop is not null))
        {
            var last = periods.Select(p => p.Stop!.Value).MaxBy(t => Instant(t, assumed));
            if (first.Offset == last.Offset)
            {
                offset = Short(first.Offset);
                when = Range(first, last);
                // Every time in the one offset, so that the times on the timeline read as the chip says.
                timeline = periods.Count > 1 && periods.All(p => p.Start.Offset == first.Offset && p.Stop!.Value.Offset == first.Offset)
                    ? Timeline(periods, first, last, assumed)
                    : null;
            }
            else
            {
                offset = null;
                when = $"{Stated(first)} – {Stated(last)}";
            }
        }
        else
        {
            offset = Short(first.Offset);
            when = $"from {Moment(first)}";
            after = periods.All(p => p.Duration is not null)
                ? Sum(periods.Select(p => p.Duration!.Value)) is { } total ? $", stated duration {Duration(total)}" : ""
                : ", not every period states its stop or duration";
        }

        // The timeline shows the periods; without it, the text says how many.
        if (timeline is null && periods.Count > 1)
        {
            after += string.Create(CultureInfo.InvariantCulture, $", in {periods.Count} periods");
        }

        // The chip follows the times it qualifies: with words after them, the offset is written in the text instead.
        return after.Length == 0 || offset is null
            ? new WorkedSpan(when + after, offset, timeline, periods.Count)
            : new WorkedSpan($"{when} {offset}{after}", null, timeline, periods.Count);
    }

    // Stated durations added up; null for a sum beyond any real time, which a file can state (TIM.C up to 136 years).
    private static TimeSpan? Sum(IEnumerable<TimeSpan> durations)
    {
        try
        {
            return durations.Aggregate(TimeSpan.Zero, (sum, d) => sum + d);
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    // The periods along the span, each with its times; null if a stop is before its start or the span has no length.
    private static WorkedTimeline? Timeline(List<IsoTime> periods, IsoDateTime first, IsoDateTime last, TimeSpan assumed)
    {
        var start = Instant(first, assumed);
        var length = (double)(Instant(last, assumed) - start);
        if (length <= 0 || periods.Any(p => Instant(p.Stop!.Value, assumed) < Instant(p.Start, assumed)))
        {
            return null;
        }

        var oneDay = first.Value.Date == last.Value.Date;
        var pieces = periods
            .OrderBy(p => Instant(p.Start, assumed))
            .Select(p => new WorkedPiece(
                (Instant(p.Start, assumed) - start) / length,
                (Instant(p.Stop!.Value, assumed) - start) / length,
                oneDay ? $"{Clock(p.Start)}–{Clock(p.Stop!.Value)}" : Range(p.Start, p.Stop!.Value)))
            .ToList();
        var dates = oneDay ? Day(first) : $"{Day(first)} – {Day(last)}";
        return new WorkedTimeline(dates, Clock(first), Clock(last), pieces);
    }

    // A period without offsets, the date once if it is within a day, e.g. "16 Mar 2027, 09:00–09:21".
    private static string Range(IsoDateTime from, IsoDateTime to) =>
        from.Value.Date == to.Value.Date ? $"{Moment(from)}–{Clock(to)}" : $"{Moment(from)} – {Moment(to)}";

    private static string Day(IsoDateTime time) => time.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static string Clock(IsoDateTime time) => time.Value.ToString("HH:mm", CultureInfo.InvariantCulture);

    // The summary's date has the month as a word, so that it stands apart from the time and reads the same whatever
    // order of day and month the reader is used to, e.g. "16 Mar 2027, 09:00".
    private static string Moment(IsoDateTime time) => $"{Day(time)}, {Clock(time)}";

    private static string Stated(IsoDateTime time) => Short(time.Offset) is { } offset ? $"{Moment(time)} {offset}" : Moment(time);

    // An offset as short as it reads, e.g. "UTC", "UTC+1", "UTC+5:30", "UTC-3".
    internal static string? Short(TimeSpan? offset) => offset switch
    {
        null => null,
        { } o when o == TimeSpan.Zero => "UTC",
        { } o => "UTC" + (o < TimeSpan.Zero ? "-" : "+") + ((int)Math.Abs(o.TotalHours)).ToString(CultureInfo.InvariantCulture)
            + (o.Minutes == 0 ? "" : ":" + Math.Abs(o.Minutes).ToString("00", CultureInfo.InvariantCulture)),
    };

    private static TimeSpan? WorkedFor(List<IsoTime> times, TimeSpan assumed)
    {
        var periods = times.Where(t => t.Type == IsoTimeType.Effective).ToList();
        if (periods.Count == 0)
        {
            return null;
        }

        if (periods.All(p => p.Stop is not null))
        {
            var lengths = periods.Select(p => Instant(p.Stop!.Value, assumed) - Instant(p.Start, assumed)).ToList();
            // A stop before its start says nothing about how long; nor do lengths that add up beyond any real time.
            if (lengths.Any(l => l < 0))
            {
                return null;
            }

            try
            {
                return TimeSpan.FromTicks(lengths.Sum());
            }
            catch (OverflowException)
            {
                return null;
            }
        }

        return periods.All(p => p.Duration is not null)
            ? Sum(periods.Select(p => p.Duration!.Value))
            : null;
    }

    /// <summary>
    /// The devices of a task as trees that its connections join: each group from the device the task lists first, the
    /// devices connected to one below it, in the order the task lists them. A device without connections is a tree of
    /// its own.
    /// </summary>
    /// <remarks>
    /// A connection joins two devices without saying which pulls the other, so the order the task lists them decides
    /// which stands on top. A connection that closes a circle is left out, as a tree shows each device once.
    /// </remarks>
    public static IReadOnlyList<DeviceNode> Hitches(TaskCard task)
    {
        var neighbours = new List<int>[task.Devices.Count];
        for (var i = 0; i < neighbours.Length; i++)
        {
            neighbours[i] = [];
        }

        foreach (var link in task.Links)
        {
            neighbours[link.First].Add(link.Second);
            neighbours[link.Second].Add(link.First);
        }

        // Breadth first, so that a device hangs under the nearest device it is connected to.
        var children = new List<int>[task.Devices.Count];
        var seen = new bool[task.Devices.Count];
        var roots = new List<int>();
        for (var root = 0; root < task.Devices.Count; root++)
        {
            if (seen[root])
            {
                continue;
            }

            roots.Add(root);
            seen[root] = true;
            var queue = new Queue<int>([root]);
            while (queue.TryDequeue(out var device))
            {
                children[device] = [];
                foreach (var other in neighbours[device].Distinct().Order())
                {
                    if (!seen[other])
                    {
                        seen[other] = true;
                        children[device].Add(other);
                        queue.Enqueue(other);
                    }
                }
            }
        }

        DeviceNode Node(int device) => new(device, children[device].Select(Node).ToList());
        return roots.Select(Node).ToList();
    }

    /// <summary>A length of time as short as it reads at a glance: "45 s", "21 min" or "1 h 05 min", to the minute.</summary>
    public static string Glance(TimeSpan duration) =>
        duration < TimeSpan.FromMinutes(1)
            ? string.Create(CultureInfo.InvariantCulture, $"{(long)duration.TotalSeconds} s")
            : Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero) is var minutes && minutes < 60
                ? string.Create(CultureInfo.InvariantCulture, $"{minutes} min")
                : string.Create(CultureInfo.InvariantCulture, $"{(long)(minutes / 60)} h {minutes % 60:00} min");

    private static string Duration(TimeSpan duration) =>
        duration.Seconds == 0
            ? string.Create(CultureInfo.InvariantCulture, $"{(long)duration.TotalHours} h {duration.Minutes:00} min")
            : string.Create(CultureInfo.InvariantCulture, $"{(long)duration.TotalHours} h {duration.Minutes:00} min {duration.Seconds:00} s");

    // For ordering, times without an offset are read with the offset the set's times state most often (on a tie, the
    // one stated first): one export usually comes from one writer and one clock. Without any stated offset the choice
    // does not matter, as all times are then compared as written. A missing or unreadable time states no offset, as it
    // holds the default.
    private static TimeSpan AssumedOffset(TaskDataSet set) =>
        set.TaskData.Tasks
            .SelectMany(t => t.Times)
            .SelectMany(t => new[] { t.Start.Offset, t.Stop?.Offset })
            .OfType<TimeSpan>()
            .GroupBy(o => o)
            .MaxBy(g => g.Count())?.Key ?? TimeSpan.Zero;

    // The point in time as ticks in UTC, ordered as ToDateTimeOffset(assumed) would be. Plain arithmetic, because
    // ToDateTimeOffset throws for a time before year 1 in UTC, which a file can state, e.g. 0001-01-01T00:30.
    private static long Instant(IsoDateTime time, TimeSpan assumed) => time.Value.Ticks - (time.Offset ?? assumed).Ticks;

    // As written, with the offset the file states, if any.
    internal static string Format(IsoDateTime time)
    {
        var text = time.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        return time.Offset switch
        {
            null => text,
            { } offset when offset == TimeSpan.Zero => text + " UTC",
            { } offset => text + " UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
        };
    }

    // What identifies a referenced element: the element, or for an unresolved reference its ID.
    private static object? Key<T>(Ref<T>? reference)
        where T : IsoElement =>
        reference is null ? null : (object?)reference.Target ?? reference.Id?.ToString();

    // Where a farm or customer is: the postal code and city, else the country; null if the file states neither.
    private static string? Place(string? postalCode, string? city, string? country) =>
        Given(city) is { } town ? (Given(postalCode) is { } code ? $"{code} {town}" : town) : Given(country);

    private static CustomerContact? Contact(IsoCustomer customer) =>
        Given(customer.Phone) is null && Given(customer.Mobile) is null && Given(customer.EMail) is null
            ? null
            : new CustomerContact(Given(customer.Phone), Given(customer.Mobile), Given(customer.EMail));

    private static string? Given(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Named? Name<T>(Ref<T>? reference)
        where T : IsoElement =>
        reference switch
        {
            null => null,
            { Target: { } target } => new Named(ModelTree.Name(target), ModelTree.Shows(target) ? target : null),
            _ => new Named($"{reference} (not found)"),
        };
}
