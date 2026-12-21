using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // occultmask / occultmaskhh (kOccultMask / kOccultMaskHh, off; docs/2366). EA bug fix: OccultTypes is a flags mask, and
    // these sites compare the whole mask with one type, so a Sim with two occult types slips through:
    // - Backpack.IsAllowedToUseBackpack and UseBackpack's Test switch on CurrentOccultTypes; the occults that may not wear a
    //   backpack (mummy, Frankenstein, vampire, unicorn, genie, ghost, fairy) are case labels, so Vampire|ImaginaryFriend
    //   falls to "allowed". OccultManager calls IsAllowedToUseBackpack after adding an occult to take the backpack off.
    //   Fix: after EA says yes, a mask of two or more types that holds a no-backpack type says no (Test with EA's tooltip).
    // - Motive.UpdateMotiveWithDecay (temperature, Seasons) gives a vampire EA's occult cold floor only when the mask equals
    //   Vampire. Fix: after EA's clamp, the same floor for a mask with Vampire and another type, where EA's own two caps
    //   did not apply and no cold-immune trait or Polar Bear Club sets the floor.
    // A single occult type (or none) is EA's on every path. occultmask covers Sims outside the active household,
    // occultmaskhh household Sims (backpack state and motives are saved). Swapped only when either switch is True at load.
    // Counters: [12780] backpack refused, [12781] floors applied, [12782] errors, [16335] would-fix (switch off: a
    // two-occult mask EA lets wear a backpack or leaves under the vampire floor; EA's result kept). Check: tools/selftest/occultmask.
    public static partial class Fixes
    {
        const uint kOmNoPack = (uint)(OccultTypes.Mummy | OccultTypes.Frankenstein | OccultTypes.Vampire | OccultTypes.Unicorn | OccultTypes.Genie | OccultTypes.Ghost | OccultTypes.Fairy);
        static readonly Type sOmTestType = OmNested(typeof(Backpack), "UseBackpack", "Definition");

        static Type OmNested(Type t, string a, string b)
        {
            Type n = t.GetNestedType(a, BindingFlags.Public | BindingFlags.NonPublic);
            return n == null ? null : n.GetNestedType(b, BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyOccultMask()
        {
            if (!Instantiator.kOccultMask && !Instantiator.kOccultMaskHh) return;
            Patch(typeof(Backpack), "IsAllowedToUseBackpack", new Type[] { typeof(Sim) }, typeof(OmHook), "AllowedHook", "AllowedOrig");
            if (sOmTestType != null)
                Patch(sOmTestType, "Test", new Type[] { typeof(Sim), typeof(Backpack), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(OmTestHook), "TestHook", "TestOrig");
            Patch(typeof(Motive), "UpdateMotiveWithDecay", new Type[] { typeof(float), typeof(float), typeof(Sim) }, typeof(OmMotiveHook), "DecayHook", "DecayOrig");
        }

        static bool OmOn(Sim sim)
        {
            return sim != null && ShortcutOn(sim.IsInActiveHousehold ? "occultmaskhh" : "occultmask");
        }

        static bool OmPackBlocked(Sim sim)
        {
            try
            {
                if (sim == null || sim.OccultManager == null) return false;
                bool on = OmOn(sim);
                uint types = (uint)sim.OccultManager.CurrentOccultTypes;
                if (!OccultMaskCore.PackBlocked(on, types, kOmNoPack))
                {
                    if (!on && OccultMaskCore.PackBlocked(true, types, kOmNoPack)) PatchCounters()[16335]++;  // would-fix, EA's yes kept
                    return false;
                }
                PatchCounters()[12780]++;
                return true;
            }
            catch (Exception) { PatchCounters()[12782]++; return false; }
        }

        public static class OmHook
        {
            public static bool AllowedHook(Sim sim)
            {
                return AllowedOrig(sim) && !OmPackBlocked(sim);
            }
            public static bool AllowedOrig(Sim sim) { return false; } // Backpack.IsAllowedToUseBackpack
        }

        public class OmTestHook
        {
            public bool TestHook(Sim a, Backpack target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                if (!OmPackBlocked(a)) return true;
                greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(a.IsFemale, "Gameplay/Objects/Miscellaneous/Backpack:OccultCantWearBackpack"));
                return false;
            }
            public bool TestOrig(Sim a, Backpack target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // Backpack+UseBackpack+Definition.Test
        }

        public class OmMotiveHook
        {
            public float DecayHook(float hoursPassed, float currentHours24, Sim sim)
            {
                float v = DecayOrig(hoursPassed, currentHours24, sim);
                object self = this;
                Motive m = self as Motive;
                if (m == null || m.Commodity != CommodityKind.Temperature) return v;
                try
                {
                    if (!SeasonsManager.Enabled || sim == null || sim.OccultManager == null) return v;
                    float floor = SimTemperature.kOccultTemperatureRangeCaps[0];
                    if (v >= floor) return v;
                    OccultImaginaryFriend friend;
                    bool real = OccultImaginaryFriend.TryGetOccultFromSim(sim, out friend) && !friend.IsWearingSpecialOutfit;
                    bool on = OmOn(sim);
                    uint types = (uint)sim.OccultManager.CurrentOccultTypes;
                    bool cold = sim.TraitManager.HasElement(TraitNames.ImmuneToCold), polar = sim.BuffManager.HasElement(BuffNames.PolarBearClub);
                    uint temp = (uint)SimTemperature.kOccultsThatCanHaveSimTemperature;
                    if (!OccultMaskCore.VampireFloor(on, types, (uint)OccultTypes.Vampire, temp, real, cold, polar))
                    {
                        if (!on && OccultMaskCore.VampireFloor(true, types, (uint)OccultTypes.Vampire, temp, real, cold, polar)) PatchCounters()[16335]++;  // would-fix, EA's value kept
                        return v;
                    }
                    PatchCounters()[12781]++;
                    return floor;
                }
                catch (Exception) { PatchCounters()[12782]++; return v; }
            }
            public float DecayOrig(float hoursPassed, float currentHours24, Sim sim) { return 0f; } // Motive.UpdateMotiveWithDecay
        }
    }
}
