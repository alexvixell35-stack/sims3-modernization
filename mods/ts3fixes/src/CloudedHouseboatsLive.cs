using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Live houseboat feed (docs/370 §174): no load-time mark ever sees a known household, so once the household is at home in live
    // mode the docked NPC boats go to the unit re-cloud (RcUnitRun) one at a time. RcUnitGate keeps every household, selected-Sim,
    // unknown-scope and departing boat and port loaded; the feed adds: camera far from both lots, and the boat's visual captured
    // (RcUnitRun, sHlOp). A lot whose op ran is never fed again this load. EA's NPC move alarm dies with the hull, so a fed boat
    // pages in one lead before that alarm was due: no clouded boat ever sails.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, bool> sHlTried = new Dictionary<ulong, bool>();      // port lots whose op ran this load
        static readonly Dictionary<ulong, double> sHlDue = new Dictionary<ulong, double>();    // clouded port lot -> sim minute its boat's alarm was due
        static ulong sHlOp;        // the port lot whose feed op runs (RcUnitRun requires its visual)
        static ulong sHlFeed;      // as sHlOp, set before the op so the Sim hold sees a game feed
        static readonly Dictionary<ulong, double> sHlRearm = new Dictionary<ulong, double>();   // paged in early: original sail time to put back
        static int sHlRearmTries;
        static long sHlDueAt;
        static double sHlNextScan;

        static void HlReset() { sHlTried.Clear(); sHlDue.Clear(); sHlRearm.Clear(); sHlRearmTries = 0; sHlOp = sHlFeed = 0; sHlDueAt = 0; sHlNextScan = 0; }

        static double HlNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        // RcUnitRun, before anything goes out: minutes left on the hull's NPC move alarm (the unit gate already refused an unreadable one)
        static void HlNoteDeparture(Houseboat hull, ulong portId)
        {
            sHlDue.Remove(portId);
            try
            {
                if (sHbMoveAlarm == null) return;
                AlarmHandle a = (AlarmHandle)sHbMoveAlarm.GetValue(hull);
                if (a == AlarmHandle.kInvalidHandle) return;
                AlarmManager m = hull.LotCurrent != null && hull.LotCurrent.AlarmManager != null ? hull.LotCurrent.AlarmManager : AlarmManager.Global;
                double left = m.GetTimeLeft(a, TimeUnit.Minutes);
                if (left <= 0) left = AlarmManager.Global.GetTimeLeft(a, TimeUnit.Minutes);
                sHlDue[portId] = HlNow() + left;
            }
            catch (Exception) { sHlDue[portId] = HlNow(); }   // unknown = due now: pages back in
        }

        // the lot paged in early: its hull's OnStartup rolled a new sail alarm; put the original due time back (in memory, never saved)
        static bool HlRearm(ulong portId, double due, double now)
        {
            try
            {
                float min = CloudedHouseboatsCore.RearmMinutes(due, now);
                Lot port = LotManager.GetLot(portId);
                MethodInfo cb = typeof(Houseboat).GetMethod("NpcMovePortCallback", BindingFlags.NonPublic | BindingFlags.Instance);
                if (min <= 0f || sHbMoveAlarm == null || cb == null) return true;   // nothing to keep
                if (port == null) return false;
                foreach (Houseboat h in port.GetObjects<Houseboat>())
                {
                    if (h == null || h.HasBeenDestroyed || !h.IsDocked || (AlarmHandle)sHbMoveAlarm.GetValue(h) == AlarmHandle.kInvalidHandle) continue;
                    h.RemoveAlarm((AlarmHandle)sHbMoveAlarm.GetValue(h));
                    sHbMoveAlarm.SetValue(h, h.AddAlarm(min, TimeUnit.Minutes, (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), h, cb), "Npc move port alarm", AlarmType.NeverPersisted));
                    HbLog("cloudedhouseboats: live sail alarm kept port=0x" + portId.ToString("X16") + " in " + min + " min");
                    return true;
                }
            }
            catch (Exception) { return true; }   // the fresh roll stands (NPC boat only)
            return false;   // hull not bound yet: again next step
        }

        static bool HlCamNear(Lot l)
        {
            return l == null || CldNear(CameraController.GetTarget(), l) || CldNear(CameraController.GetPosition(), l);
        }

        static void HlStep()
        {
            if (!RcUnitsOn()) return;
            if (RcPaused() || sSaveBarrier || SaveInProgress()) return;
            if (sHlRearm.Count > 0 && ++sHlRearmTries % 5 == 0)
            {
                double now1 = HlNow();
                foreach (ulong port in new List<ulong>(sHlRearm.Keys))
                    if (HlRearm(port, sHlRearm[port], now1) || sHlRearmTries > 400) sHlRearm.Remove(port);
                if (sHlRearm.Count == 0) sHlRearmTries = 0;
            }
            if (sHlDue.Count > 0)
            {
                double now0 = HlNow();
                foreach (ulong port in new List<ulong>(sHlDue.Keys))
                {
                    if (sRcJob != null) break;   // the op may still be taking this unit out
                    if (!RcIsOut(port)) { sHlRearm[port] = sHlDue[port]; sHlDue.Remove(port); continue; }
                    if (CloudedHouseboatsCore.DepartPageIn(sHlDue[port], now0)) CbPageIn(port, "houseboat departure");   // false = again next step
                }
            }
            HsLiveStep();
            if (sHlOp != 0)
            {
                string op = "recloud-unit:0x" + sHlOp.ToString("X16");
                if (sRcJob == op) return;
                HbLog("cloudedhouseboats: live feed port=0x" + sHlOp.ToString("X16") + " answer " + (RcAnswerOf(op) ?? "recloud: out"));
                sHlOp = sHlFeed = 0;
            }
            bool due;
            try
            {
                Household hh = Household.ActiveHousehold;
                bool live = GameStates.IsLiveState && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState && !GameStates.IsEditTownState
                    && !GameStates.IsPlayFlowState && !GameStates.IsTravelling;
                due = CloudedHouseboatsCore.FeedDue(hh != null, hh != null && hh.LotHome != null, live, sRcJob != null, sCb2Pending || sCb2Feed.Count > 0 || sCb2FeedLot != 0);
            }
            catch (Exception) { due = false; }
            long now = CbNowUs();
            if (!due) { sHlDueAt = 0; return; }
            if (sHlDueAt == 0) { sHlDueAt = now + 2000000; return; }
            if (now < sHlDueAt) return;
            double sim = HlNow();
            if (sim < sHlNextScan) return;
            foreach (Lot dock in LotManager.AllLots)
            {
                Gangway g; Houseboat hull; Lot hb;
                try
                {
                    if (dock == null || dock.IsWorldLot || sHlTried.ContainsKey(dock.LotId) || CbIndex(dock.LotId) >= 0 || !dock.IsPortLot()) continue;
                    if (RcUnitGate(dock, out g, out hull, out hb) != null || hb == null || hb.Household == null || CbIndex(hb.LotId) >= 0) continue;
                    if (!CloudedHouseboatsCore.FeedLot(HlCamNear(dock), HlCamNear(hb))) continue;
                    if (KoOn() && KoHold(hb) != null) continue;   // clouddesimkeep, before the op: a unit is never split; asked again at the next scan
                }
                catch (Exception) { continue; }
                sHlFeed = dock.LotId;   // set before the op: its first drive (inside RcHarness) asks RtGameOp
                string r = RcHarness("recloud-unit:0x" + dock.LotId.ToString("X16"));
                if (r == null || !r.StartsWith("recloud: begun")) { sHlFeed = 0; return; }   // busy or not live: asked again
                sHlTried[dock.LotId] = true;
                sHlOp = dock.LotId;
                return;
            }
            sHlNextScan = sim + CloudedHouseboatsCore.kFeedRescanMinutes;   // nothing left now: refused and near boats are looked at again later
        }
    }
}
