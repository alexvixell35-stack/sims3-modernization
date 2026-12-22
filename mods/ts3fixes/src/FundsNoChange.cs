using System;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fundsnochange (tuning kFundsNoChange, ON by default, EA intent; docs/3804). Household funds set outside 0..99,999,999
    // fire "funds changed" events when nothing changed, and count money never spent in Build/Buy.
    //
    // [verified, decompiled Household.SetFamilyFunds(int, bool)] EA compares the unclamped value with mFamilyFunds, then
    // clamps (Math.Min(Math.Max(value, 0), 99999999)). So at 0 funds a set to -50 (a bill or a cost when broke) fires
    // FamilyFundsChanged(0, 0) and SendEventsOnFundsChanged (Worry About Money topic, kLowFamilyFunds events for every
    // member) though the funds did not move; and in Build/Buy GameObject.sFundsDeltaInBuildBuy gets `value - old` with the
    // unclamped value, which GameObject's Build/Buy exit sends as kHomeValueIncreasedInBB (wish and opportunity progress for
    // money spent) and as the old value of SendEventsOnFundsChanged. At the top cap the same, upwards.
    // Fix: the value is clamped first, as EA does; when it equals the current funds nothing happens (EA's own `!=` test),
    // otherwise EA's SetFamilyFunds runs with the clamped value, so the events and the delta use the real change.
    //
    // Counters: [36440] would (an out-of-range set, switch off), [36441] fixed: no-op set skipped, [36442] errors,
    // [36443] fixed: out-of-range set passed on clamped.
    public static partial class Fixes
    {
        const int kFncWould = 36440, kFncSkipped = 36441, kFncErrors = 36442, kFncClamped = 36443;
        const int kFncMax = 99999999;

        static void ApplyFundsNoChange()
        {
            if (!ShortcutOn("fundsnochange")) return;
            Patch(typeof(Household), "SetFamilyFunds", new Type[] { typeof(int), typeof(bool) }, typeof(FncHook), "SetHook", "SetOrig");
        }

        // Pure: EA's clamp.
        internal static int FncClamp(int value) { return Math.Min(Math.Max(value, 0), kFncMax); }

        public static object FundsNoChangeResult(string what)
        {
            int[] c = PatchCounters();
            string line = "fundsnochange result (switch " + (ShortcutOn("fundsnochange") ? "on" : "off") + "): would " + kFncWould + "=" + c[kFncWould]
                + ", fixed " + kFncSkipped + "=" + c[kFncSkipped] + ", errors " + kFncErrors + "=" + c[kFncErrors] + ", clamped " + kFncClamped + "=" + c[kFncClamped];
            if (what == "result") { DiagLine(line); return line; }
            bool rows = FncClamp(-50) == 0 && FncClamp(120000000) == kFncMax && FncClamp(1234) == 1234;
            return "fundsnochange check: rows=" + rows + "; " + line;
        }

        public class FncHook
        {
            public void SetHook(int value, bool sendEvents)
            {
                int clamped = FncClamp(value);
                if (clamped == value) { SetOrig(value, sendEvents); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("fundsnochange")) { c[kFncWould]++; SetOrig(value, sendEvents); return; }
                int now;
                try { now = ((Household)(object)this).FamilyFunds; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFncErrors]++; SetOrig(value, sendEvents); return; }
                if (clamped == now) { c[kFncSkipped]++; return; }
                c[kFncClamped]++;
                SetOrig(clamped, sendEvents);
            }
            public void SetOrig(int value, bool sendEvents) { }
        }
    }
}
