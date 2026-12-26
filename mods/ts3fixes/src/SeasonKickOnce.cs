using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // seasonkickonce (tuning kSeasonKickOnce, ON: logic fix; docs/4703).
    //
    // [verified, decompiled 1.67 Lot] Lot.MagicallyCleanUp(bool, bool) and Lot.MagicallyChangeSeason arm the lot's
    // season change (ChangeSeason: on a community lot it resets and sends home every Sim there) by writing a new alarm
    // into mGoHomeForSeasonChangeTimer without removing the one already pending. MagicallyCleanUp is called by the
    // nightly LotManager pass, the maid, the genie, the wand, travel and the terrain cheat, so a second call within the
    // pending hour leaves two ChangeSeason alarms: the second fires after the season has already changed and resets and
    // sends home the Sims who came back.
    // Fix: after EA's body, when the field holds a new handle, the old one is removed if still pending (AlarmManager
    // handles are unique, removing a fired one is a no-op). One pending season change per lot, as the single field
    // means. Not done: a cap on ChangeSeason's own 30-minute re-arm while the Reaper is on the lot (forcing the reset
    // onto dying Sims is unsafe). The hooks go in only when the switch is on at load.
    // Counters: [41830] stale alarms removed (on), [41831] stale alarms left pending (switch off, would), [41832] errors.
    public static partial class Fixes
    {
        const int kSkoFixed = 41830, kSkoWould = 41831, kSkoErrors = 41832;
        static readonly FieldInfo sSkoTimer = typeof(Lot).GetField("mGoHomeForSeasonChangeTimer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplySeasonKickOnce()
        {
            if (!ShortcutOn("seasonkickonce")) return;
            if (sSkoTimer == null) { AppliedLog().Add("seasonkickonce: Lot.mGoHomeForSeasonChangeTimer not found, not patched"); return; }
            Patch(typeof(Lot), "MagicallyCleanUp", new Type[] { typeof(bool), typeof(bool) }, typeof(SkoHook), "CleanHook", "CleanOrig");
            Patch(typeof(Lot), "MagicallyChangeSeason", Type.EmptyTypes, typeof(SkoHook), "ChangeHook", "ChangeOrig");
        }

        // Pure: the old handle is stale when the field now holds another one and the old one is still pending.
        internal static bool SkoStale(bool oldValid, bool replaced, bool oldPending) { return oldValid && replaced && oldPending; }

        static AlarmHandle SkoGet(Lot lot) { return sSkoTimer != null && lot != null ? (AlarmHandle)sSkoTimer.GetValue(lot) : AlarmHandle.kInvalidHandle; }

        static void SkoAfter(Lot lot, AlarmHandle old)
        {
            int[] c = PatchCounters();
            try
            {
                AlarmHandle now = SkoGet(lot);
                AlarmManager am = lot.AlarmManager;
                bool pending = am != null && old != AlarmHandle.kInvalidHandle && am.GetTimeLeft(old, TimeUnit.Minutes) > 0f;
                if (!SkoStale(old != AlarmHandle.kInvalidHandle, now != old, pending)) return;
                if (!ShortcutOn("seasonkickonce")) { c[kSkoWould]++; return; }
                am.RemoveAlarm(old);
                c[kSkoFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSkoErrors]++; }
        }

        public class SkoHook
        {
            public void CleanHook(bool bAlsoRepair, bool checkLots)
            {
                Lot lot = (object)this as Lot;
                AlarmHandle old = SkoGet(lot);
                CleanOrig(bAlsoRepair, checkLots);
                SkoAfter(lot, old);
            }
            public void CleanOrig(bool bAlsoRepair, bool checkLots) { } // receives Lot.MagicallyCleanUp(bool, bool)'s original header
            public void ChangeHook()
            {
                Lot lot = (object)this as Lot;
                AlarmHandle old = SkoGet(lot);
                ChangeOrig();
                SkoAfter(lot, old);
            }
            public void ChangeOrig() { } // receives Lot.MagicallyChangeSeason's original header
        }

        // SeasonKickOnceCheck run     rule rows
        //                     force   a lot with a SeasonalLotMarker that needs a kick (IsKickNeeded): EA's
        //                             MagicallyChangeSeason twice; then the number of pending ChangeSeason alarms of that lot
        //                             (by the alarm owner index). "seasonkickonce force (switch on|off): <lot>, pending <n>,
        //                             removed +a, would +b; verdict: ..." The pending one fires as in play (season change).
        //                     result  "seasonkickonce result (switch on|off): would 41831=<n>, fixed 41830=<n>, errors 41832=<n>"
        public static object SeasonKickOnceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("seasonkickonce");
            if (what == "result")
            {
                string line = "seasonkickonce result (switch " + (on ? "on" : "off") + "): would 41831=" + c[kSkoWould] + ", fixed 41830=" + c[kSkoFixed] + ", errors 41832=" + c[kSkoErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = SkoStale(true, true, true) && !SkoStale(false, true, true) && !SkoStale(true, false, true) && !SkoStale(true, true, false);
                return "seasonkickonce check: rows=" + rows + ", field found " + (sSkoTimer != null) + "; verdict: " + (rows && sSkoTimer != null ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "seasonkickonce <run|result|force>";
            Lot pick = null;
            FieldInfo season = typeof(Sims3.Gameplay.Objects.SeasonalLotMarker).GetField("mLotSeason", BindingFlags.Instance | BindingFlags.NonPublic);
            Sims3.Gameplay.Objects.SeasonalLotMarker lent = null;  // no lot is due: one gets another season for this call
            Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason was = Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason.Common;
            int markers = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                Sims3.Gameplay.Objects.SeasonalLotMarker[] m = lot.GetObjects<Sims3.Gameplay.Objects.SeasonalLotMarker>();
                if (m.Length > 0 && m[0].IsKickNeeded()) { pick = lot; break; }
            }
            if (pick == null && season != null)
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || pick != null) continue;
                    Sims3.Gameplay.Objects.SeasonalLotMarker[] m = lot.GetObjects<Sims3.Gameplay.Objects.SeasonalLotMarker>();
                    if (m.Length == 0) continue;
                    markers++;
                    was = m[0].MarkerSeason;
                    for (uint i = 0; i <= 5 && pick == null; i++)
                    {
                        season.SetValue(m[0], (Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason)i);
                        if (m[0].IsKickNeeded()) { pick = lot; lent = m[0]; }
                    }
                    if (pick == null) season.SetValue(m[0], was);
                }
            if (pick == null) return "seasonkickonce force (switch " + (on ? "on" : "off") + "): no lot needs a season kick (" + markers + " lots with a season marker tried); verdict: NOBUG";
            int f0 = c[kSkoFixed], w0 = c[kSkoWould], e0 = c[kSkoErrors];
            AlarmHandle first;
            pick.MagicallyChangeSeason();
            first = SkoGet(pick);
            pick.MagicallyChangeSeason();
            AlarmHandle second = SkoGet(pick);
            AlarmManager am = pick.AlarmManager;
            int pending = (am.GetTimeLeft(first, TimeUnit.Minutes) > 0f ? 1 : 0) + (second != first && am.GetTimeLeft(second, TimeUnit.Minutes) > 0f ? 1 : 0);
            int fixd = c[kSkoFixed] - f0, would = c[kSkoWould] - w0, err = c[kSkoErrors] - e0;
            string verdict = err > 0 || first == second ? "NOBUG" : on ? (fixd == 1 && pending == 1 ? "FIXED" : "NOBUG") : (would == 1 && pending == 2 ? "BROKEN" : "NOBUG");
            string line2 = "seasonkickonce force (switch " + (on ? "on" : "off") + "): " + pick.Name + ", pending " + pending + ", removed +" + fixd + ", would +" + would + ", errors +" + err + "; verdict: " + verdict;
            if (lent != null)  // only lent: no season change is due here
            {
                season.SetValue(lent, was);
                am.RemoveAlarm(first);
                am.RemoveAlarm(second);
                sSkoTimer.SetValue(pick, AlarmHandle.kInvalidHandle);
                line2 += " (simulated: the lot was given another season for the call)";
            }
            DiagLine(line2);
            return line2;
        }
    }
}
