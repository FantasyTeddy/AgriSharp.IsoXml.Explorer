using Microsoft.JSInterop;

namespace AgriSharp.IsoXml.Explorer.Services;

/// <summary>
/// Whether the workspace's single-key shortcuts work. Kept by js/shortcuts.js, which also listens for them.
/// </summary>
public sealed class ShortcutChoice(IJSRuntime js) : StoredSwitch(js, "./js/shortcuts.js");
