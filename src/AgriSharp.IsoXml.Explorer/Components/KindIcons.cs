namespace AgriSharp.IsoXml.Explorer.Components;

/// <summary>The icon of each kind of main element, by its code, as the navigator and the details show it.</summary>
public static class KindIcons
{
    public static string Of(string code) => code switch
    {
        "PFD" => "partfields",
        "TSK" => "tasks",
        "DVC" => "devices",
        "PDT" => "products",
        "FRM" => "farms",
        "CTR" => "customers",
        _ => "workers",
    };
}
