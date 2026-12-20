namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>
/// The icon of each kind of main element, by its code, as the navigator and the details show it; a device element has
/// its device's.
/// </summary>
public static class KindIcons
{
    public static string Of(string code) => code switch
    {
        "PFD" => "partfields",
        "TSK" => "tasks",
        "DVC" or "DET" => "devices",
        "PDT" => "products",
        "FRM" => "farms",
        "CTR" => "customers",
        _ => "workers",
    };
}
