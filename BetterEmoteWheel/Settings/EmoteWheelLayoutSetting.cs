using System.Collections.Generic;
using Zorro.Settings;

namespace BetterEmoteWheel.Settings;

[ContentWarningSetting]
public sealed class EmoteWheelLayoutSetting : EnumSetting, IExposedSetting
{
    public override void ApplyValue()
    {
        if (Value < 0)
        {
            Value = 0;
            return;
        }

        if (Value > 3)
        {
            Value = 3;
        }
    }

    public override int GetDefaultValue()
    {
        // 0 = circle, 1 = grid, 2 = horizontal, 3 = vertical.
        // Default is grid because it is the most comfortable non-round shape.
        return 1;
    }

    public SettingCategory GetSettingCategory()
    {
        return SettingCategory.Mods;
    }

    public string GetDisplayName()
    {
        return "Emote Wheel Shape";
    }

    public override List<string> GetChoices()
    {
        return new List<string>
        {
            "Circle",
            "Grid 3x3",
            "Horizontal List",
            "Vertical List"
        };
    }
}
