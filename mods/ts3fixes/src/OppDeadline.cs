using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Deadlines of opportunities and world switches (docs/10703), ON by default. No tuning value changes, nothing in the save.
    //
    //   oppdeadlinetrip [94090-94092] an opportunity from home does not run out on the trip's clock; one begun on the trip keeps only
    //                   the rest of its time at home
    //
    // [verified, decompiled] OpportunityManager.StoreOpportunitiesForTravel notes each deadline (ExpirationTime), but the export does
    // not write it, and AcceptOpportunityFromTravel then gives every opportunity its full time again on the new world's clock. At home
    // the clock stands still during the trip and the opportunity still has its own deadline (AddOpportunityFromTravel keeps the
    // one the Sim has). Abroad the copy runs on: with a trip as long as its time it fails there, leaves the history, and the way home
    // then cancels the one at home too.
    // Fix, after EA's import: from another world: held, on the same weekday and hour as the deadline at home, so the text stays true.
    // Begun here or brought home: what was left. The deadlines are noted in memory at the departure; after a save and load on the trip
    // a held one stays held (that is saved by EA as its deadline), a brought one gets EA's full time.
    // Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kOdtTime = 94090;

        const BindingFlags kOdtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). OdtDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool OdtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void OdtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool OdtHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        sealed class OdtEntry { public long Left, Loss; public DateAndTime Until; }
        static readonly Dictionary<string, OdtEntry> sOdtTimes = new Dictionary<string, OdtEntry>();   // Sim, opportunity, world
        static readonly Dictionary<string, WorldName> sOdtFrom = new Dictionary<string, WorldName>();  // Sim, opportunity: the world of the last departure
        static readonly FieldInfo sOdtLoss = typeof(Opportunity).GetField("mLossTime", kOdtAll);

        static void ApplyOppDeadline()
        {
            if (!ShortcutOn("oppdeadlinetrip") || !OdtHave("oppdeadlinetrip", sOdtLoss, "Opportunity.mLossTime")) return;
            Patch(typeof(OpportunityManager), "StoreOpportunitiesForTravel", Type.EmptyTypes, typeof(OdtStoreHook), "StoreHook", "StoreOrig");
            Patch(typeof(OpportunityManager), "AcceptOpportunityFromTravel", new Type[] { typeof(OpportunityHistory.OpportunityExportInfo), typeof(Opportunity) }, typeof(OdtAcceptHook), "AcceptHook", "AcceptOrig");
            World.OnWorldQuitEventHandler -= OdtWorldQuit;
            World.OnWorldQuitEventHandler += OdtWorldQuit;
            sOdtQuitIn = true;
        }

        static bool sOdtQuitIn;  // for the check

        // Another save: the same family has the same ids there. Not on the way to or from a trip, nor to another town that is edited (also during
        // a trip): the notes are needed on the other side.
        static void OdtWorldQuit(object sender, EventArgs e)
        {
            if (GameStates.IsTravelling || GameStates.IsEditingOtherTown) return;
            sOdtTimes.Clear(); sOdtFrom.Clear();
        }

        // What this Sim held here before an earlier trip counts no more: the same opportunity may come again, begun elsewhere.
        static void OdtForget(OpportunityManager m, WorldName here)
        {
            string sim = m.Actor.SimDescription.SimDescriptionId + "|", at = "|" + (ulong)here;
            foreach (string k in new List<string>(sOdtTimes.Keys))
                if (k.StartsWith(sim, StringComparison.Ordinal) && k.EndsWith(at, StringComparison.Ordinal)) sOdtTimes.Remove(k);
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // What to do with the deadline of an imported opportunity: 0 EA's full time, 1 hold it, 2 what was left when it travelled,
        // 3 the deadline it had here (home's clock stood still).
        internal static int OdtRule(bool home, bool begunHere, bool haveHere, bool haveFrom)
        {
            if (!home && !begunHere) return 1;
            if (home && haveHere) return 3;
            return haveFrom ? 2 : 0;
        }

        // The same weekday and hour as "until", in the first week that starts at least "ahead" after now.
        internal static long OdtHold(long until, long now, long ahead, long week)
        {
            long t = until + (now + ahead - until) / week * week;
            while (t < now + ahead) t += week;
            return t;
        }

        static bool OdtByClock(Opportunity.OpportunitySharedData.TimeoutCondition c)
        {
            return c == Opportunity.OpportunitySharedData.TimeoutCondition.SimDays || c == Opportunity.OpportunitySharedData.TimeoutCondition.SimHours || c == Opportunity.OpportunitySharedData.TimeoutCondition.SimTime;
        }

        static string OdtKey(OpportunityManager m, OpportunityNames g) { return m.Actor.SimDescription.SimDescriptionId + "|" + (ulong)g; }

        public class OdtStoreHook
        {
            public void StoreHook()
            {
                try
                {
                    OpportunityManager m = (OpportunityManager)(object)this;
                    WorldName here = GameUtils.GetCurrentWorld();
                    long now = SimClock.CurrentTicks;
                    OdtForget(m, here);
                    foreach (Opportunity o in m.List)
                    {
                        if (!OdtByClock(o.Timeout) || o.TimeoutTime.Ticks == 0) continue;
                        OdtEntry e = new OdtEntry();
                        e.Until = o.TimeoutTime;
                        e.Left = o.TimeoutTime.Ticks - now;
                        if (OdtByClock(o.Loss)) e.Loss = ((DateAndTime)sOdtLoss.GetValue(o)).Ticks - now;
                        string k = OdtKey(m, o.Guid);
                        sOdtTimes[k + "|" + (ulong)here] = e;
                        sOdtFrom[k] = here;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOdtTime + 2]++; }
                StoreOrig();
            }
            public void StoreOrig() { }
        }

        public class OdtAcceptHook
        {
            public void AcceptHook(OpportunityHistory.OpportunityExportInfo exportInfo, Opportunity toAdd)
            {
                AcceptOrig(exportInfo, toAdd);
                try { OdtSet((OpportunityManager)(object)this, toAdd); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOdtTime + 2]++; }
            }
            public void AcceptOrig(OpportunityHistory.OpportunityExportInfo exportInfo, Opportunity toAdd) { }
        }

        static void OdtSet(OpportunityManager m, Opportunity o)
        {
            if (m == null || m.Actor == null || o == null || !OdtByClock(o.Timeout) || !m.HasOpportunity(o.Guid)) return;
            WorldName here = GameUtils.GetCurrentWorld(), from;
            string k = OdtKey(m, o.Guid);
            OdtEntry was = null, had;
            if (!sOdtFrom.TryGetValue(k, out from) || from == here) return;  // it did not cross (the free vacation brings adults back to the same world)
            sOdtTimes.TryGetValue(k + "|" + (ulong)from, out was);
            sOdtTimes.TryGetValue(k + "|" + (ulong)here, out had);
            int rule = OdtRule(!GameUtils.IsAnyTravelBasedWorld(), o.WorldStartedIn == here, had != null, was != null);
            if (rule == 0 || !OdtTry("oppdeadlinetrip", kOdtTime)) return;
            long now = SimClock.CurrentTicks, until, loss = 0;
            if (rule == 1)
            {
                until = OdtHold((was != null ? was.Until : o.TimeoutTime).Ticks, now, SimClock.ConvertToTicks(365f, TimeUnit.Days), SimClock.ConvertToTicks(7f, TimeUnit.Days));
                loss = until;
            }
            else if (rule == 3) { until = had.Until.Ticks; loss = until - had.Left + had.Loss; }
            else { until = now + was.Left; loss = now + was.Loss; }
            o.SetTimeoutTime(new DateAndTime(until));
            if (OdtByClock(o.Loss)) o.SetLossTime(new DateAndTime(loss));
            OpportunityTrackerModel.FireOpportunitiesChanged();
            OdtDone(o.TimeoutTime.Ticks == until, kOdtTime);
        }
    }
}
