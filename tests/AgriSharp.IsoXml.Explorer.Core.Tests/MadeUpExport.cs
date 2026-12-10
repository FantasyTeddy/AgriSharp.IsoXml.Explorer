namespace AgriSharp.IsoXml.Explorer.TestData;

/// <summary>
/// A DDI export in the layout of the isobus.net export, with entries made up for tests: their names, units and
/// resolutions are not those of the data dictionary. It names the DDIs of the example (1, 0074 and 00A1), and one more
/// whose resolution cannot be read, so that loading reports a warning.
/// </summary>
internal static class MadeUpExport
{
    public const string Text =
        """
        Snap-shot of a made-up data base
        Version: 2099010101
        Made up for tests in the layout of the isobus.net export; no entry is real.


        DD Entity: 1 Made-up Rate
        Definition: An entry made up for tests.
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: mu - Made-up unit
        Resolution: 0,01
        SAE SPN:
        CANBus Range: 0 - 2147483647
        Display Range:
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: Test
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 116 Made-up Area
        Definition: An entry made up for tests.
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: ma - Made-up area unit
        Resolution: 1
        SAE SPN:
        CANBus Range: 0 - 2147483647
        Display Range:
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: Test
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 161 Made-up States
        Definition: An entry made up for tests.
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: n.a. -
        Resolution: 1
        SAE SPN:
        CANBus Range: 0x00000000 - 0xFFFFFFFF
        Display Range:
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: Test
        Status Date:
        Status Comments:
        Attachments:
        none



        DD Entity: 162 Made-up Unreadable
        Definition: An entry made up for tests.
        Comment:
        Typically used by Device Classes:
        Not Assigned
        Unit: mu - Made-up unit
        Resolution: abc
        SAE SPN:
        CANBus Range: 0 - 1
        Display Range:
        Submit by: Test
        Submit Date:
        Submit Company: 0 - Test
        Revision Number: 1
        Current Status: Test
        Status Date:
        Status Comments:
        Attachments:
        none
        """;
}
