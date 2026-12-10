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
    // destination is its own: the player's target never changes, nothing is teleported. Never ignored: Sims, portals (doors,
    // stairs, ladders, Platforms), cribs, the route's or the running interaction's target. One try per Sim and object in 30 s.
    // Counters [8850] cases (no-path Object blocker with a live owner holding the Sim) / [8851] would, off / [8852] household
    // skipped (hh off) / [8853] kept: the object may not be ignored / [8854] kept: a spot within 1 m has a plan / [8855] grace
    // plan walked / [8856] step-outs planned / [8857] kept: no free spot within 1.5 m with the object ignored / [8858] step
    // stopped / [8859] cooling / [8860] errors / [8861] cancelled in the grace. Log "footprintescape: ...", with the Sim's
    // distance from his last planned path end (where the stranding end point came from).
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
            sFeDest[follower.ObjectId.Value] = route.PlanResult.mDestination;
        }

        static string FeLastEnd(Sim sim, Vector3 at)
        {
            Vector3 d;
            if (!sFeDest.TryGetValue(sim.ObjectId.Value, out d) || d == Vector3.Invalid) return "no planned end seen";
            return "last planned end " + BuAt(d) + ", " + BuFlat(d, at).ToString("0.0") + " m away";
        }

        sealed class FeCase { public GameObject Owner; public bool Comp; public RoutePlanResult Saved; public string Head; public Route Step; }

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
            if (!FootprintEscapeCore.Ignorable(o is Sim, o.PortalComponent != null, o is Sims3.Gameplay.Objects.Beds.Crib, o.InWorld && !o.InInventory, isTarget))
            { c[8853]++; FeLine(head + ": kept, the object is a Sim, portal, crib or the target"); return null; }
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
            q.Owner = o; q.Comp = comp; q.Saved = pr; q.Head = head;
            return q;
        }

        // After the grace: 1 = r planned again (walk it), 2 = a step out planned in q.Step (walk it, then plan r again with
        // nothing ignored), 0 = r as it was (the next rule), -1 = cancelled in the grace (the game's answer). Plans only.
        static int FePlan(Sim sim, Route r, FeCase q)
        {
            int[] c = PatchCounters();
            int t0 = System.Environment.TickCount, ms = HhGraceMs();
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
                    Vector3 p = new Vector3(at.x + dx, at.y, at.z + dz);
                    if (FeInside(q.Owner, p) || BuSimAt(p, sim, lot) || FeCrib(lot, p)) continue;  // no plan to a spot that cannot do
                    plans++;
                    Route s = sim.CreateRoute();
                    s.DoRouteFail = false;
                    s.AddObjectToIgnoreForRoute(q.Owner.ObjectId);  // only for this short step; r itself never ignores it
                    RoutePlanResult sr = s.PlanToPoint(p);
                    if (!sr.Succeeded()) continue;
                    Vector3 end = sr.mDestination;
                    if (!FootprintEscapeCore.Step(true, BuFlat(end, at), FeInside(q.Owner, end), BuSimAt(end, sim, lot), FeCrib(lot, end))) continue;
                    q.Step = s;
                    c[8856]++;
                    FeLine(q.Head + ": steps out to " + BuAt(end) + " (" + BuFlat(end, at).ToString("0.0") + " m, plan " + plans + "), then plans its route again");
                    return 2;
                }
                why = plans == 0 ? "every spot within " + FootprintEscapeCore.kStepMaxM + " m is inside it, on a Sim or in a crib" : why;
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

        // ReflectCall check (repro footprintescape-counter-check). "setup": the selected Sim is put on the nearest counter or
        // table of his lot (a test teleport, the repro's own setup) and the answer says whether he now stands inside a
        // footprint with no plan within 1 m. "read": where he is, his distance from that spot, the counters, the last line.
        static Vector3 sFeTestSpot = Vector3.Invalid;
        public static object FootprintEscapeCheck(string what)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.LotCurrent == null) { d["error"] = "no selected Sim on a lot"; return d; }
            int[] c = PatchCounters();
            if (what == "setup")
            {
                GameObject best = null;
                float bestD = 15f;
                foreach (GameObject o in sim.LotCurrent.GetObjects<GameObject>())
                {
                    string n = o.GetType().Name;
                    if (o is Sim || o.PortalComponent != null || !o.InWorld || Math.Abs(o.Position.y - sim.Position.y) > 0.5f
                        || (n.IndexOf("Counter", StringComparison.Ordinal) < 0 && n.IndexOf("Table", StringComparison.Ordinal) < 0)) continue;
                    float dd = BuFlat(o.Position, sim.Position);
                    if (dd < bestD) { bestD = dd; best = o; }
                }
                if (best == null) { d["error"] = "no counter or table within 15 m on the Sim's level"; return d; }
                sim.InteractionQueue.CancelAllInteractions();
                Vector3 at = best.Position;
                at.y = sim.Position.y;
                sim.SetPosition(at);
                sFeTestSpot = at;
                Route p = sim.CreateRoute();
                p.DoRouteFail = false;
                p.PlanToPointRadialRange(at, 0.25f, 1f, RouteDistancePreference.PreferNearestToRouteOrigin, RouteOrientationPreference.NoPreference, 0UL, null);
                d["object"] = best.GetType().Name + " 0x" + best.ObjectId.Value.ToString("X");
                d["inside"] = FeInside(best, at);
                d["probe"] = p.PlanResult.mType.ToString();
                d["stuck"] = FeInside(best, at) && !p.PlanResult.Succeeded();
            }
            d["sim"] = sim.FullName;
            d["moved_m"] = sFeTestSpot != Vector3.Invalid ? Math.Round(BuFlat(sim.Position, sFeTestSpot), 2) : -1.0;
            d["cases"] = c[8850]; d["would"] = c[8851]; d["hh_skipped"] = c[8852]; d["kept_object"] = c[8853]; d["kept_can_step"] = c[8854];
            d["grace_walked"] = c[8855]; d["escaped"] = c[8856]; d["kept_no_plan"] = c[8857]; d["walk_stopped"] = c[8858];
            d["cooling"] = c[8859]; d["errors"] = c[8860]; d["cancelled"] = c[8861];
            d["last"] = sFeLast;
            return d;
        }
    }
}
