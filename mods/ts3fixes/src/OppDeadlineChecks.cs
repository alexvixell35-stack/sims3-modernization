using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of OppDeadline.cs (docs/10703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OppdeadlinetripCheck(string what) { return what == "again" ? OdtAgainCheck() : what == "quit" ? OdtQuitCheck() : OdtCheck("oppdeadlinetrip", what, kOdtTime); }

        // The first opportunity with a number of days or hours, without a place or person, that EA gives one of the family now.
        static Opportunity OdtGive(Household h, out Sim who)
        {
            FieldInfo all = typeof(OpportunityManager).BaseType.GetField("sDictionary", kOdtAll);
            foreach (Sim s in h.Sims)
            {
                who = s;
                OpportunityManager m = s.OpportunityManager;
                if (m == null || new List<Opportunity>(m.List).Count > 0) continue;
                foreach (Opportunity o in new List<Opportunity>(((Dictionary<ulong, Opportunity>)all.GetValue(null)).Values))
                {
                    if (o.TargetWorldRequired != WorldName.Undefined || o.SharedData.mSourceType != OpportunityTargetTypes.Undefined || o.SharedData.mTargetType != OpportunityTargetTypes.Undefined) continue;
                    if (o.Timeout != Opportunity.OpportunitySharedData.TimeoutCondition.SimDays && o.Timeout != Opportunity.OpportunitySharedData.TimeoutCondition.SimHours) continue;
                    try { if (o.IsAvailable(s) && m.AddOpportunityNow(o.Guid, false, false)) foreach (Opportunity had in m.List) if (had.Guid == o.Guid) return had; }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            who = null;
            return null;
        }

        // OppdeadlinetripCheck again: trip 1 with opportunity K (EA's own departure step, our note), K ends, its old deadline goes by; trip 2
        // starts without K and brings K home, begun abroad with 2 days left. EA's own import, all in one moment. K may not get the old deadline.
        static string OdtAgainCheck()
        {
            string head = "oppdeadlinetrip again result (switch " + (ShortcutOn("oppdeadlinetrip") ? "on" : "off") + "): ";
            if (!ShortcutOn("oppdeadlinetrip") || !sOdtQuitIn) return head + "skipped: nothing is noted with the switch off";
            if (GameUtils.IsAnyTravelBasedWorld()) return head + "skipped: not at home";
            FieldInfo cur = typeof(OpportunityHistory).GetField("mCurrentOpportunities", kOdtAll);
            if (cur == null || Household.ActiveHousehold == null) return head + "skipped: no family, or mCurrentOpportunities not found";
            Sim s;
            Opportunity k = OdtGive(Household.ActiveHousehold, out s);
            if (k == null) return head + "skipped: nobody without an opportunity can take one with a deadline and no place";
            OpportunityManager m = s.OpportunityManager;
            OpportunityNames g = k.Guid;
            string key = OdtKey(m, g), home = key + "|" + (ulong)GameUtils.GetCurrentWorld(), abroad = key + "|" + (ulong)WorldName.University;
            bool import = s.SimDescription.NeedsOpportunityImport;
            long now = SimClock.CurrentTicks, day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            try
            {
                m.StoreOpportunitiesForTravel();  // trip 1
                OdtEntry old;
                if (!sOdtTimes.TryGetValue(home, out old)) return head + "skipped: the departure left no note of " + g;
                old.Until = new DateAndTime(now - day); old.Left = day;
                OpportunityHistory.OpportunityExportInfo info = ((OpportunityHistory.OpportunityExportInfo[])cur.GetValue(s.SimDescription.OpportunityHistory))[(int)k.OpportunityCategory];
                m.CancelOpportunity(g);
                if (info == null || m.HasOpportunity(g)) return head + "skipped: " + g + " could not be ended, or EA keeps no record of it";
                m.StoreOpportunitiesForTravel();  // trip 2, without K
                bool stale = sOdtTimes.ContainsKey(home);
                OdtEntry e = new OdtEntry();
                e.Left = 2 * day; e.Loss = 2 * day; e.Until = new DateAndTime(now + 2 * day);
                sOdtTimes[abroad] = e; sOdtFrom[key] = WorldName.University;
                info.WorldStartedIn = WorldName.University;
                bool came = m.AddOpportunityFromTravel(info, g, null, null, null, false);
                k = null;
                foreach (Opportunity o in m.List) if (o.Guid == g) k = o;
                if (k == null) return head + "skipped: EA did not bring " + g + " home (answer " + came + ")";
                float days = (float)(k.TimeoutTime.Ticks - now) / day;
                string line = head + g + " begun abroad with 2 days left, noted here 1 day ago before an earlier trip: old note still there " + stale + ", days left at home " + days
                    + "; verdict: " + (!stale && Math.Abs(days - 2f) < 0.01f ? "FIXED" : "BROKEN");
                DiagLine(line);
                return line;
            }
            finally
            {
                if (m.HasOpportunity(g)) m.CancelOpportunity(g);
                s.SimDescription.NeedsOpportunityImport = import;
                sOdtTimes.Remove(home); sOdtTimes.Remove(abroad); sOdtFrom.Remove(key);
            }
        }

        // OppdeadlinetripCheck quit: our step at the end of a world, once as on the way to a trip (the notes stay) and once as for another save
        // (they go). EA's own flag of a trip is set for that moment only.
        static string OdtQuitCheck()
        {
            string head = "oppdeadlinetrip quit result (switch " + (ShortcutOn("oppdeadlinetrip") ? "on" : "off") + "): ";
            if (!sOdtQuitIn) return head + "skipped: our step at the end of a world is not in";
            FieldInfo f = typeof(GameStates).GetField("sIsChangingWorlds", kOdtAll);
            if (f == null || GameStates.IsTravelling || GameStates.IsEditingOtherTown) return head + "skipped: a world switch is running, or sIsChangingWorlds not found";
            sOdtTimes["check"] = new OdtEntry(); sOdtFrom["check"] = WorldName.University;
            bool trip;
            try
            {
                f.SetValue(null, true);
                trip = GameStates.IsTravelling;
                OdtWorldQuit(null, null);
            }
            finally { f.SetValue(null, false); }
            bool kept = sOdtTimes.ContainsKey("check") && sOdtFrom.ContainsKey("check");
            OdtWorldQuit(null, null);
            int left = sOdtTimes.Count + sOdtFrom.Count;
            string line = head + "notes kept on the way to a trip (flag seen " + trip + ") " + kept + ", left for another save " + left
                + "; verdict: " + (!trip ? "SKIPPED (the flag did not take)" : kept && left == 0 ? "FIXED" : "BROKEN");
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object OdtCheck(string sw, string what, int would)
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
            bool rows = OdtRule(false, false, true, true) == 1 && OdtRule(false, true, true, true) == 2 && OdtRule(true, false, true, true) == 3 && OdtRule(true, true, true, true) == 3 && OdtRule(true, false, false, true) == 2 && OdtRule(true, false, false, false) == 0
                && OdtHold(100, 1000, 500, 70) == 1500 && OdtHold(103, 1000, 500, 70) == 1503 && OdtHold(2000, 1000, 500, 70) >= 1500 && (OdtHold(2000, 1000, 500, 70) - 2000) % 70 == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
