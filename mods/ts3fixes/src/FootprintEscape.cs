using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // footprintescape / footprintescapehh (tunings kFootprintEscape / kFootprintEscapeHousehold, default off; docs/660 §7).
    // A Sim that stands inside a live object's Sim-blocking footprint (a step piece or decor put round him, a snap or a
    // reset onto a counter tile) fails every plan with FailedBecauseNoPathToDestination and that object's footprint key as
    // the blocker, even a plan to his own spot. EA's DoRoute answers each failure with the route-fail behaviour; the game's
    // own stuck check (and unstuck, Unstuck.cs) look only after many sim-minutes.
    // Fix, the first step of BlockedUse.cs's failed-plan chain (RouteBlocked): the blocker key decoded with BlockerOwner
    // (the key or its complement, GhostFootprint.cs) names a live object one of whose footprints holds the Sim's position,
    // and a plan to a spot within 1 m of him fails too. Then he stands the shared grace (HhGraceMs, 2-3 s) and the route is
    // planned again: a plan is walked as it is. Another no-path plan: a short step route with only that object ignored
    // (Route.AddObjectToIgnoreForRoute on the step alone; walls, doors, locks and Sims still block) to the nearest spot just
    // outside its footprints, at most 1.5 m away, on no Sim and in no crib (up to 8 candidate spots planned, nearest first).
    // The step is walked, then EA plans the route again with nothing ignored and walks it when it has a plan. The route's
    // destination is its own: the player's target never changes, nothing is teleported. Never ignored: Sims, cribs, the route's
    // or the running interaction's target (except a sleep's own bed or tent, docs/2245), and portals other than floor pieces
    // (doors, gates, stairs, ladders, elevators: any portal class but EA's PlatformPortalComponent). One try per Sim and object
    // in 30 s. Every spot and the step's planned end stay within one step of the Sim's floor height (his own level).
    // Floor pieces (Platforms and the step pieces built from them; their portal is a step onto a floor, no lock, no level
    // change): a clip at a portal is allowed at once, so no grace. Candidate spots everywhere take their height from EA's floor
    // query on the Sim's level (World.SnapToFloor, + 0.1875 m on a Platform) and must be within one step (0.25 m) of his
    // height; a spot on the Platform's top counts as free of it, so the step goes on top of it or beside it, whichever is
    // nearer. A Sim standing below the top EA gives his own spot is "sunk" (counted, logged).
    // Before the grace, levelpin's native refresh (LevelPin.cs LpRefresh, docs/699; [LevelPin] Enabled=1) drops a route's
    // level pin left on the Sim and EA plans the route again at once; only when that still fails does the step out follow.
    // Counters [8850] cases (no-path Object blocker with a live owner holding the Sim) / [8851] would, off / [8852] household
    // skipped (hh off) / [8853] kept: the object may not be ignored / [8854] kept: a spot within 1 m has a plan / [8855] grace
    // plan walked / [8856] step-outs planned / [8857] kept: no free spot within 1.5 m with the object ignored / [8858] step
    // stopped / [8859] cooling / [8860] errors / [8861] cancelled in the grace. [8890] level pin cleared (native 1 / 2) /
    // [8891] re-plan after the refresh walked / [8892] not pinned (native 0) / [8893] no native refresh / [8894] floor-piece
    // cases / [8895] Sim below the floor piece's top / [8896] steps onto its top / [8897] steps beside it / [8898] candidate
    // spots skipped: floor height not one step from the Sim / [8899] planned path ends below a Platform's top (diagnostic of
    // the end-point source, docs/660 sec. 7.3). Log "footprintescape: ...", with the Sim's distance from his last planned path
    // end (where the stranding end point came from).
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, int> sFeTried = new Dictionary<ulong, int>();
        static readonly LineCapCore sFeCap = new LineCapCore(10, 60000, 200);
        static string sFeLast = "none";
        static readonly Dictionary<ulong, Vector3> sFeDest = new Dictionary<ulong, Vector3>();

        // RouteFixes.cs NotePlanResult, every successful plan while footprintescape is on: where the planned path ends. A Sim
        // found inside a footprint is then named with how far he stands from it: about 0 m = his route ended where it was
        // planned to (the goal or slot pick put him there); far = a route cut short or a portal exit (docs/660 §7, docs/699 §4).
        static void FeNoteDest(IScriptProxy follower, ScriptCore.Route route)
        {
            if (follower == null || route == null || !(follower.Target is Sim)) return;
            if (sFeDest.Count > 512) sFeDest.Clear();
            Vector3 d = route.PlanResult.mDestination;
            sFeDest[follower.ObjectId.Value] = d;
            if (d == Vector3.Invalid) return;
            float top = World.SnapToFloor(d).y;
            if (!FootprintEscapeCore.Sunk(World.IsOnPlatform(d), top, d.y)) return;
            PatchCounters()[8899]++;  // the planner's end is below a Platform's walking surface: the stranding end point
            FeLine(((Sim)follower.Target).FullName + ": planned path ends at " + BuAt(d) + ", " + (top - d.y).ToString("0.00") + " m below a Platform's top");
        }

        static string FeLastEnd(Sim sim, Vector3 at)
        {
            Vector3 d;
            if (!sFeDest.TryGetValue(sim.ObjectId.Value, out d) || d == Vector3.Invalid) return "no planned end seen";
            return "last planned end " + BuAt(d) + ", " + BuFlat(d, at).ToString("0.0") + " m away";
        }

        sealed class FeCase { public GameObject Owner; public bool Comp, Floor; public RoutePlanResult Saved; public string Head; public Route Step; }

        // a portal object that is a floor piece: EA's Platform portal (no lock, no level change); every other portal is not
        static bool FeFloorPiece(GameObject o)
        {
            return o.PortalComponent is Sims3.Gameplay.Core.PlatformPortalComponent;
        }

        // p's walking height on its own level (EA's floor query, + the Platform step on a Platform) and whether that is a top
        static Vector3 FeFloor(Vector3 p, out bool onTop)
        {
            Vector3 f = World.SnapToFloor(p);
            onTop = World.IsOnPlatform(f) || World.IsOnPlatform(new Vector3(f.x, f.y - 0.1875f, f.z));
            return f;
        }

        // the spot is free of q's object: outside its footprints, or on a floor piece's top
        static bool FeFree(FeCase q, Vector3 p)
        {
            bool top;
            FeFloor(p, out top);
            return FootprintEscapeCore.Free(FeInside(q.Owner, p), q.Floor, top);
        }

        // one of o's footprints holds p
        static bool FeInside(GameObject o, Vector3 p)
        {
            uint[] hashes = World.ObjectGetFootprintNameHashes(o.ObjectId);
            if (hashes == null) return false;
            for (int i = 0; i < hashes.Length; i++)
                if (World.ObjectFootprintContainsPoint(o.ObjectId, hashes[i], p)) return true;
            return false;
        }

        static bool FeCrib(Lot lot, Vector3 p)
        {
            if (lot == null) return false;
            foreach (Sims3.Gameplay.Objects.Beds.Crib c in lot.GetObjects<Sims3.Gameplay.Objects.Beds.Crib>())
                if (c != null && !c.HasBeenDestroyed && BuFlat(c.Position, p) < 0.9f && Math.Abs(c.Position.y - p.y) < 1f) return true;
            return false;
        }

        static void FeLine(string s)
        {
            sFeLast = s;
            if (sFeCap.Take(System.Environment.TickCount)) DiagLine("footprintescape: " + s);
        }

        // Null = not this case (or kept, counted). Plans one probe route; moves nothing.
        static FeCase FeBegin(Sim sim, Route r)
        {
            RoutePlanResult pr = r.PlanResult;
            if (pr.mType != RoutePlanResultType.FailedBecauseNoPathToDestination || pr.mBlockerType != RouteBlockerType.Object) return null;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.HasExitReason() || sim.Parent != null) return null;
            bool comp;
            GameObject o = BlockerOwner(pr.mBlockerObjectId, out comp);
            Vector3 at = sim.Position;
            if (!FootprintEscapeCore.Kind(true, true, o != null && !o.HasBeenDestroyed, o != null && FeInside(o, at))) return null;
            int[] c = PatchCounters();
            c[8850]++;
            int d = FootprintEscapeCore.Scope(true, HouseholdExempt(sim), ShortcutOn("footprintescape"), ShortcutOn("footprintescapehh"));
            if (d == FootprintEscapeCore.kWould) { c[8851]++; return null; }
            if (d == FootprintEscapeCore.kExempt) { c[8852]++; return null; }
            string head = sim.FullName + " inside " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + (comp ? " (complemented key)" : "") + " at " + BuAt(at) + " (" + FeLastEnd(sim, at) + ")";
            InteractionInstance ia = sim.CurrentInteraction;
            bool isTarget = object.ReferenceEquals(o, r.DestObj) || (ia != null && object.ReferenceEquals(o, ia.Target));
            bool keepTarget = FootprintEscapeCore.KeepTarget(isTarget, ia is Sims3.Gameplay.Interfaces.ISleeping, o is Sims3.Gameplay.Objects.Beds.Bed);
            bool floor = FeFloorPiece(o);
            if (!FootprintEscapeCore.Ignorable(o is Sim, o.PortalComponent != null, floor, o is Sims3.Gameplay.Objects.Beds.Crib, o.InWorld && !o.InInventory, keepTarget))
            { c[8853]++; FeLine(head + ": kept, the object is a Sim, a portal other than a floor piece, a crib or the target"); return null; }
            if (isTarget) { c[12400]++; head += ", the bed of its sleep"; }  // KeepTarget let only a sleep's own bed or tent through
            if (floor)
            {
                c[8894]++;
                bool top;
                float fy = FeFloor(at, out top).y;
                if (FootprintEscapeCore.Sunk(true, fy, at.y)) { c[8895]++; head += ", " + (fy - at.y).ToString("0.00") + " m below its top"; }
            }
            ulong key = sim.ObjectId.Value ^ (o.ObjectId.Value * 31UL);
            int now = System.Environment.TickCount, last;
            bool tried = sFeTried.TryGetValue(key, out last);
            if (FootprintEscapeCore.Cooling(tried, now, last)) { c[8859]++; return null; }
            if (sFeTried.Count > 64) sFeTried.Clear();
            sFeTried[key] = now;
            Route p = sim.CreateRoute();
            p.DoRouteFail = false;
            p.PlanToPointRadialRange(at, 0.25f, 1f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.NoPreference, 0UL, null);
            if (p.PlanResult.Succeeded()) { c[8854]++; return null; }  // he can step away: the failure is the route's own
            FeCase q = new FeCase();
            q.Owner = o; q.Comp = comp; q.Floor = floor; q.Saved = pr; q.Head = head;
            return q;
        }

        // After the grace: 1 = r planned again (walk it), 2 = a step out planned in q.Step (walk it, then plan r again with
        // nothing ignored), 0 = r as it was (the next rule), -1 = cancelled in the grace (the game's answer). Plans only.
        static int FePlan(Sim sim, Route r, FeCase q)
        {
            int[] c = PatchCounters();
            int code = LpRefresh(sim);  // levelpin's native: drop a route's level pin left on the Sim (docs/699), nothing moves
            c[code >= 1 ? 8890 : code == 0 ? 8892 : 8893]++;
            if (FootprintEscapeCore.RefreshReplans(code))
            {
                RoutePlanResult lp = r.Plan();
                if (lp.Succeeded()) { c[8891]++; FeLine(q.Head + ": level pin cleared (native " + code + "), its route plans again"); return 1; }
            }
            int t0 = System.Environment.TickCount, ms = FootprintEscapeCore.GraceMs(q.Floor, HhGraceMs());
            for (int i = 0; i < 2000 && System.Environment.TickCount - t0 < ms; i++)
            {
                Simulator.Sleep(10);
                if (sim.HasBeenDestroyed || sim.HasExitReason()) { c[8861]++; return -1; }
            }
            RoutePlanResult pr = r.Plan();
            if (pr.Succeeded()) { c[8855]++; return 1; }
            string why = "no free spot within " + FootprintEscapeCore.kStepMaxM + " m with it ignored (" + pr.mType + ")";
            if (pr.mType == RoutePlanResultType.FailedBecauseNoPathToDestination && !q.Owner.HasBeenDestroyed)
            {
                Vector3 at = sim.Position;
                Lot lot = sim.LotCurrent;
                int plans = 0, n = FootprintEscapeCore.kStepRadii.Length * FootprintEscapeCore.kStepDirs;
                for (int i = 0; i < n && plans < FootprintEscapeCore.kStepPlans; i++)
                {
                    float dx, dz;
                    FootprintEscapeCore.StepOffset(i, out dx, out dz);
                    bool top;
                    Vector3 p = FeFloor(new Vector3(at.x + dx, at.y, at.z + dz), out top);  // the walking height on his level
                    if (!FootprintEscapeCore.Walkable(p.y, at.y)) { c[8898]++; continue; }
                    if (!FootprintEscapeCore.Free(FeInside(q.Owner, p), q.Floor, top) || BuSimAt(p, sim, lot) || FeCrib(lot, p)) continue;  // no plan to a spot that cannot do
                    plans++;
                    Route s = sim.CreateRoute();
                    s.DoRouteFail = false;
                    s.AddObjectToIgnoreForRoute(q.Owner.ObjectId);  // only for this short step; r itself never ignores it
                    RoutePlanResult sr = s.PlanToPoint(p);
                    if (!sr.Succeeded()) continue;
                    Vector3 end = sr.mDestination;
                    if (!FootprintEscapeCore.Walkable(end.y, at.y)) { c[12401]++; continue; }  // the plan left his level (a surface end above a basement)
                    if (!FootprintEscapeCore.Step(true, BuFlat(end, at), !FeFree(q, end), BuSimAt(end, sim, lot), FeCrib(lot, end))) continue;
                    q.Step = s;
                    c[8856]++;
                    bool endTop = q.Floor && FeInside(q.Owner, end);
                    if (q.Floor) c[endTop ? 8896 : 8897]++;
                    FeLine(q.Head + ": steps out to " + BuAt(end) + (q.Floor ? (endTop ? " on its top" : " beside it") : "") + " (" + BuFlat(end, at).ToString("0.0") + " m, plan " + plans + "), then plans its route again");
                    return 2;
                }
                why = plans == 0 ? "every spot within " + FootprintEscapeCore.kStepMaxM + " m is inside it, on a Sim, in a crib or not one step from his floor height" : why;
            }
            r.PlanResult = q.Saved;
            c[8857]++;
            FeLine(q.Head + ": kept, " + why);
            return 0;
        }

        static void FeError(Exception e)
        {
            PatchCounters()[8860]++;
            FeLine("error " + e.GetType().Name + ": " + e.Message);
        }

        // ReflectCall check (repros footprintescape-counter-check, footprintescape-platform-check). "setup": the selected Sim is
        // put on the objects of his lot (counters and tables first) until one blocks him; "platform": at the floor height under
        // the nearest Platform's origin (below its top, as in the player log 1210c). Both are test teleports, the repro's own setup; the answer says whether
        // he now stands inside a footprint with no plan back to where he stood. "read": where he is, his distance from that spot, the
        // counters, the last line.
        static Vector3 sFeTestSpot = Vector3.Invalid;
        static bool FeCounterLike(GameObject o)
        {
            string n = o.GetType().Name;
            return n.IndexOf("Counter", StringComparison.Ordinal) >= 0 || n.IndexOf("Table", StringComparison.Ordinal) >= 0;
        }
        public static object FootprintEscapeCheck(string what)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.LotCurrent == null) { d["error"] = "no selected Sim on a lot"; return d; }
            int[] c = PatchCounters();
            if (what == "setup" || what == "platform")
            {
                // candidates on the Sim's level, nearest first. "platform": floor pieces. "setup": counters and tables first,
                // then every other object the fix may step out of (no Sim, portal, crib): EA's planner starts a Sim from
                // inside some footprints (2026-12-10: TableEnd, TableCoffee probes Succeeded), so the gate tries each one
                // until a probe from inside fails; at most 16 probes per call.
                bool plat = what == "platform";
                List<GameObject> cands = new List<GameObject>();
                foreach (GameObject o in sim.LotCurrent.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || !o.InWorld || o.InInventory || Math.Abs(o.Position.y - sim.Position.y) > 0.5f) continue;
                    if (plat ? !FeFloorPiece(o) : o.PortalComponent != null || o is Sims3.Gameplay.Objects.Beds.Crib) continue;
                    cands.Add(o);
                }
                Vector3 from = sim.Position;
                cands.Sort(delegate(GameObject x, GameObject y)
                {
                    int px = FeCounterLike(x) ? 0 : 1, py = FeCounterLike(y) ? 0 : 1;
                    return px != py ? px - py : BuFlat(x.Position, from).CompareTo(BuFlat(y.Position, from));
                });
                if (cands.Count == 0) { d["error"] = plat ? "no Platform on the Sim's level of his lot" : "no object on the Sim's level of his lot"; return d; }
                sim.InteractionQueue.CancelAllInteractions();
                List<string> tried = new List<string>();
                for (int i = 0; i < cands.Count && i < 16; i++)
                {
                    GameObject best = cands[i];
                    Vector3 at = best.Position;
                    at.y = plat ? best.Position.y : sim.Position.y;  // a Platform sits on the floor: its origin height is below its top
                    sim.SetPosition(at);
                    sFeTestSpot = at;
                    // the probe goes back to where he stood (routable, outside this footprint): a ring round the object's origin
                    // lies inside a large footprint, so its NoPath was the goal's, not the start's (s2844: a double bed probed
                    // stuck, then Go Here walked him 6 m out of it in both arms)
                    if (FeInside(best, from)) continue;
                    Route p = sim.CreateRoute();
                    p.DoRouteFail = false;
                    p.PlanToPoint(from);
                    bool inside = FeInside(best, at), stuck = inside && !p.PlanResult.Succeeded();
                    d["object"] = best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X");
                    d["inside"] = inside;
                    d["probe"] = p.PlanResult.mType.ToString();
                    d["stuck"] = stuck;
                    bool top;
                    d["below_top_m"] = Math.Round(FeFloor(at, out top).y - at.y, 2);
                    tried.Add(best.GetType().Name + (inside ? " inside " : " outside ") + p.PlanResult.mType);
                    if (stuck) break;
                }
                d["tried"] = string.Join("; ", tried.ToArray());  // a List<object> came back as its type name (s2844)
            }
            d["sim"] = sim.FullName;
            d["moved_m"] = sFeTestSpot != Vector3.Invalid ? Math.Round(BuFlat(sim.Position, sFeTestSpot), 2) : -1.0;
            d["cases"] = c[8850]; d["would"] = c[8851]; d["hh_skipped"] = c[8852]; d["kept_object"] = c[8853]; d["kept_can_step"] = c[8854];
            d["grace_walked"] = c[8855]; d["escaped"] = c[8856]; d["kept_no_plan"] = c[8857]; d["walk_stopped"] = c[8858];
            d["cooling"] = c[8859]; d["errors"] = c[8860]; d["cancelled"] = c[8861];
            d["pin_cleared"] = c[8890]; d["pin_replan_walked"] = c[8891]; d["pin_none"] = c[8892]; d["pin_no_native"] = c[8893];
            d["floor_cases"] = c[8894]; d["floor_sunk"] = c[8895]; d["floor_on_top"] = c[8896]; d["floor_beside"] = c[8897];
            d["spots_not_walkable"] = c[8898]; d["ends_below_top"] = c[8899];
            d["last"] = sFeLast;
            return d;
        }
    }
}
