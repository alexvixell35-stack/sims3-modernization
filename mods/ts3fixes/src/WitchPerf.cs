using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Two cheaper witch tests (docs/6203), each behind its own switch, both ON by default (same results, less work):
    //
    // witchspellgate (kWitchSpellGate) [verified, decompiled and shipped tuning]: seven of the ten spells on every Sim advertise Fun,
    //   Social or anger, so a Sim's search for those tests them against every Sim in reach. A spell's own Test, the last step after
    //   all shared tests, then says no: only a witch can cast. EA's tuning has a filter for this (Availability.OccultRestrictionType),
    //   used for the werewolf, genie, unicorn and mermaid interactions and checked before the expensive shared tests; the witch
    //   tunings leave it at Ignore. Fix (data in memory only, no method swap): the 17 spell tunings whose Test wants a witch refuse Sims
    //   without any occult. A Sim with an occult, a hybrid too, still reaches the spell's own Test, so nobody gains or loses a spell.
    //   A tuning that another mod already restricts is left alone. The switch is read at world load and by WitchSpellGateSync.
    //   Counters: [51060] tunings that would be gated, [51061] gated, [51062] errors.
    // haswandfast (kHasWandFast) [verified]: MagicWand.HasWand builds a list of all her wands, over every item in her inventory, to see
    //   whether there is one; for a witch it runs once per spell and target. Fix: Inventory.AmountIn, which looks at one item a stack
    //   and builds nothing. Counters: [51063] calls EA's way, [51064] calls the short way, [51065] errors. 51066-51079 spare.
    public static partial class Fixes
    {
        const int kWsgWould = 51060, kWsgFixed = 51061, kWsgErrors = 51062;
        const int kHwfWould = 51063, kHwfFixed = 51064, kHwfErrors = 51065;

        // MagicWand's interactions whose Test is false for every Sim that is no witch, by the class their tuning is for
        static readonly string[] kWsgSim = { "CastGoodLuckCharm", "CastLoveCharm", "CastSunlightCharm", "CastPestilenceCurse", "CastFireBlast", "CastIceBlast", "CastToadify", "CastHauntingCurse",
            "CastMotiveCharm", "CastMotiveCurse", "PracticeSpellCasting" };
        static readonly string[] kWsgObject = { "MagicallyUpgrade", "CastIceBlastPlumbing", "CastConvert" };
        static readonly string[] kWsgTerrain = { "CastFireBlastTerrain", "CastRestoration" };
        static readonly string[] kWsgUrn = { "CastReanimate" };
        static readonly List<InteractionTuning> sWsgDone = new List<InteractionTuning>();  // gated by us
        static bool sWsgHooked;

        static void ApplyWitchPerf()
        {
            if (ShortcutOn("witchspellgate") && !sWsgHooked)
            {
                sWsgHooked = true;
                WitchSpellGateSync();  // the tunings are usually read by now
                World.OnWorldLoadFinishedEventHandler += delegate { WitchSpellGateSync(); };
            }
            if (ShortcutOn("haswandfast")) Patch(typeof(MagicWand), "HasWand", new Type[] { typeof(Sim) }, typeof(HwfHook), "WandHook", "WandOrig");
        }

        // Pure: is this tuning still as EA shipped it (no occult rule)?
        internal static bool WsgEaShape(int restrictionType) { return restrictionType == 0; }

        // Brings the spell tunings in line with the switch. Returns "gated N of M".
        public static object WitchSpellGateSync()
        {
            int[] c = PatchCounters();
            int seen = 0, now = 0;
            try
            {
                bool on = ShortcutOn("witchspellgate");
                if (!on)
                {
                    foreach (InteractionTuning t in sWsgDone)
                    {
                        t.Availability.OccultRestrictionType = OccultRestrictionType.Ignore;
                        t.Availability.OccultRestrictions = OccultTypes.None;  // both as shipped; the human flag was not set (checked below)
                        WsgHuman(t.Availability, false);
                    }
                    sWsgDone.Clear();
                }
                WsgRun(kWsgSim, typeof(Sim), on, c, ref seen, ref now);
                WsgRun(kWsgObject, typeof(GameObject), on, c, ref seen, ref now);
                WsgRun(kWsgTerrain, typeof(Terrain), on, c, ref seen, ref now);
                WsgRun(kWsgUrn, typeof(Urnstone), on, c, ref seen, ref now);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWsgErrors]++; }
            return "gated " + now + " of " + seen;
        }

        // Availability.FlagField is internal: OccultRestrictionsHumanDisallowed, through the field
        const ushort kWsgHumanBit = 0x400;
        static readonly FieldInfo sWsgFlags = typeof(Availability).GetField("mFlags", kInstAll);

        static bool WsgHumanOff(Availability a) { return (Convert.ToUInt16(sWsgFlags.GetValue(a)) & kWsgHumanBit) != 0; }

        static void WsgHuman(Availability a, bool disallow)
        {
            int f = Convert.ToUInt16(sWsgFlags.GetValue(a));
            f = disallow ? f | kWsgHumanBit : f & ~kWsgHumanBit;
            sWsgFlags.SetValue(a, Enum.ToObject(sWsgFlags.FieldType, (ushort)f));
        }

        static void WsgRun(string[] spells, Type target, bool on, int[] c, ref int seen, ref int now)
        {
            foreach (string s in spells)
            {
                InteractionTuning t = AutonomyTuning.GetTuning(typeof(MagicWand).FullName + "+" + s + "+Definition", target.FullName);
                if (t == null || t.Availability == null) continue;  // no Supernatural
                seen++;
                if (sWsgDone.Contains(t)) { now++; continue; }
                Availability a = t.Availability;
                if (!WsgEaShape((int)a.OccultRestrictionType) || a.OccultRestrictions != OccultTypes.None || WsgHumanOff(a)) continue;
                if (!on) { c[kWsgWould]++; continue; }
                // Inclusive with every occult allowed: Autonomy.CheckAvailability then refuses only a Sim without any
                a.OccultRestrictions = (OccultTypes)0xFFFFFFFFu;
                WsgHuman(a, true);
                a.OccultRestrictionType = OccultRestrictionType.Inclusive;
                sWsgDone.Add(t);
                c[kWsgFixed]++; now++;
            }
        }

        public class HwfHook
        {
            public static bool WandHook(Sim user)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("haswandfast")) { c[kHwfWould]++; return WandOrig(user); }
                try
                {
                    OccultWitch w = user.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch;
                    if (w == null) return false;
                    c[kHwfFixed]++;
                    return w.IsCastingSpell || user.Inventory.AmountIn<MagicWand>() > 0;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHwfErrors]++; return WandOrig(user); }
            }
            public static bool WandOrig(Sim user) { return false; }
        }

        // ---- harness checks (read-only) ----

        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WitchSpellGateCheck(string what) { return WpfCheck("witchspellgate", what, kWsgWould); }
        public static object HasWandFastCheck(string what) { return WpfCheck("haswandfast", what, kHwfWould); }

        static object WpfCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WsgEaShape(0) && !WsgEaShape(1) && !WsgEaShape(2) && sWsgFlags != null && Enum.GetName(sWsgFlags.FieldType, Enum.ToObject(sWsgFlags.FieldType, kWsgHumanBit)) == "OccultRestrictionsHumanDisallowed";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
