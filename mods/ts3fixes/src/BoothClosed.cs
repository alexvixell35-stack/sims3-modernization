using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boothclosed (docs/12648), ON by default (EA bug). No tuning change, nothing new in a save.
    // A played Sim runs the kissing booth until it closes: an alarm for the closing hour sends the Sim off. The opening hours are tested when the order is given; a
    // Sim who gets there after closing has the alarm set for next week and stays. Here EA's alarm rings a minute after the Sim has taken the place.
    // The two other faults of the same Run (docs/571, parked) are left alone.
    public static partial class Fixes
    {
        const int kBcl = 121214;  // Sims kept after closing (off) / sent off (on) / errors
        static readonly Type sBclRun = typeof(KissingBooth).GetNestedType("AttendToKissingBooth", BindingFlags.Public | BindingFlags.NonPublic),
            sBclPosture = typeof(KissingBooth).GetNestedType("AttendingKissingBooth", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBclAlarm = sBclPosture == null ? null : sBclPosture.GetField("mClosingAlarm", kInstAll);

        static void ApplyBoothClosed()
        {
            if (sBclRun == null || sBclAlarm == null) { AppliedLog().Add("boothclosed: not found: KissingBooth.AttendToKissingBooth or AttendingKissingBooth.mClosingAlarm"); return; }
            Patch(sBclRun, "Run", Type.EmptyTypes, typeof(BclHook), "RunHook", "RunOrig");
        }

        static void BclAfter(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                if (s == null || s.Posture == null || s.Posture.GetType() != sBclPosture) return;
                AlarmHandle h = (AlarmHandle)sBclAlarm.GetValue(s.Posture);
                if (!WklLate(h)) return;
                if (!ShortcutOn("boothclosed")) { c[kBcl]++; return; }
                AlarmManager.Global.SetNewAlarmTime(h, 1f, TimeUnit.Minutes);
                c[kBcl + 1]++;
            }
            catch (Exception) { c[kBcl + 2]++; }
        }

        public class BclHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                BclAfter(((Interaction<Sim, KissingBooth>)(object)this).Actor);
                return r;
            }
            public bool RunOrig() { return false; } // receives KissingBooth.AttendToKissingBooth.Run
        }
    }
}
