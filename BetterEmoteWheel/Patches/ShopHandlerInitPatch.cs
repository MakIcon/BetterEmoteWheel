using BetterEmoteWheel.Runtime;
using HarmonyLib;

namespace BetterEmoteWheel.Patches;

[HarmonyPatch(typeof(ShopHandler), "InitShopHandler")]
internal static class ShopHandlerInitPatch
{
    private static void Postfix(ShopHandler __instance)
    {
        EmoteWheelRuntime.TryCollectEmotesFromShop(__instance);
    }
}
