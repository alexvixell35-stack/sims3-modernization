using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // When remembered "no way there" answers are thrown away (docs/12249). No switch of its own: a repair of the memos behind
    // backoff (RouteBackoff.cs, 30 sim-min), poolfailmemo and objfailmemo (1 sim-hour), which only ran out by time, so a door
    // unlocked or a wall taken out by the player was not noticed. The reach memo (ReachMemo.cs) already followed both through
    // the lot's portal-cache version; it takes the world quit from here.
    // 1. Build/buy: every enter counts sBbEpoch up (GameSpeed78.cs). The next question clears all four; while build/buy is on
    //    nothing is kept.
    // 2. Doors: poolfailmemo and objfailmemo keep the version of the target's lot (RmStamp: build/buy exit, a door placed, moved,
    //    locked or unlocked, a room restriction). Another version: all answers about that target go.
    //    backoff has the version of the destination's lot in its key (BackoffKey).
    // 3. World quit: everything goes (versions start again and ids can come back).
    // Not followed: a loose object that is picked up or removed in live mode. EA counts no version for it.
    public static partial class Fixes
    {
        const int kRouteMemoMax = 1024;  // our own number: more targets than both memos can hold (256 + 512)
        static int sRouteMemoEpoch;
        static readonly Dictionary<ulong, long> sRouteMemoStamp = new Dictionary<ulong, long>();  // pool or object id -> its lot's version

        static void RouteMemoForgetAll()
        {
            sBackoff.Clear();
            sFailRepeat.Clear();
            sPfm.Clear();
            sOfm.Clear();
            sRouteMemoStamp.Clear();
            RmClear();
        }

        // before an answer is used or stored
        static void RouteMemoSync()
        {
            if (sRouteMemoEpoch == sBbEpoch && !LotManager.sIsBuildBuyModeOn) return;
            sRouteMemoEpoch = sBbEpoch;
            RouteMemoForgetAll();
        }

        // the door version of the lot at p, for BackoffKey; -1 = no lot
        static int RouteMemoDoors(Vector3 p)
        {
            Lot lot = LotManager.GetLotAtPoint(p);
            return lot != null ? lot.GetObjectCacheVersion<IPortalConnectionObject>() : -1;
        }

        // true: the way to t may have changed since the last call for t; the answers about t are gone. Keeps the new version.
        static bool RouteMemoMoved(IGameObject t)
        {
            RouteMemoSync();
            ulong id = t.ObjectId.Value;
            long now = RmStamp(t.LotCurrent, 0), was;
            bool known = sRouteMemoStamp.TryGetValue(id, out was);
            if (known && was == now) return false;
            if (!known && sRouteMemoStamp.Count >= kRouteMemoMax) RouteMemoForgetAll();
            sRouteMemoStamp[id] = now;
            sPfm.ForgetPool(id);
            sOfm.ForgetObject(id);
            return true;
        }

        static bool RouteMemoMovedId(ulong id)
        {
            IGameObject t = GameObject.GetObject<IGameObject>(new ObjectGuid(id));
            return t == null || RouteMemoMoved(t);
        }

        // ---- checks (test only, docs/12249). They use ids no Sim has and take their entries out again. ----
        const ulong kRouteMemoTestSim = 0x7E57122490000001UL;

        static string RouteMemoVerdict(string what, bool control, bool stale)
        {
            return what + ": kept while nothing changes " + control + ", still refused afterwards " + stale
                + (!control ? " verdict: SETUP" : stale ? " verdict: BROKEN" : " verdict: FIXED");
        }

        // what: "door" (EA's own Lot.RefreshObjectCacheUsers, what a door does when it is locked or unlocked) or "build" (the
        // count of build/buy enters goes up by one). core: the memo alone, as released; path: as the game asks it now.
        public static object RouteMemoCheck(string what)
        {
            try
            {
                Lot lot = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
                CommonDoor[] doors = lot != null ? lot.GetObjects<CommonDoor>() : null;
                if (doors == null || doors.Length == 0) return "routememo " + what + ": no door on the home lot verdict: SETUP";
                IGameObject t = doors[0];
                ulong id = t.ObjectId.Value, sim = kRouteMemoTestSim;
                long now = SimClock.CurrentTicks, hour = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
                int fails;
                RouteMemoMoved(t);
                sPfm.Record(sim, id, false, PoolFailMemoCore.kNoPath, now, hour);
                sOfm.Record(sim, id, false, ObjFailMemoCore.kPortalLocked, 0, now, hour, hour, 1, out fails);
                BackoffKey bk = new BackoffKey(sim, t.Position);
                BackoffEntry be = default(BackoffEntry);
                be.From = now; be.Until = now + hour; be.Type = RoutePlanResultType.FailedBecauseNoPathToDestination;
                sBackoff[bk] = be;
                string rk = "test/" + id.ToString("X");
                long s0 = RmStamp(lot, 0);
                RmPut(rk, t, s0, s0, RoutePlanResultType.FailedBecauseNoPathToDestination);
                RoutePlanResultType rt;
                bool pool0 = sPfm.Live(sim, id, now), obj0 = !RouteMemoMoved(t) && sOfm.Test(sim, id, true, false, now) == ObjFailMemoCore.kRefuse;
                RouteMemoSync();
                bool back0 = sBackoff.ContainsKey(bk), reach0 = RmLookup(rk, t, s0, s0, 30f, out rt);
                if (what == "build") sBbEpoch++; else lot.RefreshObjectCacheUsers();
                Predicate<ulong> moved = sPfm.Moved;
                sPfm.Moved = null;
                bool alone = sPfm.Live(sim, id, now) && sOfm.Test(sim, id, true, false, now) == ObjFailMemoCore.kRefuse;
                sPfm.Moved = moved;
                bool pool1 = sPfm.Live(sim, id, now), obj1 = !RouteMemoMoved(t) && sOfm.Test(sim, id, true, false, now) == ObjFailMemoCore.kRefuse;
                RouteMemoSync();
                bool back1 = sBackoff.ContainsKey(new BackoffKey(sim, t.Position));  // the key as the game builds it now
                long s1 = RmStamp(lot, 0);
                bool reach1 = RmLookup(rk, t, s1, s1, 30f, out rt);
                sPfm.ForgetPool(id); sOfm.ForgetObject(id); sBackoff.Remove(bk); sRm.Remove(rk);
                string r = "routememo " + what + ": the memos alone, as released, still refuse " + alone + "\n"
                    + RouteMemoVerdict("pool", pool0 && alone, pool1) + "\n" + RouteMemoVerdict("object", obj0 && alone, obj1) + "\n"
                    + RouteMemoVerdict("reach", reach0, reach1) + "\n" + RouteMemoVerdict("backoff", back0, back1);
                return r;
            }
            catch (Exception e) { return "routememo " + what + ": error " + e.GetType().Name + " " + e.Message + " verdict: SETUP"; }
        }
    }
}
