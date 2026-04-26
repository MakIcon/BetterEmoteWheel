using BetterEmoteWheel.Runtime;
using HarmonyLib;
using UnityEngine;

namespace BetterEmoteWheel;

[ContentWarningPlugin("BetterEmoteWheel", "1.0.0", true)]
public sealed class Plugin
{
    private readonly Harmony _harmony;

    public Plugin()
    {
        _harmony = new Harmony("BetterEmoteWheel");
        EmoteWheelRuntime.Initialize();
        _harmony.PatchAll();
        Debug.Log("[BetterEmoteWheel] Plugin loaded.");
    }
}
