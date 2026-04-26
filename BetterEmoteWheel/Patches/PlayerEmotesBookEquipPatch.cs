using System;
using BetterEmoteWheel.Runtime;
using HarmonyLib;

namespace BetterEmoteWheel.Patches;

[HarmonyPatch]
internal static class PlayerEmotesBookEquipPatch
{
    private static readonly string[] MethodNames =
    {
        "DoBookEquipEffect",
        "RPC_DoBookEquipEffect"
    };

    private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var type = typeof(PlayerEmotes);
        foreach (var methodName in MethodNames)
        {
            var method = AccessTools.Method(type, methodName);
            if (method != null)
            {
                yield return method;
            }
        }
    }

    private static void Postfix(object __instance, object[] __args)
    {
        try
        {
            EmoteWheelRuntime.RegisterAppliedEmoteFromUnknown(__instance, "PlayerEmotes.bookEquip");

            if (__args != null)
            {
                foreach (var arg in __args)
                {
                    EmoteWheelRuntime.RegisterAppliedEmoteFromUnknown(arg, "PlayerEmotes.bookEquip.arg");
                }
            }

            EmoteWheelRuntime.RegisterCurrentInventoryEmote("PlayerEmotes.bookEquip.inventory");
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogWarning($"[BetterEmoteWheel] Book equip patch failed: {ex.Message}");
        }
    }
}
