using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The doorway rules of ReachAssist's near step (docs/624: s2410-s2418, proven in s2418), shared (docs/642, reachprop):
    //   - a door of the goal's room is its opening (from the door's routing slots), not its Position, and its outward
    //     normal runs from the goal through the door, not along the door's forward vector;
    //   - no ray crosses the door (the game's wall test counts the door itself): a line through the opening counts when
    //     its two legs, stopping kDoorGap short of the wall line, are clear (ReachAssistCore.DoorCross);
    //   - a door locked against the Sim stays a wall (the player's lock);
    //   - when the planner's one nearest place fails, places out through the doorways come first, then ring places.
    // Users: ReachAssist's near step (every policy: food, kitchen, carry, cheer, scare, fire, come-and-see); FireReach's
    // place test and tile pick (fireclip); and, behind reachdoor / reachdoorhh (default off), the older fixes' wall tests
    // and near plans: reachuse (RuStand, RuNearPlan), viewlenient (VlStand), socialreach (SrStand). Counters 8040-8059.
    public sealed class RaOpening
    {
        internal Vector3 C, N;       // centre on the wall line, normal away from the goal
        internal float Half;         // half width
        internal bool Locked;        // locked against the Sim (no Sim: any lock)
        internal int RoomA, RoomB;   // the door's two rooms
    }

    public static partial class Fixes
    {
        const int kRdOpen = 8040, kRdWould = 8041, kRdExempt = 8042, kRdRingPlans = 8043, kRdRingDoor = 8044, kRdRingWould = 8045,
            kRdUse = 8046, kRdView = 8047, kRdSocial = 8048, kRdFire = 8049, kRdFireDoor = 8050, kRdFireAssist = 8051,
            kRpComeSee = 8052, kRdErrors = 8053;
        // 8054-8059 spare
        static readonly string[] kRdSiteNames = { "reachuse", "viewlenient", "socialreach", "fireclip" };
        static readonly int[] kRdSiteCounters = { kRdUse, kRdView, kRdSocial, kRdFire };
        public const int kRdSiteUse = 0, kRdSiteView = 1, kRdSiteSocial = 2, kRdSiteFire = 3;
        static string sRdLast = "", sRdLastError = "";

        // one-entry cache of RdWall's openings: the same goal in the same tick (a near search asks many places)
        static List<RaOpening> sRdOps;
        static Vector3 sRdOpsGoal = Vector3.Invalid;
        static ulong sRdOpsSim;
        static long sRdOpsTick = -1;

        static void RdError(Exception e)
        {
            int n = ++PatchCounters()[kRdErrors];
            sRdLastError = "reachdoor: error: " + e.GetType().Name + ": " + e.Message;
            if (n <= 3) DiagLine(sRdLastError);
        }

        // The doors of room goalRoom on lot (the lot's other rooms and the outside on their far side), with their openings.
        static List<RaOpening> RaOpenings(Sim sim, Lot lot, Vector3 g, int goalRoom)
        {
            List<RaOpening> ops = new List<RaOpening>();
            if (lot == null || lot.IsWorldLot || !BuValid(g)) return ops;
            foreach (CommonDoor dr in lot.GetObjects<CommonDoor>())
            {
                if (dr == null || dr.HasBeenDestroyed) continue;
                int[] rc = dr.GetRoomConnections();
                if (rc == null || rc.Length < 2 || (rc[0] != goalRoom && rc[1] != goalRoom)) continue;
                RaOpening o = new RaOpening();
                if (!RaDoorOpening(dr, g, out o.C, out o.N, out o.Half)) continue;
                o.Locked = dr.LockType != CommonDoor.tLock.Anybody && (sim == null || !dr.IsAllowedThrough(sim));
                o.RoomA = rc[0]; o.RoomB = rc[1];
                ops.Add(o);
            }
            return ops;
        }

        // A door's opening: centre on the wall line, normal away from g, half width. From the door's routing slots (front
        // slot i and rear slot i face each other across the wall line, one lane each); without them the bounding-box
        // centre and ReachAssistCore.DoorOut (s2416: the door's Position is not the opening centre, it lay 1.1 m from a
        // Sim in a 1x1 closet).
        static bool RaDoorOpening(CommonDoor dr, Vector3 g, out Vector3 c, out Vector3 n, out float half)
        {
            c = Vector3.Invalid; n = Vector3.Invalid; half = ReachAssistCore.kDoorHalf;
            List<Vector3> mids = new List<Vector3>();
            Vector3 dir = Vector3.Zero;
            try
            {
                List<Slot> fs = dr.GetRoutingSlotsOnSide(CommonDoor.tSide.Front), bs = dr.GetRoutingSlotsOnSide(CommonDoor.tSide.Back);
                for (int i = 0; fs != null && bs != null && i < fs.Count && i < bs.Count; i++)
                {
                    Vector3 a = dr.GetPositionOfSlot(fs[i]), b = dr.GetPositionOfSlot(bs[i]);
                    if (!BuValid(a) || !BuValid(b) || BuFlat(a, b) < 0.1f) { mids.Clear(); break; }
                    mids.Add((a + b) * 0.5f);
                    dir = dir + (b - a);
                }
            }
            catch (Exception) { mids.Clear(); }
            float nx, nz;
            if (mids.Count > 0)
            {
                Vector3 sum = Vector3.Zero;
                foreach (Vector3 m in mids) sum = sum + m;
                c = sum * (1f / mids.Count);
                float l = (float)Math.Sqrt(dir.x * dir.x + dir.z * dir.z);
                if (l < 0.001f) return false;
                nx = dir.x / l; nz = dir.z / l;
                if (nx * (c.x - g.x) + nz * (c.z - g.z) < 0f) { nx = -nx; nz = -nz; }
                foreach (Vector3 m in mids)
                {
                    float lat = Math.Abs((m.x - c.x) * -nz + (m.z - c.z) * nx);
                    if (lat + ReachAssistCore.kDoorHalf > half) half = lat + ReachAssistCore.kDoorHalf;
                }
            }
            else
            {
                c = dr.CauseEffectTargetPosition;
                if (!BuValid(c)) return false;
                Vector3 fw = dr.ForwardVector;
                float[] o = ReachAssistCore.DoorOut(fw.x, fw.z, c.x - g.x, c.z - g.z);
                if (o == null) return false;
                nx = o[0]; nz = o[1];
            }
            n = new Vector3(nx, 0f, nz);
            return true;
        }

        // A wall on either short leg of ReachAssistCore.DoorCross (an empty leg: none).
        static bool RaLegWall(ulong lotId, float[] l, float goalY, float atY)
        {
            return (l[0] != l[2] || l[1] != l[3]) && RuWall(lotId, new Vector3(l[0], goalY, l[1]), new Vector3(l[2], goalY, l[3]))
                || (l[4] != l[6] || l[5] != l[7]) && RuWall(lotId, new Vector3(l[4], atY, l[5]), new Vector3(l[6], atY, l[7]));
        }

        // The straight line goal -> at passes through an opening not locked against the Sim, both legs clear.
        static bool RaThroughDoor(ulong lotId, Vector3 at, Vector3 g, List<RaOpening> ops)
        {
            if (ops == null) return false;
            float[] l = new float[8];
            foreach (RaOpening o in ops)
                if (!o.Locked && ReachAssistCore.DoorCross(g.x, g.z, at.x, at.z, o.C.x, o.C.z, o.N.x, o.N.z, o.Half, l) == ReachAssistCore.kDoorOk
                    && !RaLegWall(lotId, l, g.y, at.y)) return true;
            return false;
        }

        // A wall between `at` and the goal, the openings of the goal room's doors counting as no wall.
        static bool RaWallOpen(ulong lotId, Vector3 at, Vector3 g, List<RaOpening> ops)
        {
            return RuWall(lotId, at, g) && !RaThroughDoor(lotId, at, g, ops);
        }

        delegate bool RaPlaceAt(Vector3 at);

        // The near places of a goal when the planner's one nearest place failed: the doorways of the goal's room and the
        // points just outside them first (nearest to the Sim first among them), then places on rings min..max round the
        // goal (nearest to the Sim first); the first normal plan that ends there and passes `ok` wins. A ring place behind
        // a wall (openings counted as no wall) or, with goalRoomLocked, in another room is not tried; a door locked against
        // the Sim gives no places. Plans only. why: one line on what was tried.
        static Route RaPlacesPlan(Sim sim, Vector3 g, float min, float max, ulong lotId, bool safe, List<RaOpening> ops, bool goalRoomLocked, RaPlaceAt ok, out string why)
        {
            int goalRoom = World.GetRoomId(g);
            Lot lot = sim.LotCurrent;
            List<Vector3> door = new List<Vector3>(), ring = new List<Vector3>();
            int wall = 0, lockedOut = 0, other = 0, failed = 0, doors = 0;
            string doorWhy = "";
            if (ops != null)
                foreach (RaOpening o in ops)
                {
                    if (o.Locked) lockedOut++;
                    doors++;
                    doorWhy += (doorWhy.Length > 0 ? "; " : "") + "opening " + (o.C.x - g.x).ToString("0.00") + "," + (o.C.z - g.z).ToString("0.00")
                        + " out " + o.N.x.ToString("0.0") + "," + o.N.z.ToString("0.0") + " half " + o.Half.ToString("0.0") + ":";
                    foreach (float t in ReachAssistCore.kDoorSteps)
                    {
                        Vector3 v = o.C + o.N * t;
                        v.y = g.y;
                        float[] l = new float[8];
                        int cross = ReachAssistCore.DoorCross(g.x, g.z, v.x, v.z, o.C.x, o.C.z, o.N.x, o.N.z, o.Half, l);
                        int rv = World.GetRoomId(v);
                        bool roomOk = t < ReachAssistCore.kDoorOnLine || rv != goalRoom && (rv == o.RoomA || rv == o.RoomB);
                        int w = ReachAssistCore.DoorPlace(BuFlat(v, g), 0f, min, max, cross, roomOk, o.Locked,
                            cross == ReachAssistCore.kDoorOk && RaLegWall(lotId, l, g.y, v.y));
                        doorWhy += " " + t.ToString("0.0") + " m " + ReachAssistCore.DoorWhy(w) + " " + BuFlat(v, g).ToString("0.0");
                        if (w == ReachAssistCore.kDoorOk) door.Add(v);
                    }
                }
            foreach (float rad in ReachAssistCore.NearRadii(min, max))
                for (int k = 0; k < ReachAssistCore.kNearAngles; k++)
                {
                    double ang = k * 2.0 * Math.PI / ReachAssistCore.kNearAngles;
                    Vector3 v = new Vector3(g.x + rad * (float)Math.Cos(ang), g.y, g.z + rad * (float)Math.Sin(ang));
                    if (LotManager.GetLotAtPoint(v) != lot) continue;
                    bool w = RaWallOpen(lotId, v, g, ops), o = World.GetRoomId(v) != goalRoom;
                    if (!ReachAssistCore.NearPlaceOk(BuFlat(v, g), 0f, min, max, w, o, goalRoomLocked)) { if (w) wall++; else if (o && goalRoomLocked) lockedOut++; else other++; continue; }
                    ring.Add(v);
                }
            Vector3 from = sim.Position;
            Comparison<Vector3> near = delegate(Vector3 x, Vector3 y) { return BuFlat(x, from).CompareTo(BuFlat(y, from)); };
            door.Sort(near);
            ring.Sort(near);
            int nDoor = door.Count;
            door.AddRange(ring);
            for (int i = 0; i < door.Count && i < ReachAssistCore.kNearTries + nDoor; i++)
            {
                Route r = sim.CreateRoute();
                r.DoRouteFail = false;
                r.ExecutionFromNonSimTaskIsSafe = safe;
                RoutePlanResult pr = r.PlanToPointRadialRange(door[i], 0f, 0.3f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, lotId, null);
                if (!pr.Succeeded() || !BuValid(pr.mDestination)) { failed++; continue; }
                Vector3 d = pr.mDestination;
                if (!ReachAssistCore.NearPlaceOk(BuFlat(d, g), d.y - g.y, min, max, RaWallOpen(lotId, d, g, ops), World.GetRoomId(d) != goalRoom && !RaThroughDoor(lotId, d, g, ops), goalRoomLocked)
                    || !ok(d)) { failed++; continue; }
                why = i < nDoor ? "doorway place" : "ring place";
                return r;
            }
            why = "places " + door.Count + " (doorway places " + nDoor + " at " + doors + " doors [" + doorWhy + "]; ring places behind a wall " + wall + ", locked room " + lockedOut + ", other lot or reach " + other + "), plans failed " + failed;
            return null;
        }

        // reachdoor / reachdoorhh scope for a Sim (ReachAssistCore.Scope); no Sim: the Sims the player does not control.
        static int RdScope(Sim sim)
        {
            bool on = ShortcutOn("reachdoor"), hh = ShortcutOn("reachdoorhh");
            if (sim == null) return ReachAssistCore.Scope(true, false, on, hh);
            return ReachAssistCore.Scope(sim.IsHuman, false, on, hh);
        }

        // The older fixes' wall test (site: kRdSite*): the game's straight-line test, where reachdoor (reachdoorhh for
        // household and selected Sims) is in scope the goal room's door openings count as no wall. Off: "would" counted.
        static bool RdWall(int site, Sim sim, ulong lotId, Vector3 at, Vector3 goal)
        {
            if (!RuWall(lotId, at, goal)) return false;
            try
            {
                int scope = RdScope(sim);
                if (scope == HhSharedCore.kExempt || scope == HhSharedCore.kNone) return true;
                long now = SimClock.CurrentTicks;
                ulong who = sim != null ? sim.ObjectId.Value : 0UL;
                if (sRdOps == null || now != sRdOpsTick || who != sRdOpsSim || BuFlat(goal, sRdOpsGoal) > 0.01f || Math.Abs(goal.y - sRdOpsGoal.y) > 0.01f)
                {
                    sRdOps = RaOpenings(sim, LotManager.GetLotAtPoint(goal), goal, World.GetRoomId(goal));
                    sRdOpsTick = now; sRdOpsSim = who; sRdOpsGoal = goal;
                }
                int sight = ReachAssistCore.Sight(true, RaThroughDoor(lotId, at, goal, sRdOps), scope);
                int[] c = PatchCounters();
                if (sight == ReachAssistCore.kSightOpen) { c[kRdOpen]++; c[kRdSiteCounters[site]]++; sRdLast = kRdSiteNames[site] + ": a place through a door at " + BuAt(at) + " for the goal at " + BuAt(goal); }
                else if (sight == ReachAssistCore.kSightWould) c[kRdWould]++;
                return ReachAssistCore.SightWall(sight);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RdError(e); return true; }
        }

        // RuNearPlan's fallback (reachdoor in scope): the doorway and ring places of RaPlacesPlan, test = the caller's.
        static Route RdNearPlaces(Sim sim, Vector3 goal, float min, float max, ulong lotId, bool safe, RuStandAt test)
        {
            try
            {
                int scope = RdScope(sim);
                if (scope != HhSharedCore.kGo) { if (scope == HhSharedCore.kWould) PatchCounters()[kRdRingWould]++; else PatchCounters()[kRdExempt]++; return null; }
                if (lotId == 0UL || sim.LotCurrent == null || sim.LotCurrent.LotId != lotId) return null;
                int goalRoom = World.GetRoomId(goal);
                bool locked = goalRoom != sim.RoomId && HhDoorLockedAgainst(sim, sim.LotCurrent, goalRoom);
                string why;
                Route r = RaPlacesPlan(sim, goal, min, max, lotId, safe, RaOpenings(sim, sim.LotCurrent, goal, goalRoom), locked,
                    delegate(Vector3 at) { return test(at) == ReachUseCore.kStandOk; }, out why);
                int[] c = PatchCounters();
                if (r != null) { c[kRdRingPlans]++; if (why == "doorway place") c[kRdRingDoor]++; }
                sRdLast = BuWho(sim) + " " + sim.FullName + " near " + BuAt(goal) + ": " + (r != null ? why + " at " + BuAt(r.PlanResult.mDestination) : why);
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RdError(e); return null; }
        }

        static string RdCounters()
        {
            int[] c = PatchCounters();
            return "reachdoor: doors counted as openings " + c[kRdOpen] + " (reachuse " + c[kRdUse] + ", viewlenient " + c[kRdView] + ", socialreach " + c[kRdSocial]
                + ", fireclip " + c[kRdFire] + "), would " + c[kRdWould] + "; near plans to doorway or ring places " + c[kRdRingPlans] + " (doorway " + c[kRdRingDoor]
                + "), would " + c[kRdRingWould] + ", exempt " + c[kRdExempt] + "; fireclip through ReachAssist " + c[kRdFireAssist] + " (from a doorway " + c[kRdFireDoor]
                + "); reachprop come-and-see cases " + c[kRpComeSee] + "; errors " + c[kRdErrors] + (sRdLast.Length > 0 ? "; last: " + sRdLast : "")
                + (sRdLastError.Length > 0 ? "; " + sRdLastError : "");
        }

        // ReachPropCheck run: the shared doorway rules with controls (read-only). Bug case: a target in a small room whose
        // only good places lie through its open door (a 1x1 closet, a burning room): the older fixes' wall test counted the
        // door as a wall and their near plan tried one place. result: the counters (reachdoor, fire, come-and-see).
        public static object ReachPropCheck(string what)
        {
            if (what == "result") return RdCounters() + "; " + RaCounters();
            if (what != null && what.StartsWith("push "))
            {
                try { return RpComeSeePush(what.Substring(5)); }
                catch (ResetException) { throw; }
                catch (Exception e) { return "push: " + e.GetType().Name + ": " + e.Message; }
            }
            if (what != "run") return "reachprop <run|result|push <full name>>";
            bool on = ShortcutOn("reachdoor"), hh = ShortcutOn("reachdoorhh"), rp = ShortcutOn("reachprop");
            float[] l = new float[8];
            // a 1 m door on the wall line z = 0, goal 0.5 m inside (z = -0.5), places outside
            bool door = ReachAssistCore.DoorCross(0f, -0.5f, 0f, 1f, 0f, 0f, 0f, 1f, 0.5f, l) == ReachAssistCore.kDoorOk
                && ReachAssistCore.Sight(true, true, HhSharedCore.kGo) == ReachAssistCore.kSightOpen && !ReachAssistCore.SightWall(ReachAssistCore.kSightOpen)
                && ReachAssistCore.DoorPlace(1.5f, 0f, 0.5f, 2.75f, ReachAssistCore.kDoorOk, true, false, false) == ReachAssistCore.kDoorOk;
            bool tasks = ReachAssistCore.Task("|ComeAndSeeComponent+ComeAndSee|Interaction`2|", "|Painting|", false, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskComeSee
                && !ReachAssistCore.Policy(ReachAssistCore.kTaskComeSee).ClipWalk && ReachAssistCore.Policy(ReachAssistCore.kTaskComeSee).SnapMax == 0f;
            bool ctl = ReachAssistCore.DoorCross(0f, -0.5f, 2f, 1f, 0f, 0f, 0f, 1f, 0.5f, l) == ReachAssistCore.kDoorMiss               // past the opening
                && ReachAssistCore.DoorPlace(1.5f, 0f, 0.5f, 2.75f, ReachAssistCore.kDoorOk, true, true, false) == ReachAssistCore.kDoorLocked  // the player's lock
                && ReachAssistCore.Sight(true, true, HhSharedCore.kWould) == ReachAssistCore.kSightWould && ReachAssistCore.SightWall(ReachAssistCore.kSightWould)
                && ReachAssistCore.Sight(true, false, HhSharedCore.kGo) == ReachAssistCore.kSightWall
                && ReachAssistCore.Task("|Sim+ComeAndSee|", "|Sim|", true, false, ReachUseCore.kNoKind, true) == ReachAssistCore.kTaskOther          // never a Sim
                && !ReachAssistCore.Policy(ReachAssistCore.Task("|Crib+PutCarriedChildInCrib|", "|CribCheap|", false, true, ReachUseCore.kNoKind, true)).ClipWalk;  // never into a crib (reachplay: no clip walk)
            return "reachprop check (reachdoor " + (on ? "on" : "off") + ", reachdoorhh " + (hh ? "on" : "off") + ", reachprop " + (rp ? "on" : "off") + "): a door of the goal's room is an opening=" + door
                + ", come-and-see through ReachAssist (no clip, no snap)=" + tasks + "; control: past the opening, a locked door, switch off, a real wall, a Sim or crib target kept=" + ctl
                + "; verdict: " + GlVerdict(on && hh && rp, door && tasks, ctl, true) + "; " + RdCounters();
        }

        // push <full name> (forced repro proven-closet, harness only): EA offers ComeAndSee only to autonomy (no pie entry,
        // s2442), so the repro queues it here as the Sim's own pick on the stereo of its home lot that stands indoors
        // (the closet's), after the game's own Test. Same path as reachplay's RpPush (post/reachplay-1206).
        static string RpComeSeePush(string name)
        {
            Sim s = null;
            foreach (Sim x in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (x.FullName == name) { s = x; break; }
            if (s == null || s.LotHome == null) return "no Sim " + name + " with a home lot";
            Sims3.Gameplay.Objects.Electronics.Stereo st = null;
            foreach (Sims3.Gameplay.Objects.Electronics.Stereo x in s.LotHome.GetObjects<Sims3.Gameplay.Objects.Electronics.Stereo>()) if (st == null || (st.RoomId == 0 && x.RoomId != 0)) st = x;
            if (st == null) return "no stereo on " + name + "'s lot";
            Sims3.Gameplay.ObjectComponents.ComeAndSeeComponent cs = st.ComeAndSee;
            string head = "comeandsee " + st.GetType().Name + " room " + st.RoomId + " (" + (cs == null ? "no come-and-see component" : "come-and-see " + cs.ComeAndSeeType + ", reacted " + cs.SimsReacted.Contains(s)) + ")";
            InteractionDefinition def = Sims3.Gameplay.ObjectComponents.ComeAndSeeComponent.ComeAndSee.Singleton;
            if (def == null) return head + ": no definition";
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, st), s, pr, true, true);
            GreyedOutTooltipCallback cb = null;
            if (!InteractionDefinitionUtilities.IsPass(def.Test(ref p, ref cb))) return head + ": refused by the game's Test";
            InteractionInstance ii = def.CreateInstance(st, s, pr, true, true);
            return head + (ii != null && s.InteractionQueue.Add(ii) ? ": queued" : ": not queued");
        }
    }
}
