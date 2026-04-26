using UnityEngine;
using Zorro.Settings;

namespace BetterEmoteWheel.Settings;

[ContentWarningSetting]
public sealed class EmoteWheelKeySetting : KeyCodeSetting, IExposedSetting
{
    protected override KeyCode GetDefaultKey()
    {
        return KeyCode.C;
    }

    public SettingCategory GetSettingCategory()
    {
        return SettingCategory.Mods;
    }

    public string GetDisplayName()
    {
        return "Emote Wheel Key";
    }
}
