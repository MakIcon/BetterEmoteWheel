using UnityEngine;
using Zorro.Settings;

namespace BetterEmoteWheel.Settings;

[ContentWarningSetting]
public sealed class EmoteWheelRemoveKeySetting : KeyCodeSetting, IExposedSetting
{
    protected override KeyCode GetDefaultKey()
    {
        return KeyCode.LeftAlt;
    }

    public SettingCategory GetSettingCategory()
    {
        return SettingCategory.Mods;
    }

    public string GetDisplayName()
    {
        return "Emote Wheel Remove Key";
    }
}
