using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // coolfree (docs/12806, ON; our own fault). autonomyfailcooldown takes an order off a Sim's free will for 120 sim-minutes
    // after two failed walks, and nothing but time ended that: the cat that lay before the fridge was long gone. objfailmemo
    // (one hour, the whole object) had the same.
    // autonomyfailcooldown, only things a Sim needs (CfrNeed): the block keeps what stood in the way, the doors of the
    // lot and the Sim's room (CfrNote). When one of them changed, the block ends for ONE new try: one more failure starts the
    // full block again. The room counts once per block. Build/buy throws all these blocks away.
    // objfailmemo, every object: the block ends for one try when what stood in the way is gone; on a thing a Sim needs, two
    // failures of one kind of order (cleaning) no longer close the other kinds (using it).
    // The version of the lot's door list only says when to compare the doors (CfrDoors): the game also counts it up when
    // somebody starts or ends a shower or a venue opens, and that is no reason for a new try.
    // Talks, lots and ground are not looked at. Locked doors (sAfcLock) and the player's orders are not touched. Memory only.
    // Counters [126290] would (off), [126291] done (on), [126292] errors, [126293] blocks noted with a known obstacle (both),
    // [126294] of the done ones: a door, [126295]: another room.
    public static partial class Fixes
    {
        const int kCfr = 126290, kCfrLines = 60;
        sealed class CfrSight { public object Head; public ulong Id; public Vector3 At; }
        sealed class CfrObj { public ulong Blocker; public Vector3 At; public Type Def; }
        // Sim object id -> what stood in the way of the last failed plan of her head order, until that order leaves the queue
        // (CfrTake) or the world ends (AfcClear). sAfcPlanFail cannot hold it: EA's
        // turn towards the goal after a failure is a plan that works, and that empties it.
        static readonly Dictionary<ulong, CfrSight> sCfrSight = new Dictionary<ulong, CfrSight>();
        static int sCfrEpoch, sCfrLogged;

        static bool CfrNeed(IGameObject t)
        {
            return OfmHhMotiveObject(t) || t is IPetFoodSource || t is WaterTrough || t is LitterBox || t is IBoxStall || t is PetBed || t is PetHouse;
        }

        static void CfrLog(string s) { if (sCfrLogged < kCfrLines) { sCfrLogged++; DiagLine("coolfree: " + s); } }

        // the thing or Sim in the way; false = a wall, no place at all, or the Sim herself
        static bool CfrBlocker(Sim sim, RoutePlanResult res, out Vector3 at)
        {
            at = Vector3.Zero;
            if (res.mBlockerObjectId == 0 || res.mBlockerObjectId == sim.ObjectId.Value) return false;
            if (res.mBlockerType != RouteBlockerType.Sim && res.mBlockerType != RouteBlockerType.Object && res.mBlockerType != RouteBlockerType.Vehicle) return false;
            GameObject o = GameObject.GetObject(new ObjectGuid(res.mBlockerObjectId));
            if (o == null) return false;
            at = o.Position;  // its own place: mBlockerLocation is where the way was cut
            return true;
        }

        static bool CfrGone(ulong id, Vector3 was)
        {
            GameObject o = GameObject.GetObject(new ObjectGuid(id));
            if (o == null || o.HasBeenDestroyed) return true;
            CfrNote n = new CfrNote();
            n.X = was.x; n.Y = was.y; n.Z = was.z;
            Vector3 p = o.Position;
            return n.Moved(p.x, p.y, p.z);
        }

        // build/buy was entered since the last call: everything remembered may be out of date
        static bool CfrSync()
        {
            if (sCfrEpoch == sBbEpoch || !ShortcutOn("coolfree")) return false;
            sCfrEpoch = sBbEpoch;
            sAfcRows.Clear();
            sAfcDefRows.Clear();
            sCfrSight.Clear();
            return true;
        }

        // RflPlan (RouteFailLog.cs): a failed plan
        static void CfrPlan(Sim sim, RoutePlanResult res)
        {
            try
            {
                CfrSync();
                InteractionQueue q = sim.InteractionQueue;
                InteractionInstance h = q != null ? q.GetHeadInteraction() : null;
                Vector3 at;
                bool known = CfrBlocker(sim, res, out at) && h != null && (h.Autonomous || h.PushedAsContinuation);
                CfrSaw(sim.ObjectId.Value, h, known ? res.mBlockerObjectId : 0, at);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCfr + 2]++; }
        }

        // id 0: the last plan failed at a wall or has no known obstacle, what an earlier one met is not the reason
        static void CfrSaw(ulong sim, object head, ulong id, Vector3 at)
        {
            if (id == 0) { sCfrSight.Remove(sim); return; }
            if (sCfrSight.Count >= kAfcSims) sCfrSight.Clear();
            CfrSight g = new CfrSight();
            g.Head = head; g.Id = id; g.At = at;
            sCfrSight[sim] = g;
        }

        // AfcDeQueue: an order leaves the queue, whatever its end; null = no failed plan of this order with a known obstacle
        static CfrSight CfrTake(ulong sim, object head)
        {
            CfrSight g;
            if (sCfrSight.Count == 0 || !sCfrSight.TryGetValue(sim, out g)) return null;
            sCfrSight.Remove(sim);
            return g.Head == head ? g : null;
        }

        // AfcDeQueue (AutonomyFailCooldown.cs): this failure started the block of r, of dr (every target), or of both
        static void CfrStart(Sim a, CfrSight g, IGameObject t, AfcRow r, AfcDefRow dr)
        {
            try
            {
                if (r != null) r.Note = CfrNoteOf(a, t, g, r.Again && r.Note != null && r.Note.RoomUsed);
                if (dr != null) dr.Note = CfrNoteOf(a, t, g, dr.Again && dr.Note != null && dr.Note.RoomUsed);
                if (g != null && CfrNeed(t)) PatchCounters()[kCfr + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCfr + 2]++; }
        }

        static CfrNote CfrNoteOf(Sim a, IGameObject t, CfrSight g, bool roomUsed)
        {
            CfrNote n = new CfrNote();
            if (g != null) { n.Blocker = g.Id; n.X = g.At.x; n.Y = g.At.y; n.Z = g.At.z; }
            Lot l = t.LotCurrent, at = a.LotCurrent;
            n.TargetLot = l != null ? l.LotId : 0;
            n.Doors = CfrDoors(l);
            n.Seen = RmStamp(l, 0);
            n.Lot = at != null ? at.LotId : 0;
            n.Room = a.RoomId;
            n.RoomUsed = roomUsed;
            return n;
        }

        static long CfrDoors(Lot l)
        {
            long sum = 0;
            if (l == null) return sum;
            foreach (CommonDoor d in l.GetObjects<CommonDoor>())
            {
                Vector3 p = d.Position;
                sum = unchecked(sum + CfrNote.Door(d.ObjectId.Value, p.x, p.y, p.z, (int)d.LockType, d.LockOwner != null ? d.LockOwner.SimDescriptionId : 0, d.OneWayRoomDestinationId,
                    d.LockType == CommonDoor.tLock.OwnerList ? d.OwnerList : null));
            }
            return sum;
        }

        static int CfrWhy(Sim s, CfrNote n)
        {
            if (n == null) return CfrNote.kStays;
            Lot at = s.LotCurrent, l = n.TargetLot != 0 ? LotManager.GetLot(n.TargetLot) : null;
            long doors = n.Doors, version = RmStamp(l, 0);
            if (version != n.Seen)  // the doors are read only then, not at every offer
            {
                doors = CfrDoors(l);
                if (doors == n.Doors) n.Seen = version;
            }
            return n.Why(n.Blocker != 0 && CfrGone(n.Blocker, new Vector3(n.X, n.Y, n.Z)), doors, at != null ? at.LotId : 0, s.RoomId);
        }

        // AfcRefuse: the offer is about to be refused; true = let it through
        static bool CfrFree(Sim s, IGameObject t, Type def, AfcRow r, List<AfcDefRow> drows, long now)
        {
            int[] c = PatchCounters();
            try
            {
                if (CfrSync()) { c[kCfr + 1]++; CfrLog("build/buy: all blocks dropped"); return true; }
                if (!CfrNeed(t)) return false;
                AfcDefRow dr = drows != null ? AfcDefFind(drows, def) : null;
                bool one = r != null && r.Cooling(now, AfcLen()), all = dr != null && dr.Cooling(now, AfcLen());
                int a = one ? CfrWhy(s, r.Note) : CfrNote.kStays, b = all ? CfrWhy(s, dr.Note) : CfrNote.kStays;
                if (one && a == CfrNote.kStays || all && b == CfrNote.kStays) return false;  // both must have lost their reason
                if (!ShortcutOn("coolfree")) { c[kCfr]++; return false; }
                if (one) { r.Retry(now); if (a == CfrNote.kRoom) r.Note.RoomUsed = true; }
                if (all) { dr.Retry(now); if (b == CfrNote.kRoom) dr.Note.RoomUsed = true; }
                int why = one ? a : b;
                c[kCfr + 1]++;
                if (why == CfrNote.kDoors) c[kCfr + 4]++;
                if (why == CfrNote.kRoom) c[kCfr + 5]++;
                CfrLog(s.FullName + ", " + def.FullName + " on " + t.GetType().Name + " 0x" + t.ObjectId.Value.ToString("X") + ": one new try, " + CfrNote.Text(why));
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCfr + 2]++; return false; }
        }

        // ---- objfailmemo ----

        static int CfrObjFails() { return Instantiator.kObjFailMemoFails >= 1 && Instantiator.kObjFailMemoFails <= 100 ? Instantiator.kObjFailMemoFails : 2; }

        // OfmPlan: a failure of the pair was counted, fails so far
        static void CfrObjPlan(Sim sim, IGameObject t, InteractionDefinition d, RoutePlanResult res, int fails)
        {
            try
            {
                Vector3 at;
                bool known = CfrBlocker(sim, res, out at);
                CfrObjNote(sim.ObjectId.Value, t.ObjectId.Value, d != null ? d.GetType() : null, known ? res.mBlockerObjectId : 0, at, fails);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCfr + 2]++; }
        }

        static void CfrObjNote(ulong sim, ulong obj, Type def, ulong blocker, Vector3 at, int fails)
        {
            CfrObj was = sOfm.Tag(sim, obj) as CfrObj, n = new CfrObj();
            n.Blocker = blocker;
            n.At = at;
            n.Def = fails > 1 && (was == null || was.Def != def) ? null : def;  // null: more than one kind of order failed, all are refused
            sOfm.SetTag(sim, obj, n);
        }

        // OfmRefuse: the offer is about to be refused; true = let it through
        static bool CfrObjFree(Sim sim, IGameObject t, InteractionDefinition d, long now)
        {
            int[] c = PatchCounters();
            try
            {
                ulong sid = sim.ObjectId.Value, oid = t.ObjectId.Value;
                CfrObj n = sOfm.Tag(sid, oid) as CfrObj;
                if (n == null) return false;
                bool other = n.Def != null && d != null && d.GetType() != n.Def && CfrNeed(t);
                bool gone = !other && n.Blocker != 0 && CfrGone(n.Blocker, n.At);
                if (!other && !gone) return false;
                if (!ShortcutOn("coolfree")) { c[kCfr]++; return false; }
                c[kCfr + 1]++;
                if (gone)
                {
                    sOfm.Retry(sid, oid, CfrObjFails(), now);
                    CfrLog(sim.FullName + ", all orders on " + t.GetType().Name + " 0x" + oid.ToString("X") + ": one new try, " + CfrNote.Text(CfrNote.kBlocker));
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCfr + 2]++; return false; }
        }
    }
}
