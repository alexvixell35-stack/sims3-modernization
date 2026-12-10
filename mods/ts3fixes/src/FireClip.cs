using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.FireFightingObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fireclip / firecliphh (docs/629, default off). A player's report: in a house fire the firefighter stood by his truck
    // and never put the fire out; the two burning bedrooms were full of fire and furniture. A player's own log of a fire:
    // 306 failed put-out plans of 5 household Sims, every one FailedBecauseNoDestinationSpecified ("nodes 0 in 0 plans").
    //
    // [verified, decompiled] Fire.PlanRouteToExtinguish plans PlanToPointRadialRange 0.5-2.5 m from the tile, goals only
    // in the tile's room, CheckForFootprintsNearGoals on; on failure once more 0-2.5 m with that one tile ignored. Every
    // other burning tile and every piece of furniture still covers the goals, so in a burning room the planner gets no
    // goal at all (planner status 6 = NoDestinationSpecified, set before any search, docs/11 Q1). ExtinguishBase.RemoveFire
    // tries every tile of the lot that way, and with none left the put-out ends false: the fire department's situation
    // counts it as "can't reach" (six of them and it leaves, the fires are removed), a household Sim stands outside.
    // reachuse (ReachUse.cs, NPCs on) answers such a plan with a normal plan to a place within 4 m with no wall between,
    // from the Sim's own lot only; in a burning room there is none (every such place is in the room), so it keeps EA's.
    //
    // Fix, after a RemoveFire that ended false because no plan to any tile succeeded (or the walk stopped short of reach),
    // with no exit reason on the Sim and no burning Sim waiting for help (FireClipCore.IsCase):
    //   0. the tile: by straight distance as EA, but the first one with a normal plan to a place in reach from ANY room
    //      wins (FcpPickTile): with the room's entry on fire that is the tile at the door, sprayed from the doorway side
    //      (EA's room filter excludes exactly those places). As tiles go out their cells free up and EA's own plans
    //      reach the next ones, so the room is cleared from the door inward, one tile at a time with EA's put-out;
    //   1-6. the reach steps under the fire policy (FireReach.cs, through ReachAssist with policy kTaskFire, docs/642):
    //      a normal walk as close as the game routes (10 m), the grace (kClipGraceMinutes, counted from the failed plan),
    //      a normal place in EA's reach (2.5 m; the goal repair, then the doorways of the tile's room and the rings round
    //      the tile), a walk through furniture and fire footprints (PassThroughObjects, goal footprint check off, walls
    //      kept) in the tile's room, last a snap of at most 1.5 m (never through a wall, never into a room the player locked, faded when seen; household
    //      Sims only unseen at both points). Places are never on a burning tile, never across a wall; with the room locked
    //      by the player against the Sim, only places inside it (no spraying through that door);
    //   7. else the game's failure, and this Sim leaves that tile to the game for kFcpCoolMin sim-minutes.
    // The chosen plan is handed to EA's RemoveFire through reachuse's plan hook (RuFireHook): EA walks it and plays its own
    // put-out (Enter, Low / Extinguish, timed loop of Fire.TimeToExtinguish, ExtinguishFire, the put-out event).
    // ReactToFire's own plan to the fire has the same room filter: FcrPlanHook (below) repairs it without clipping.
    // Exit reasons: the fire's own ReactToFire push (FireSource.FireReaction, a hidden Fire-level reaction queued on every
    // Sim in range) can outrank the put-out and leave HigherPriorityNext on the Sim; that alone does not end the case
    // (FireClipCore.FireReactOnly): on, those ReactToFire entries leave the queue as EA's FireExit removes them and the
    // put-out goes on. A player's cancel, a script cancel or any other outranking interaction keeps the game's end.
    // Scope: fireclip = Sims the player does not control (fire department, NPC helpers), firecliphh = household and
    // selected Sims, gated by fireclip. Off: counted as "would". Counters 7960-7979, 8980-8981 (FireClipCheck).
    public static partial class Fixes
    {
        const int kFcpCases = 7960, kFcpWould = 7961, kFcpExempt = 7962, kFcpNear = 7963, kFcpPlace = 7964, kFcpClipRoom = 7965, kFcpClipAny = 7966,
            kFcpClipSeen = 7967, kFcpSnap = 7968, kFcpSnapFaded = 7969, kFcpGaveUp = 7970, kFcpPutOut = 7971, kFcpErrors = 7972, kFcpStalled = 7973,
            kFcpDoorway = 7974, kFcpAdvance = 7975, kFcpRoomsCleared = 7976, kFcrRepaired = 7977, kFcrWould = 7978, kFcrKept = 7979,
            kFcpReactOnly = 8980, kFcpReactReleased = 8981;  // exit reason only from the fire's ReactToFire push: seen at a case test / released (on)
        const float kFcpNearMax = 10f;    // the first, normal walk: nearest reachable place this close to the tile
        const float kFcpSnapMaxM = 1.5f;  // the last-resort snap moves the Sim at most this far
        const float kFcpSlack = 0.25f;    // a place this much past EA's reach still counts
        const float kFcpMaxDy = 1.5f;     // half a storey: the tile's level
        const float kFcpCoolMin = 10f;    // a tile the fix gave up on is the game's for this long (per Sim)
        const int kFcpMaxMaps = 64;
        const int kFcpPickTries = 12;     // tiles tried for a doorway-side plan (sync plans, after EA failed)

        static readonly FieldInfo sFcpCur = typeof(ExtinguishBase).GetField("mCurrentExtinguishable", kInstAll);
        static readonly FieldInfo sFcpMaxF = typeof(Fire).GetField("kMaxExtinguishDistance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sFcpMinF = typeof(Fire).GetField("kMinExtinguishDistance", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly Dictionary<ulong, int[]> sFcpPlans = new Dictionary<ulong, int[]>();     // Sim id -> {plans ok, failed} while its RemoveFire runs
        static readonly Dictionary<ulong, KeyValuePair<Fire, Route>> sFcpArmed = new Dictionary<ulong, KeyValuePair<Fire, Route>>();  // Sim id -> the plan EA gets next
        static readonly Dictionary<ulong, int> sFcpUsed = new Dictionary<ulong, int>();          // put-out interaction id -> fallbacks
        static readonly Dictionary<ulong, long> sFcpCool = new Dictionary<ulong, long>();        // Sim id ^ tile id -> ticks of the give-up
        static readonly LineCapCore sFcpCap = new LineCapCore(20, 60000, 300);
        static readonly string[] kFcpStepNames = { "normal place", "clip walk in the tile's room", "clip walk", "snap", "gave up" };
        static readonly Dictionary<int, int> sFcpRoomPutOut = new Dictionary<int, int>();   // room id -> tiles put out after a fallback (this lot visit)
        static string sFcpLast = "", sFcpLastError = "", sFcpRooms = "";
        static bool sFcpHooked;

        static void ApplyFireClip()
        {
            // called from ApplyTuned: the package tuning is set there
            if (sFcpHooked || !Instantiator.kFireClip) return;  // default off: no hook (firecliphh is gated by fireclip)
            sFcpHooked = true;
            if (sFcpCur == null) { AppliedLog().Add("fireclip: ExtinguishBase.mCurrentExtinguishable not found, not patched"); return; }
            World.OnWorldQuitEventHandler += delegate { sFcpPlans.Clear(); sFcpArmed.Clear(); sFcpUsed.Clear(); sFcpCool.Clear(); sFcpRoomPutOut.Clear(); };
            TunedLog("kFireClip", Patch(typeof(ExtinguishBase), "RemoveFire", new Type[] { typeof(Lot), typeof(bool) }, typeof(FcpRemoveHook), "RemoveHook", "RemoveOrig"), "fireclip hook");
            TunedLog("kFireClip", Patch(typeof(FireSource.ReactToFire), "PlanToNearestFire", new Type[] { typeof(Route) }, typeof(FcrPlanHook), "PlanHook", "PlanOrig"), "fireclip react hook");
        }

        static float FcpMax() { object v = sFcpMaxF != null ? sFcpMaxF.GetValue(null) : null; return v is float && (float)v > 0f ? (float)v : 2.5f; }
        static float FcpMin() { object v = sFcpMinF != null ? sFcpMinF.GetValue(null) : null; return v is float && (float)v >= 0f ? (float)v : 0.5f; }

        static void FcpError(Exception e)
        {
            int n = ++PatchCounters()[kFcpErrors];
            sFcpLastError = "fireclip: error: " + e.GetType().Name + ": " + e.Message;
            if (n <= 3) DiagLine(sFcpLastError);
        }

        static void FcpLine(string text)
        {
            sFcpLast = text;
            if (sFcpCap.Take(System.Environment.TickCount)) DiagLine("fireclip: " + text);
        }

        // reachuse's plan hook (RuFireHook) asks first: the plan this fix chose for this Sim and tile, once.
        static Route FcpTakeArmed(Fire fire, Sim actor)
        {
            if (sFcpArmed.Count == 0 || actor == null) return null;
            KeyValuePair<Fire, Route> a;
            if (!sFcpArmed.TryGetValue(actor.ObjectId.Value, out a) || a.Key != fire) return null;
            sFcpArmed.Remove(actor.ObjectId.Value);
            return a.Value;
        }

        // reachuse's plan hook tells: one plan to a tile answered for this Sim (EA's, or reachuse's in its place).
        static void FcpPlanSeen(Sim actor, Route r)
        {
            if (sFcpPlans.Count == 0 || actor == null) return;
            int[] p;
            if (sFcpPlans.TryGetValue(actor.ObjectId.Value, out p)) p[r != null && r.PlanResult.Succeeded() ? 0 : 1]++;
        }

        static bool FcpOnFireTile(Fire[] fires, Vector3 p)
        {
            LotLocation a = LotLocation.Invalid;
            if (World.GetLotLocation(p, ref a) == 0UL) return false;
            foreach (Fire f in fires)
            {
                if (f == null || f.HasBeenDestroyed) continue;
                LotLocation b = LotLocation.Invalid;
                World.GetLotLocation(f.Position, ref b);
                if (a == b) return true;
            }
            return false;
        }

        // A place to spray from: in reach, the tile's level, not a burning tile, no wall between; the openings of the tile
        // room's doors (ops, ReachDoor.cs) are no wall, so the doorway side of the room counts (s2416: the game's wall
        // test counts the door itself).
        static bool FcpPlaceOk(Lot lot, Fire[] fires, Fire fire, Vector3 at, float max, List<RaOpening> ops)
        {
            if (!BuValid(at)) return false;
            Vector3 g = fire.Position;
            return FireClipCore.PlaceOk(BuFlat(at, g), at.y - g.y, max, kFcpSlack, kFcpMaxDy, FcpOnFireTile(fires, at), RaWallOpen(lot.LotId, at, g, ops));
        }


        // The tile to work on: EA tries tiles by straight distance and only in each tile's own room, so with the room's
        // entry on fire it finds none. Here the tiles go by straight distance too, but the first one with a normal plan
        // to a place in reach from any room wins (the tile at the door, from the doorway side): the room is cleared from
        // the door inward, one tile at a time with EA's put-out. None such: the nearest tile (for the clip steps).
        static Fire FcpPickTile(Lot lot, Sim actor, float min, float max, out bool roomLocked)
        {
            roomLocked = false;
            List<Fire> tiles = new List<Fire>();
            foreach (Fire f in lot.GetObjects<Fire>())
                if (f != null && !f.HasBeenDestroyed && f.CanExtinguish()) tiles.Add(f);
            if (tiles.Count == 0) return null;
            Vector3 at = actor.Position;
            tiles.Sort(delegate(Fire x, Fire y) { return FcpOrder(x, at).CompareTo(FcpOrder(y, at)); });
            Fire[] all = lot.GetObjects<Fire>();
            for (int i = 0; i < tiles.Count && i < kFcpPickTries; i++)
            {
                FireReachPolicy p = new FireReachPolicy();
                p.Lot = lot; p.Fire = tiles[i]; p.Min = min; p.Max = max;
                p.RoomLocked = HhDoorLockedAgainst(actor, lot, tiles[i].RoomId);
                p.Ops = RaOpenings(actor, lot, tiles[i].Position, tiles[i].RoomId);
                if (FrPlan(actor, p, all) != null) { roomLocked = p.RoomLocked; return tiles[i]; }
            }
            roomLocked = HhDoorLockedAgainst(actor, lot, tiles[0].RoomId);
            return tiles[0];
        }

        static float FcpOrder(Fire f, Vector3 at) { return BuFlat(f.Position, at) + Math.Abs(f.Position.y - at.y) * 4f; }  // the Sim's level first

        // After a tile went out through a fallback: doorway (sprayed from outside the tile's room) and room tallies.
        static void FcpAfterPutOut(Sim actor, Lot lot, Fire fire, int room, Vector3 tile)
        {
            int[] c = PatchCounters();
            c[kFcpPutOut]++;
            if (World.GetRoomId(actor.Position) != room) c[kFcpDoorway]++;
            int n;
            sFcpRoomPutOut.TryGetValue(room, out n);
            if (sFcpRoomPutOut.Count >= kFcpMaxMaps) sFcpRoomPutOut.Clear();
            sFcpRoomPutOut[room] = n + 1;
            foreach (Fire f in lot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed && f.RoomId == room) return;
            c[kFcpRoomsCleared]++;
            sFcpRooms = "room " + room + ": " + (n + 1) + " tiles after fallbacks" + (sFcpRooms.Length > 0 ? "; " + sFcpRooms : "");
            if (sFcpRooms.Length > 200) sFcpRooms = sFcpRooms.Substring(0, 200);
            sFcpRoomPutOut.Remove(room);
        }

        // FireClipCore.FireReactOnly on the Sim's queue: the head is the put-out (ExtinguishBase), the only exit reason is
        // HigherPriorityNext, and every queued interaction that outranks the put-out is a ReactToFire for a fire on `lot`.
        static bool FcpFireReactOnly(Sim actor, Lot lot)
        {
            Sims3.Gameplay.ActorSystems.InteractionQueue q = actor.InteractionQueue;
            InteractionInstance head = q != null ? q.GetHeadInteraction() : null;
            if (!(head is ExtinguishBase)) return false;
            InteractionPriority p = head.GetPriority();
            int outranking = 0, react = 0;
            foreach (InteractionInstance e in q.InteractionList)
            {
                if (e == null || e == head || e.GetPriority().CompareTo(p) <= 0) continue;
                outranking++;
                IGameObject t = e.Target;
                if (e is FireSource.ReactToFire && t != null && t.LotCurrent == lot) react++;
            }
            bool cancelledOtherwise = head.Cancelled && head.CancelledReason != ExitReason.HigherPriorityNext;
            return FireClipCore.FireReactOnly(actor.OnlyHasExitReason(ExitReason.HigherPriorityNext), cancelledOtherwise, outranking, react);
        }

        // On (the Sim's case went): those ReactToFire entries leave the queue (as EA's FireExit removes them) and the
        // put-out keeps running. False (keep the game's end) when the queue changed in between.
        static bool FcpFireReactRelease(Sim actor, Lot lot)
        {
            if (!FcpFireReactOnly(actor, lot)) return false;
            Sims3.Gameplay.ActorSystems.InteractionQueue q = actor.InteractionQueue;
            InteractionInstance head = q.GetHeadInteraction();
            InteractionPriority p = head.GetPriority();
            List<InteractionInstance> drop = new List<InteractionInstance>();
            foreach (InteractionInstance e in q.InteractionList)
                if (e != null && e != head && e.GetPriority().CompareTo(p) > 0) drop.Add(e);
            foreach (InteractionInstance e in drop) q.RemoveInteractionByRef(e);
            head.Cancelled = false;
            head.CancelledReason = ExitReason.None;
            actor.RemoveExitReason(ExitReason.HigherPriorityNext);
            PatchCounters()[kFcpReactReleased]++;
            return true;
        }

        // The reach steps' stop test: the Sim is gone or has an exit reason, except one only from the fire's reaction
        // push on this lot, which is released (the case already went: the switch is on for this Sim).
        static bool FcpMustStop(Sim actor, Lot lot)
        {
            if (actor.HasBeenDestroyed) return true;
            if (!actor.HasExitReason()) return false;
            return !FcpFireReactRelease(actor, lot);
        }

        static bool FcpBurningSimWaiting(Lot lot)
        {
            List<Sim> s = lot.GetObjects<Sim>(FirefighterSituation.IsSimOnFireAndNotBeingHelped);
            return s != null && s.Count > 0;
        }

        // After a RemoveFire that ended false. Null: the game's result stays. Otherwise the tile, with `route` the plan
        // EA's RemoveFire gets for it. Walks and waits (the Sim's own interaction task).
        static Fire FcpFallback(InteractionInstance ii, Sim actor, Lot lot, int[] plans, out Route route)
        {
            route = null;
            if (lot == null || lot.IsWorldLot || actor.HasBeenDestroyed || actor.SimDescription == null || !actor.SimDescription.IsHuman) return null;
            Fire cur = sFcpCur.GetValue(ii) as Fire;
            float max = FcpMax(), min = FcpMin();
            bool stalled = plans[0] > 0 && cur != null && !cur.HasBeenDestroyed && BuFlat(actor.Position, cur.Position) > max + kFcpSlack;
            bool reactOnly = actor.HasExitReason() && FcpFireReactOnly(actor, lot);
            if (!FireClipCore.IsCase(false, plans[0], plans[1], actor.HasExitReason() && !reactOnly, FcpBurningSimWaiting(lot), stalled)) return null;
            int[] c = PatchCounters();
            c[kFcpCases]++;
            if (stalled) c[kFcpStalled]++;
            if (reactOnly) c[kFcpReactOnly]++;
            int d = FireClipCore.Decide(true, IsPlayerSim(actor), ShortcutOn("fireclip"), ShortcutOn("firecliphh"));
            if (d == FireClipCore.kWould) { c[kFcpWould]++; return null; }
            if (d != FireClipCore.kGo) { c[kFcpExempt]++; return null; }
            if (reactOnly && !FcpFireReactRelease(actor, lot)) return null;
            int used;
            sFcpUsed.TryGetValue(ii.Id, out used);
            if (!FireClipCore.UnderCap(used)) { c[kFcpExempt]++; return null; }
            if (sFcpUsed.Count >= kFcpMaxMaps) sFcpUsed.Clear();
            sFcpUsed[ii.Id] = used + 1;

            bool roomLocked = false;
            Fire fire = stalled ? cur : FcpPickTile(lot, actor, min, max, out roomLocked);
            if (fire == null) { c[kFcpExempt]++; return null; }
            if (stalled) roomLocked = HhDoorLockedAgainst(actor, lot, fire.RoomId);
            ulong coolKey = actor.ObjectId.Value ^ fire.ObjectId.Value;
            long last;
            if (sFcpCool.TryGetValue(coolKey, out last) && SimClock.CurrentTicks - last < SimClock.ConvertToTicks(kFcpCoolMin, TimeUnit.Minutes)) { c[kFcpExempt]++; return null; }
            string head = BuWho(actor) + " " + actor.FullName + " -> fire at " + BuAt(fire.Position) + (stalled ? " (walk stopped short)" : " (no plan to any tile)");

            // fire policy for the reach steps (FireReach.cs: one adapter, to be pointed at the shared ReachAssist)
            FireReachPolicy pol = new FireReachPolicy();
            pol.Lot = lot; pol.Fire = fire; pol.Min = min; pol.Max = max; pol.NearMax = kFcpNearMax; pol.SnapMaxM = kFcpSnapMaxM;
            pol.Slack = kFcpSlack; pol.MaxDy = kFcpMaxDy; pol.ClipOk = true; pol.SnapOk = true; pol.SnapUnseenOnly = IsPlayerSim(actor); pol.RoomLocked = roomLocked;
            pol.FailedAtMs = System.Environment.TickCount;
            pol.Ops = RaOpenings(actor, lot, fire.Position, fire.RoomId);
            int step;
            Route got = FireReachResolve(actor, pol, out step);
            if (step == FireClipCore.kStepGone) return null;  // exit reason, the Sim gone, or no tile left
            fire = pol.Fire;  // a tile put out during the walk or the grace is replaced by the nearest one
            if (pol.Walked) c[kFcpNear]++;
            if (got != null)
            {
                if (step == FireClipCore.kStepPlace) c[kFcpPlace]++;
                else if (FireClipCore.Clips(step)) { c[step == FireClipCore.kStepClipRoom ? kFcpClipRoom : kFcpClipAny]++; if (pol.Seen) c[kFcpClipSeen]++; }
                else if (step == FireClipCore.kStepSnap) { c[kFcpSnap]++; if (pol.Seen) c[kFcpSnapFaded]++; }
                FcpLine(head + ": " + kFcpStepNames[step] + " to " + BuAt(got.PlanResult.mDestination) + ", " + BuFlat(got.PlanResult.mDestination, fire.Position).ToString("0.0") + " m from the tile");
                route = got;
                return fire;
            }
            if (pol.SnapRefusedSeen) FcpLine(head + ": snap refused, the household Sim can be seen");
            c[kFcpGaveUp]++;
            if (sFcpCool.Count >= kFcpMaxMaps) sFcpCool.Clear();
            sFcpCool[coolKey] = SimClock.CurrentTicks;
            FcpLine(head + ": gave up (no place in reach, no clip walk, no snap within " + kFcpSnapMaxM.ToString("0.0") + " m), the game's failure");
            return null;
        }

        // `this` is the game's ExtinguishBase (Fire.Extinguish, a window's extinguish) at run time.
        public class FcpRemoveHook
        {
            public bool RemoveHook(Lot lot, bool checkForBurningSims)
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Sim actor = ii.InstanceActor as Sim;
                ulong id = actor != null ? actor.ObjectId.Value : 0UL;
                int[] plans = new int[2];
                if (id != 0UL) sFcpPlans[id] = plans;
                bool result;
                try { result = RemoveOrig(lot, checkForBurningSims); }
                finally { if (id != 0UL) sFcpPlans.Remove(id); }
                if (result && sFcpUsed.ContainsKey(ii.Id)) PatchCounters()[kFcpAdvance]++;  // EA's own plan worked after a fallback opened the way
                if (result || id == 0UL) return result;
                Fire fire = null;
                Route route = null;
                try { fire = FcpFallback(ii, actor, lot, plans, out route); }
                catch (ResetException) { throw; }
                catch (Exception e) { FcpError(e); fire = null; }
                if (fire == null || route == null) return result;
                sFcpArmed[id] = new KeyValuePair<Fire, Route>(fire, route);
                try
                {
                    int room = fire.RoomId;
                    Vector3 tile = fire.Position;
                    sFcpCur.SetValue(this, fire);  // EA's RemoveFire plans this tile first (reachuse's hook hands it our plan)
                    bool again = RemoveOrig(lot, checkForBurningSims);
                    if (again && fire.HasBeenDestroyed)
                    {
                        try { FcpAfterPutOut(actor, lot, fire, room, tile); }
                        catch (ResetException) { throw; }
                        catch (Exception e) { FcpError(e); }
                    }
                    return again;
                }
                finally { sFcpArmed.Remove(id); }
            }

            public bool RemoveOrig(Lot lot, bool checkForBurningSims) { return false; }  // receives ExtinguishBase.RemoveFire's original body
        }

        // ReactToFire (docs/629 §3a). [verified, decompiled] FireSource.ReactToFire.PlanToNearestFire plans 1.5-3 m from the
        // nearest tile in that tile's room, then 0-3 m with that tile ignored, same room. With the room's entry on fire it
        // has no goal; DoHumanReactions then skips the put-out push (TryToExtinguishFire) and the panic: the Sim stands,
        // the fire pushes ReactToFire again (the "ReactToFire ... NoDestinationSpecified" lines). Fix: the same ring in any
        // room (the doorway side), else the nearest place within 6 m; a normal plan, no clipping (a panicking Sim never
        // walks through a burning room). Off: counted as would.
        public class FcrPlanHook
        {
            public IGameObject PlanHook(Route r)
            {
                IGameObject t = PlanOrig(r);
                try { FcrRepair((InteractionInstance)(object)this, r, t); }
                catch (ResetException) { throw; }
                catch (Exception e) { FcpError(e); }
                return t;
            }

            public IGameObject PlanOrig(Route r) { return null; }  // receives FireSource.ReactToFire.PlanToNearestFire's original body
        }

        static void FcrRepair(InteractionInstance ii, Route r, IGameObject t)
        {
            if (r == null || t == null || r.PlanResult.Succeeded()) return;
            Sim actor = ii.InstanceActor as Sim;
            Lot lot = t.LotCurrent;
            if (actor == null || actor.HasBeenDestroyed || actor.SimDescription == null || !actor.SimDescription.IsHuman || lot == null || lot.IsWorldLot) return;
            int[] c = PatchCounters();
            int d = FireClipCore.Decide(true, IsPlayerSim(actor), ShortcutOn("fireclip"), ShortcutOn("firecliphh"));
            if (d == FireClipCore.kWould) { c[kFcrWould]++; return; }
            if (d != FireClipCore.kGo) return;
            if (HhDoorLockedAgainst(actor, lot, t.RoomId) && !LotManager.RoomIdIsOutside(actor.RoomId) && actor.RoomId != t.RoomId) { c[kFcrKept]++; return; }
            if (r.PlanToPointRadialRange(t.Position, 1.5f, 3f, RouteDistancePreference.NoPreference, RouteOrientationPreference.TowardsObject, lot.LotId, null).Succeeded()
                || r.PlanToPointRadialRange(t.Position, 0f, 6f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, lot.LotId, null).Succeeded())
                c[kFcrRepaired]++;
            else c[kFcrKept]++;
        }

        public static object FireClipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                float px, pz, moved;
                bool ok = FireClipCore.IsCase(false, 0, 3, false, false, false)
                    && !FireClipCore.IsCase(false, 0, 0, false, false, false)    // control: no plan was asked
                    && !FireClipCore.IsCase(false, 0, 3, true, false, false)     // control: exit reason
                    && !FireClipCore.IsCase(false, 0, 3, false, true, false)     // control: a burning Sim waits
                    && FireClipCore.FireReactOnly(true, false, 1, 1) && !FireClipCore.FireReactOnly(true, false, 2, 1)  // control: another outranking order
                    && !FireClipCore.FireReactOnly(false, false, 1, 1)           // control: a cancel besides
                    && FireClipCore.Decide(true, true, true, true) == FireClipCore.kGo && FireClipCore.Decide(true, true, true, false) == FireClipCore.kExempt
                    && FireClipCore.Decide(true, true, false, true) == FireClipCore.kWould  // control: firecliphh gated by fireclip
                    && FireClipCore.SnapPoint(3.5f, 0f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out moved) && Math.Abs(px - 2.25f) < 0.01f
                    && !FireClipCore.SnapPoint(5f, 0f, 0f, 0f, 2.25f, 1.5f, out px, out pz, out moved);  // control: too far
                return "FireClipCheck run: rules " + (ok ? "ok" : "WRONG") + ", handles " + (sFcpCur != null && sFcpMaxF != null && sFcpMinF != null ? "ok" : "MISSING")
                    + ", reach " + FcpMax().ToString("0.0") + " m, grace " + HhGraceMs() + " ms, live " + CkLive("fireclip");
            }
            return "FireClipCheck result: cases " + c[kFcpCases] + " (walk stopped short " + c[kFcpStalled] + "), would " + c[kFcpWould] + ", exempt " + c[kFcpExempt]
                + ", near walks " + c[kFcpNear] + ", normal place " + c[kFcpPlace] + ", clip walks " + (c[kFcpClipRoom] + c[kFcpClipAny]) + " (room " + c[kFcpClipRoom]
                + ", any " + c[kFcpClipAny] + ", seen " + c[kFcpClipSeen] + "), snaps " + c[kFcpSnap] + " (faded " + c[kFcpSnapFaded] + "), gave up " + c[kFcpGaveUp]
                + ", put out after " + c[kFcpPutOut] + " (from the doorway side " + c[kFcpDoorway] + "), advances into the room " + c[kFcpAdvance]
                + ", rooms cleared " + c[kFcpRoomsCleared] + ", react-only exit " + c[kFcpReactOnly] + " (released " + c[kFcpReactReleased] + ")" + (sFcpRooms.Length > 0 ? " (" + sFcpRooms + ")" : "") + "; react plans repaired " + c[kFcrRepaired] + ", would " + c[kFcrWould] + ", kept " + c[kFcrKept] + ", errors " + c[kFcpErrors] + "; last: " + sFcpLast + (sFcpLastError.Length > 0 ? "; " + sFcpLastError : "");
        }
    }
}
