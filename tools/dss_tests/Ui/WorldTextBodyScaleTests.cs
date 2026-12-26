// SPDX-License-Identifier: AGPL-3.0-or-later

using GUO.Dss.Body;
using GUO.Dss.Capabilities;

namespace DssTests.Ui;

/// <summary>Overhead text, name plates and health indicators following a mobile's body scale (#27).</summary>
internal static class WorldTextBodyScaleTests
{
    public static void Run(Action<bool, string> check)
    {
        // At 100%, nothing moves: standing, mounted, or flying gargoyle.
        check(BodyScale.ScaleDimension(60, 100) == 60, "default scale leaves height unchanged");
        check(BodyScale.ScaleDimension(-7, 100) == -7, "default scale leaves negative center unchanged");
        check(BodyScale.OverheadShift(60, false, false, 100) == 0, "standing mobile at 100% has zero overhead shift");
        check(BodyScale.OverheadShift(60, true, false, 100) == 0, "mounted mobile at 100% has zero overhead shift");
        check(BodyScale.OverheadShift(60, false, true, 100) == 0, "flying gargoyle at 100% has zero overhead shift");

        // Standing mobile: head height scales around the feet.
        check(BodyScale.OverheadShift(60, false, false, 50) == -30, "50% standing mobile lowers overhead by half the height");
        check(BodyScale.OverheadShift(60, false, false, 250) == 90, "250% standing mobile raises overhead by 1.5x height");
        check(BodyScale.OverheadShift(60, false, false, 150) == 30, "150% standing mobile raises overhead by half the height");
        check(BodyScale.OverheadShift(61, false, false, 150) == 31, "half-pixel lifts round away from zero");

        // Mounted mobile: the 22-pixel mount offset scales with the body around the feet.
        check(BodyScale.OverheadShift(60, true, false, 50) == -41, "50% mounted mobile scales height plus mount lift");
        check(BodyScale.OverheadShift(60, true, false, 250) == 123, "250% mounted mobile scales height plus mount lift");

        // Flying gargoyle: the 44-pixel flight lift scales around the feet (and takes precedence over mounted).
        check(BodyScale.OverheadShift(60, false, true, 50) == -52, "50% flying gargoyle scales height plus flight lift");
        check(BodyScale.OverheadShift(60, true, true, 250) == 156, "250% flying gargoyle scales height plus flight lift");

        // ScaleDimensions keeps height + centerY aligned with ScaleDimension of the unscaled top.
        {
            int centerY = -4, width = 34, height = 64;
            BodyScale.ScaleDimensions(ref centerY, ref width, ref height, 100);
            check(centerY == -4 && width == 34 && height == 64, "ScaleDimensions at 100% leaves every field untouched");
        }
        {
            int centerY = -4, width = 34, height = 64; // unscaled top = 60
            BodyScale.ScaleDimensions(ref centerY, ref width, ref height, 250);
            check(centerY == -10 && width == 85 && height + centerY == 150,
                "ScaleDimensions at 250% scales center, width and total top around the feet");
        }
        {
            int centerY = 3, width = 41, height = 58; // unscaled top = 61
            BodyScale.ScaleDimensions(ref centerY, ref width, ref height, 50);
            check(centerY == 2 && width == 21 && height + centerY == 31,
                "ScaleDimensions at 50% keeps height + centerY equal to scaled top");
        }

        // Without the body_scale capability bit, EffectivePercent stays at 100%.
        check(BodyScale.EffectivePercent(250, false) == BodyScale.Default, "without capability, 250% stays 100%");
        check(BodyScale.EffectivePercent(50, false) == BodyScale.Default, "without capability, 50% stays 100%");
        check(BodyScale.EffectivePercent(250, true) == 250, "with capability, 250% passes through");

        CapabilityHandshake.StartAnnouncement();
        check(BodyScale.EffectivePercent(250) == BodyScale.Default, "before server answer, body scale is inactive");
        CapabilityHandshake.Apply(Capability.MiasmaGrey);
        check(BodyScale.EffectivePercent(250) == BodyScale.Default, "without body_scale bit, overhead scale stays at 100%");
        CapabilityHandshake.Apply(Capability.BodyScale);
        check(BodyScale.EffectivePercent(250) == 250 && BodyScale.EffectivePercent(50) == 50,
            "once body_scale is accepted, overhead scale follows BodyScalePercent");
        CapabilityHandshake.Reset();
    }
}
