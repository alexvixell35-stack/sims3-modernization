using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sandsoncancel (tuning kSandsOnCancel, off by default; docs/2106). EA bug fix in World Adventures' tomb holes.
    //
    // [verified, decompiled] SmallHole+Inspect.Run removes the hole's SandsOfUnderstandingComponent right after the route,
    // before StandardEntry and before the inspect loop. If the Sim is cancelled during the loop (or the loop's exit reason
    // fires), Run plays "Exit - Nothing" and the Sands are gone with nothing gained: the only use of the Sands on a hole
    // is to skip the bugs-on-hand roll after a full inspect. The siblings spend the Sands only on success: DiveWell.Dive
    // (after the dive loop succeeded), RubblePile (when the pile is cleared), TombTrap.Disarm (Outcome.Success),
    // TreasureChest (on open). Fix: after EA's Run, when the hole had Sands, they were removed, and the inspect did not
    // complete (the actor's TombStats holes-inspected count, which EA raises only after a full inspect, did not move), the
    // component is added back the way SandsOfUnderstanding.Use adds it and its glow alarm is set to the time it had left.
    // No Sim and no save data changes beyond the hole getting its glow back (no hh twin).
    //
    // Counters: [10107] Sands put back after a cancelled inspect, [10108] inspects that spent them on success (EA),
    // [10109] left to EA (switch off, cancelled with Sands), [10110] errors. Check: SandsOnCancelChecks.cs.
    public static partial class Fixes
    {
        const BindingFlags kSocAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sSocType = typeof(SmallHole).GetNestedType("Inspect", kSocAll);
        static readonly FieldInfo sSocAlarm = typeof(SandsOfUnderstandingComponent).GetField("mAlarm", kSocAll);
        static readonly FieldInfo sSocHoles = typeof(TombStatTracking).GetField("mNumHolesInspected", kSocAll);

        internal static string SocMissing()
        {
            string m = "";
            if (sSocType == null) m += "SmallHole+Inspect ";
            if (sSocAlarm == null) m += "SandsOfUnderstandingComponent.mAlarm ";
            if (sSocHoles == null) m += "TombStatTracking.mNumHolesInspected ";
            return m.Trim();
        }

        static void ApplySandsOnCancel()
        {
            string m = SocMissing();
            if (m.Length > 0) { AppliedLog().Add("sandsoncancel: members not found (" + m + "), not patched"); return; }
            Patch(sSocType, "Run", Type.EmptyTypes, typeof(SocHook), "RunHook", "RunOrig");
        }

        // Pure: 0 = nothing to do, 1 = put the Sands back, 2 = spent on a full inspect (EA), 3 = cancelled, left to EA (off)
        internal static int SocDecide(bool on, bool hadSands, bool sandsGone, bool inspected, bool inWorld)
        {
            if (!hadSands || !sandsGone) return 0;
            if (inspected) return 2;
            if (!on) return 3;
            return inWorld ? 1 : 0;
        }

        static int SocHolesInspected(Sim s)
        {
            TombStatTracking t = s == null || s.SimDescription == null ? null : s.SimDescription.TombStats;
            return t == null ? -1 : (int)sSocHoles.GetValue(t);
        }

        public abstract class SocHook : Interaction<Sim, SmallHole>
        {
            public bool RunHook()
            {
                SmallHole hole = Target;
                bool had = false;
                float left = 0f;
                int before = -1;
                try
                {
                    SandsOfUnderstandingComponent comp = hole == null ? null : hole.SandsOfUnderstandingComponent;
                    if (comp != null)
                    {
                        had = true;
                        left = hole.GetTimeLeft((AlarmHandle)sSocAlarm.GetValue(comp), TimeUnit.Hours);
                        before = SocHolesInspected(Actor);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10110]++; had = false; }
                bool result = RunOrig();
                if (!had) return result;
                try
                {
                    int after = SocHolesInspected(Actor);
                    int d = SocDecide(ShortcutOn("sandsoncancel"), true, hole.SandsOfUnderstandingComponent == null,
                        before < 0 || after != before, hole.InWorld && !hole.HasBeenDestroyed);
                    if (d == 2) PatchCounters()[10108]++;
                    else if (d == 3) PatchCounters()[10109]++;
                    else if (d == 1)
                    {
                        hole.AddComponent<SandsOfUnderstandingComponent>(new object[0]);
                        SandsOfUnderstandingComponent back = hole.SandsOfUnderstandingComponent;
                        if (back != null && left > 0f) hole.SetNewAlarmTime((AlarmHandle)sSocAlarm.GetValue(back), left, TimeUnit.Hours);
                        PatchCounters()[10107]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10110]++; }
                return result;
            }

            public bool RunOrig() { return false; } // SmallHole+Inspect.Run
        }
    }
}
