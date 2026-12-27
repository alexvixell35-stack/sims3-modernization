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
            if (what == "place")  // a world without such lots: a marker of the test's own on a community lot, as EA's EnsureLotObjects makes it
            {
                Sims3.Gameplay.Abstracts.GameObject mark = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SeasonalLotMarker") as Sims3.Gameplay.Objects.SeasonalLotMarker
                    ?? Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SeasonalLotMarker", ProductVersion.EP8) as Sims3.Gameplay.Objects.SeasonalLotMarker;
                if (mark == null) return "seasonkickonce place: the game makes no SeasonalLotMarker (Seasons not installed?)";
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || !lot.IsCommunityLot || lot.GetSimsCount() != 0 || lot.CommercialLotSubType == CommercialLotSubType.kEP8_Festival) continue;
                    mark.SetPosition(lot.GetRandomPosition(false, true));
                    mark.AddToWorld();
                    // EA kicks only a lot whose marker holds something for one of the two seasons: here the marker itself
                    System.Collections.IDictionary items = (System.Collections.IDictionary)typeof(Sims3.Gameplay.Objects.SeasonalLotMarker).GetField("mSeasonalItems", kInstAll).GetValue(mark);
                    foreach (Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason q in new Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason[] { Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason.Spring, Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason.Summer, Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason.Fall, Sims3.Gameplay.Objects.SeasonalLotMarker.LotSeason.Winter })
                        ((System.Collections.IList)items[q]).Add(mark.ObjectId);
                    return "seasonkickonce place: a marker stands on " + lot.Name;
                }
                mark.Destroy();
                return "seasonkickonce place: no empty community lot";
            }
            if (what != "force") return "seasonkickonce <run|result|place|force>";
            Lot pick = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                Sims3.Gameplay.Objects.SeasonalLotMarker[] m = lot.GetObjects<Sims3.Gameplay.Objects.SeasonalLotMarker>();
                if (m.Length > 0 && m[0].IsKickNeeded()) { pick = lot; break; }
            }
            System.Reflection.FieldInfo at = typeof(Sims3.Gameplay.Objects.SeasonalLotMarker).GetField("mLotSeason", kInstAll);
            int marked = 0;
            if (pick == null)  // a lot that is up to date: tell its marker that it still shows another season
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || pick != null) continue;
                    foreach (Sims3.Gameplay.Objects.SeasonalLotMarker m in lot.GetObjects<Sims3.Gameplay.Objects.SeasonalLotMarker>())
                    {
                        marked++;
                        object was = at.GetValue(m);
                        foreach (object v in Enum.GetValues(at.FieldType)) { at.SetValue(m, v); if (m.IsKickNeeded()) { pick = lot; break; } }
                        if (pick == null) at.SetValue(m, was);
                        break;  // EA asks the first marker of a lot only
                    }
                }
            if (pick == null) return "seasonkickonce force (switch " + (on ? "on" : "off") + "): no lot needs a season kick (" + marked + " lots with a marker); verdict: NOBUG";
            pick.AlarmManager.RemoveAlarm(SkoGet(pick));  // an alarm of the other arm that still waits would be counted too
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
            DiagLine(line2);
            return line2;
        }
    }
}
