using OasysGH;
using System;

internal sealed class PluginInfo
{
    private static readonly Lazy<OasysPluginInfo> lazy = new Lazy<OasysPluginInfo>(() => new OasysPluginInfo(
        "Pitta",
        "YourPrefix",
        "1.0.0.0",
        false,
        "luis@pitterlein.de"
    ));

    public static OasysPluginInfo Instance { get { return lazy.Value; } }
}