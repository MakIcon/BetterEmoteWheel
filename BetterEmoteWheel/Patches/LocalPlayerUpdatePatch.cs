using BetterEmoteWheel.Runtime;
using HarmonyLib;

namespace BetterEmoteWheel.Patches;

[HarmonyPatch(typeof(Player), "Update")]
internal static class LocalPlayerUpdatePatch
{
    private static void Postfix(Player __instance)
    {
        if (__instance == null || !__instance.IsLocal)
        {
            return;
        }

        EmoteWheelRuntime.Tick(__instance);
    }
}
