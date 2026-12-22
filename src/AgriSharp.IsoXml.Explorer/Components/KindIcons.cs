namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>
/// The icon of each kind of element the page shows, by its code, as the navigator and the details show it; a device
/// element has its device's. The smaller lists have the boxes of the set's "Also holds", unless a kind has its own.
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
        "WKR" => "workers",
        "CTP" => "crop",
        "PGP" => "group",
        "VPN" => "ruler",
        "CLD" => "palette",
        "AFE" => "file",
        "BSN" => "station",
        "TCC" => "monitor",
        "CCT" => "comment",
        "CCG" => "comments",
        _ => "holds",
    };
}
