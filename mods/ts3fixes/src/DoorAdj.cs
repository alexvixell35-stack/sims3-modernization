using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // dooradjport / dooradjslot / dooradjsnap, each with an hh variant (docs/914, default off). Community report: "chairs
    // and other objects placed next to doors or arches can't be used, even without MoveObjects." Rules in DoorAdjCore.cs.
    //
    // [verified, decompiled] Object use walks to the object's routing slots (RoutingComponent.RouteToSlot, one slot or a
    // list; SurfaceSlotWithRoutingSlots for counter tops). The plan's destination test counts the "portal tunnel" area a
    // door or arch keeps clear on both sides; the game has its own route option to leave that area out of the destination
    // test, IgnorePortalTunnelFootprintsAtDestination (0x80000000000000), used by EA only for the horse stall and the
    // mysterious device door. A slot that reaches into a doorway's tunnel area fails as "no destination" although the
    // Sim could stand there. Chairs at a table have a second refusal, the pull-out test (doorseat, docs/686 §39).
    //
    // Fix, after a failed plan (RouteBackoff.cs PlanHook / ReplanHook) to an object's routing slots with a door or arch
    // within kDaReach of a wanted slot, no Sim blocking and no locked portal:
    //   1. dooradjport: the plan is made again with IgnorePortalTunnelFootprintsAtDestination. The walk is the game's own
    //      plan; only the destination may now reach into the doorway's keep-clear area (clipping at portals is fine).
    //   2. dooradjslot: a caller that wanted one slot gets the object's other routing slots on the same face (close, same
    //      facing, same level) as well. List callers are left alone: they read the chosen slot's index.
    //   3. dooradjsnap: blockeduse's rules (BlockedUse.cs, docs/686 §10) for this case even with blockeduse's own switch
    //      off: a grace of 2.5 s and a normal plan again, then the walk through objects, then the snap onto the slot
    //      (faded when seen); the way out is blockeduse's.
    // A door locked against the Sim is never bypassed: a "destination portal locked" plan keeps the game's answer, and no
    // retry runs for a Sim outside a room the player locked against it (HhDoorLockedAgainst).
    // Scope: plain switches = Sims the player does not control, hh = household and selected Sims (each alone), humans.
    // Off = compare mode: counted, nothing changed. Counters 5920-5939, 26070-26077 (#907 forced repros: snap would, household
    // split). Check: DoorAdjCheck; forced repros dooradj{port,slot,snap,jig}-force (DoorAdjForce.cs).
    public static partial class Fixes
    {
        const int kDaCases = 5920, kDaWould = 5921, kDaExempt = 5922, kDaPortTried = 5923, kDaPortOk = 5924, kDaSlotTried = 5925,
            kDaSlotOk = 5926, kDaLockKept = 5927, kDaSimKept = 5928, kDaSnapCases = 5929, kDaGraceWalked = 5930, kDaClip = 5931,
            kDaSnap = 5932, kDaFaded = 5933, kDaErrors = 5934, kDaLines = 5935, kDaStill = 5936, kDaChkOrders = 5937, kDaRingCases = 5938;
        // #907 forced repros (2026-12-21): the snap case seen with dooradjsnap off, and the household split of would / fixed
        // (the plain counters above stay totals; NPC = total minus household)
        const int kDaSnapWould = 26070, kDaPortHh = 26071, kDaSlotHh = 26072, kDaSnapHh = 26073, kDjAllowedHh = 26074, kDaWouldHh = 26075,
            kDaSnapWouldHh = 26076, kDjWouldHh = 26077;
        const float kDaReach = 1.5f;    // a door or arch this close (flat, metres) to a wanted slot makes the case
        const float kDaAltMax = 1.0f;
        const float kDaRingExtra = 1.0f;  // a ring route's goal lies up to about a metre from the object: its door may be that much farther   // another approach slot this close to the wanted one may stand in for it

        static readonly LineCapCore sDaCap = new LineCapCore(20, 60000, 300);
        static readonly List<string> sDaRecent = new List<string>();  // the check's list of cases since the last order
        static bool sDaBusy;
        static string sDaLast = "", sDaLastError = "";

        static bool DaOn(string sw, Sim sim)
        {
            bool human = sim.SimDescription != null && sim.SimDescription.IsHuman;
            return DoorSeatCore.Decide(true, human, IsPlayerSim(sim), ShortcutOn(sw), ShortcutOn(sw + "hh")) == DoorSeatCore.kGo;
        }

        static void DaLine(string text)
        {
            sDaLast = text;
            if (sDaRecent.Count < 64) sDaRecent.Add(text);
            if (sDaCap.Take(System.Environment.TickCount)) { PatchCounters()[kDaLines]++; DiagLine("dooradj: " + text); }
        }

        static void DaError(Exception e)
        {
            int[] c = PatchCounters();
            c[kDaErrors]++;
            sDaLastError = "dooradj: error: " + e.GetType().Name + ": " + e.Message;
            if (c[kDaErrors] <= 3) DiagLine(sDaLastError);
        }

        // Doors and arches within kDaReach of one of the route's wanted slots, on its level.
        static int DaPortalsNear(BuRec rec, Sim sim, out CommonDoor first)
        {
            first = null;
            Lot lot = null;
            for (int i = 0; i < rec.N && lot == null; i++) { GameObject o = rec.D[i] != null ? rec.D[i].mTargetObject as GameObject : null; if (o != null) lot = o.LotCurrent; }
            if (lot == null || lot.IsWorldLot) return 0;
            List<Vector3> slots = new List<Vector3>();
            for (int i = 0; i < rec.N; i++)
            {
                SlotArrayDestination d = rec.D[i];
                GameObject o = d != null ? d.mTargetObject as GameObject : null;
                if (o == null || d.mSlotTargets == null) continue;
                foreach (SlotArrayDestination.SlotTarget t in d.mSlotTargets)
                    if (t != null && t.mSlot != Slot.None && slots.Count < 16) slots.Add(o.GetPositionOfSlot(t.mSlot, sim.SimDescription.AgeGenderSpecies, false));
            }
            return DaPortalsNearPoints(lot, slots, kDaReach, out first);
        }

        static int DaPortalsNearPoints(Lot lot, List<Vector3> pts, float reach, out CommonDoor first)
        {
            first = null;
            int n = 0;
            foreach (CommonDoor door in lot.GetObjects<CommonDoor>())
            {
                if (door == null || !door.InWorld) continue;
                foreach (Vector3 p in pts)
                    if (DoorAdjCore.PortalNear(BuFlat(door.Position, p), door.Position.y - p.y, reach)) { if (first == null) first = door; n++; break; }
            }
            return n;
        }

        static string DaSlotsText(BuRec rec)
        {
            string s = "";
            for (int i = 0; i < rec.N; i++)
                if (rec.D[i] != null && rec.D[i].mSlotTargets != null)
                    foreach (SlotArrayDestination.SlotTarget t in rec.D[i].mSlotTargets) if (t != null) s += (s.Length > 0 ? "," : "") + t.mSlot.ToString().Replace("RoutingSlot_", "rs");
            return s;
        }

        // ---- after every Plan / Replan (RouteBackoff.cs); one dictionary test for plans without slot destinations ----
        internal static RoutePlanResult DaAfterPlan(ScriptCore.Route route, int kind, RoutePlanResult r)
        {
            if (sDaBusy || kind > 1 || r.mType == RoutePlanResultType.Succeeded) return r;
            BuRec rec;
            if (!sBuRecs.TryGetValue(route.Handle, out rec) || rec.N == 0) rec = null;  // sibling: a ring / point route to an object (RouteToObjectRadius and kin)
            try
            {
                IScriptProxy f = route.Follower;
                Sim sim = f != null ? f.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !BuSimOk(sim)) return r;
                GameObject obj = route.DestObj as GameObject;
                if (obj == null || obj is Lot || obj is Terrain || !BuObjOk(obj)) return r;
                if (rec != null && !ReferenceEquals(obj, rec.D[rec.N - 1].mTargetObject)) return r;  // the list is of another plan of this route
                CommonDoor door;
                int near = rec != null ? DaPortalsNear(rec, sim, out door) : DaPortalsNearPoints(obj.LotCurrent, new List<Vector3>(new Vector3[] { obj.Position }), kDaReach + kDaRingExtra, out door);
                if (near == 0) return r;
                bool locked = r.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked
                    || !DoorAdjCore.LockOk(sim.RoomId == obj.RoomId, HhDoorLockedAgainst(sim, obj.LotCurrent, obj.RoomId));
                bool simBlk = r.mBlockerType == RouteBlockerType.Sim || (r.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(r.mBlockerObjectId)) is Sim);
                int[] c = PatchCounters();
                string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X") + " [" + (rec != null ? DaSlotsText(rec) : "ring") + "] ("
                    + r.mType + ", blocker " + r.mBlockerType + (r.mBlockerObjectId != 0 ? " 0x" + r.mBlockerObjectId.ToString("X") : "") + "), "
                    + (door != null ? door.GetType().Name + " " + BuFlat(door.Position, obj.Position).ToString("0.0") + " m" : "door");
                if (locked) { c[kDaLockKept]++; DaLine(head + ": locked portal, kept"); return r; }
                if (simBlk) { c[kDaSimKept]++; return r; }
                if (!DoorAdjCore.Kind(true, true, near, false, false)) return r;
                c[kDaCases]++;
                if (rec == null) c[kDaRingCases]++;
                bool human = sim.SimDescription.IsHuman;
                bool port = DaOn("dooradjport", sim), slot = DaOn("dooradjslot", sim);
                if (!port && !slot)
                {
                    bool anyOn = ShortcutOn("dooradjport") || ShortcutOn("dooradjporthh") || ShortcutOn("dooradjslot") || ShortcutOn("dooradjslothh");
                    if (anyOn && human) c[kDaExempt]++; else { c[kDaWould]++; if (IsPlayerSim(sim)) c[kDaWouldHh]++; }
                    DaLine(head + ": " + (anyOn ? "out of scope" : "would retry"));
                    return r;
                }
                Slot[] alts = null;
                bool single = rec != null && rec.N == 1 && rec.D[0].mSlotTargets != null && rec.D[0].mSlotTargets.Length == 1;
                if (slot && single) alts = DaAltSlots(obj, rec.D[0].mSlotTargets[0].mSlot, sim);
                int tried = 0;
                sDaBusy = true;
                try
                {
                    for (int step = DoorAdjCore.Next(port, slot, tried, single, alts != null ? alts.Length : 0); step != DoorAdjCore.kRetryNone;
                         step = DoorAdjCore.Next(port, slot, tried, single, alts != null ? alts.Length : 0))
                    {
                        if (step == DoorAdjCore.kRetryPort)
                        {
                            tried |= 1;
                            c[kDaPortTried]++;
                            bool was = route.GetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination);
                            route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
                            RoutePlanResult p2 = kind == 0 ? route.Plan() : route.Replan();
                            if (p2.Succeeded()) { c[kDaPortOk]++; if (IsPlayerSim(sim)) c[kDaPortHh]++; DaLine(head + ": doorway area ignored at the slot, plans (" + p2.mDistanceTotal.ToString("0.0") + " m)"); return p2; }
                            route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, was);
                            r = p2;
                        }
                        else
                        {
                            tried |= 2;
                            c[kDaSlotTried]++;
                            RoutePlanResult p3 = DaPlanAlts(route, kind, rec.D[0], alts);
                            if (p3.Succeeded()) { c[kDaSlotOk]++; if (IsPlayerSim(sim)) c[kDaSlotHh]++; DaLine(head + ": other approach slot 0x" + p3.mDestSlotNameHash.ToString("X") + " plans"); return p3; }
                            r = p3;
                        }
                    }
                }
                finally { sDaBusy = false; }
                c[kDaStill]++;
                DaLine(head + ": retries did not plan (" + r.mType + "), left to blockeduse / the game");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DaError(e); }
            return r;
        }

        // The object's other routing slots on the wanted slot's face (DoorAdjCore.AltOk).
        static Slot[] DaAltSlots(GameObject obj, Slot want, Sim sim)
        {
            Slot[] all = obj.GetRoutingSlots();
            if (all == null || all.Length < 2) return null;
            Vector3 wp = obj.GetPositionOfSlot(want, sim.SimDescription.AgeGenderSpecies, false), wf = obj.GetForwardOfSlot(want);
            List<Slot> r = new List<Slot>();
            foreach (Slot s in all)
            {
                if (s == want || s == Slot.None) continue;
                Vector3 p = obj.GetPositionOfSlot(s, sim.SimDescription.AgeGenderSpecies, false), fw = obj.GetForwardOfSlot(s);
                if (!BuValid(p)) continue;
                float dot = wf.x * fw.x + wf.z * fw.z;
                if (DoorAdjCore.AltOk(BuFlat(p, wp), p.y - wp.y, dot, kDaAltMax)) r.Add(s);
            }
            return r.Count > 0 ? r.ToArray() : null;
        }

        // The wanted slot first (weight 1), the others after it (weight 0.5), on the caller's own route.
        static RoutePlanResult DaPlanAlts(ScriptCore.Route route, int kind, SlotArrayDestination was, Slot[] alts)
        {
            SlotArrayDestination d = new SlotArrayDestination();
            d.mTargetObject = was.mTargetObject;
            d.mAgeGenderSpecies = was.mAgeGenderSpecies;
            d.mbOffsetForPortalsByAGS = was.mbOffsetForPortalsByAGS;
            d.mSlotTargets = new SlotArrayDestination.SlotTarget[1 + alts.Length];
            d.mSlotTargets[0] = was.mSlotTargets[0];
            for (int i = 0; i < alts.Length; i++)
            {
                SlotArrayDestination.SlotTarget t = new SlotArrayDestination.SlotTarget();
                t.mSlot = alts[i];
                t.mWeight = 0.5f;
                d.mSlotTargets[i + 1] = t;
            }
            route.ClearDestinationList();
            route.AddDestination(d);
            return kind == 0 ? route.Plan() : route.Replan();
        }

        // ---- dooradjsnap: blockeduse's BuBegin asks for a failed slot plan its own switches leave to the game ----
        // Off = compare mode: the same read-only detection (a lot's doors against the route's slots, only for a failed slot
        // route blockeduse leaves to the game) is made and counted as "would" (kDaSnapWould), the game's answer is kept.
        static bool DaSnapCase(Sim sim, GameObject obj, BuRec rec)
        {
            try
            {
                bool any = ShortcutOn("dooradjsnap") || ShortcutOn("dooradjsnaphh");
                if (any && !DaOn("dooradjsnap", sim)) return false;  // out of this Sim's scope
                CommonDoor door;
                if (DaPortalsNear(rec, sim, out door) == 0) return false;
                if (sim.RoomId != obj.RoomId && HhDoorLockedAgainst(sim, obj.LotCurrent, obj.RoomId)) return false;
                int[] c = PatchCounters();
                bool player = IsPlayerSim(sim);
                string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X");
                if (!any)
                {
                    c[kDaSnapWould]++;
                    if (player) c[kDaSnapWouldHh]++;
                    DaLine(head + ": slot by a door still closed, would grace then clip / snap (off)");
                    return false;
                }
                c[kDaSnapCases]++;
                if (player) c[kDaSnapHh]++;
                DaLine(head + ": slot by a door still closed, grace then clip / snap");
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { DaError(e); return false; }
        }

        // One line per switch, "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors <slot>=n"; the plain
        // (NPC) lines name "<total>-<household>" and print the difference. Written to the log (queue logRequire) and returned.
        static string DaResult()
        {
            int[] c = PatchCounters();
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            DaResLine(b, c, "dooradjport", kDaWould, kDaWouldHh, kDaPortOk, kDaPortHh, kDaErrors);
            DaResLine(b, c, "dooradjslot", kDaWould, kDaWouldHh, kDaSlotOk, kDaSlotHh, kDaErrors);
            DaResLine(b, c, "dooradjsnap", kDaSnapWould, kDaSnapWouldHh, kDaSnapCases, kDaSnapHh, kDaErrors);
            DaResLine(b, c, "dooradjjig", kDjWould, kDjWouldHh, kDjAllowed, kDjAllowedHh, kDjErrors);
            return b.ToString();
        }

        static void DaResLine(System.Text.StringBuilder b, int[] c, string sw, int would, int wouldHh, int fix, int fixHh, int err)
        {
            string npc = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "-" + wouldHh + "=" + (c[would] - c[wouldHh])
                + ", fixed " + fix + "-" + fixHh + "=" + (c[fix] - c[fixHh]) + ", errors " + err + "=" + c[err];
            string hh = sw + "hh result (switch " + (ShortcutOn(sw + "hh") ? "on" : "off") + "): would " + wouldHh + "=" + c[wouldHh]
                + ", fixed " + fixHh + "=" + c[fixHh] + ", errors " + err + "=" + c[err];
            DiagLine(npc);
            DiagLine(hh);
            b.Append(npc).Append(" | ").Append(hh).Append(" | ");
        }

        static string DaCounters()
        {
            int[] c = PatchCounters();
            return "dooradj counters: failed object plans by a door " + c[kDaCases] + " (ring routes " + c[kDaRingCases] + "; off: would " + c[kDaWould] + ", out of scope " + c[kDaExempt]
                + "), doorway area ignored " + c[kDaPortOk] + "/" + c[kDaPortTried] + ", other slot " + c[kDaSlotOk] + "/" + c[kDaSlotTried] + ", still failed " + c[kDaStill]
                + "; kept: locked portal " + c[kDaLockKept] + ", a Sim blocks " + c[kDaSimKept]
                + "; snap: cases " + c[kDaSnapCases] + ", walked after the grace " + c[kDaGraceWalked] + ", clip " + c[kDaClip] + ", snap " + c[kDaSnap] + " (faded " + c[kDaFaded] + ")"
                + "; check orders " + c[kDaChkOrders] + ", errors " + c[kDaErrors] + ", lines " + c[kDaLines]
                + "; last: " + sDaLast + (sDaLastError.Length > 0 ? "; " + sDaLastError : "");
        }

        // ---- check ----
        // DoorAdjCheck run: the rules with controls (read-only). result: counters. lot: every object of the selected Sim's lot
        // within 3 m of a door or arch that has routing slots (doors, Sims and loose objects without slots left out): per
        // slot the selected Sim's plan as the game makes it, and when it fails, with the doorway area ignored at the slot,
        // and through objects without the slot obstruction test (read-only plans, nothing walks). use <i>: the selected Sim
        // is ordered to use object i (a fridge: a snack; a seat: sit). cook: a stove recipe for one from the nearest fridge
        // (fridge, counter, stove). seen: the cases since the last order, food objects on the lot and what the Sims do.
        static readonly List<GameObject> sDaObjs = new List<GameObject>();

        public static object DoorAdjCheck(string what)
        {
            try
            {
                if (what == "result") return DaResult() + "| " + DaCounters() + "; " + DjCounters();
                if (what != null && what.StartsWith("force ")) return DfForce(what.Substring(6).Trim());
                if (what == "lot") return DaLot();
                if (what == "cook") return DaCook();
                if (what == "seen") return DaSeen();
                if (what == "jig") return DjProbe();
                if (what != null && what.StartsWith("use ")) return DaUse(what.Substring(4).Trim());
                if (what != "run") return "dooradj <run|result|lot|use <i>|cook|seen|jig|force ...>";
                const int G = DoorAdjCore.kRetryPort, S = DoorAdjCore.kRetrySlot, N = DoorAdjCore.kRetryNone;
                bool fixedNow = DoorAdjCore.Kind(true, true, 1, false, false) && DoorAdjCore.Next(true, false, 0, true, 0) == G;
                bool ctl = !DoorAdjCore.Kind(true, true, 1, true, false) && !DoorAdjCore.Kind(true, true, 1, false, true) && !DoorAdjCore.Kind(true, true, 0, false, false)
                    && DoorAdjCore.Next(true, true, 1, true, 1) == S && DoorAdjCore.Next(true, true, 1, false, 1) == N && DoorAdjCore.Next(false, false, 0, true, 3) == N
                    && !DoorAdjCore.LockOk(false, true) && DoorAdjCore.LockOk(true, true);
                bool on = ShortcutOn("dooradjport") || ShortcutOn("dooradjporthh");
                return "dooradj check (port " + (ShortcutOn("dooradjport") ? "on" : "off") + "/" + (ShortcutOn("dooradjporthh") ? "on" : "off") + ", slot " + (ShortcutOn("dooradjslot") ? "on" : "off") + "/" + (ShortcutOn("dooradjslothh") ? "on" : "off")
                    + ", snap " + (ShortcutOn("dooradjsnap") ? "on" : "off") + "/" + (ShortcutOn("dooradjsnaphh") ? "on" : "off") + "): failed slot plan by a door retried with the doorway area ignored=" + fixedNow
                    + "; controls (locked portal / Sim blocker / no door kept, slot retry only for one-slot callers, a locked door never bypassed) ok=" + ctl
                    + "; verdict: " + GlVerdict(on, fixedNow, ctl, true) + "; " + DaCounters() + "; " + DjCounters();
            }
            catch (Exception e) { return "dooradj check error: " + e; }
        }

        static void DaList(Lot lot)
        {
            sDaObjs.Clear();
            List<CommonDoor> doors = new List<CommonDoor>();
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>()) if (d != null && d.InWorld) doors.Add(d);
            foreach (GameObject o in lot.GetObjects<GameObject>())
            {
                if (o == null || !o.InWorld || o is Sim || o is CommonDoor || o.InInventory) continue;
                Slot[] rs = o.GetRoutingSlots();
                if (rs == null || rs.Length == 0) continue;
                foreach (CommonDoor d in doors)
                    if (DoorAdjCore.PortalNear(BuFlat(d.Position, o.Position), d.Position.y - o.Position.y, 3f)) { sDaObjs.Add(o); break; }
            }
            sDaObjs.Sort(delegate(GameObject a, GameObject b) { return a.ObjectId.Value.CompareTo(b.ObjectId.Value); });
        }

        static string DaPlanText(Sim sel, GameObject o, Slot s, int mode)
        {
            Route t = sel.CreateRoute();
            t.DoRouteFail = false;
            if (mode == 1) t.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
            if (mode == 2)
            {
                t.SetOption(Route.RouteOption.PassThroughObjects, true);
                t.SetOption(Route.RouteOption.UserOverrideSlotObstruction, true);
                t.SetOption(Route.RouteOption.DoSlotObstructionChecksUserOverride, false);
            }
            RoutePlanResult pr = t.PlanToSlot(o, s);
            return pr.Succeeded() ? "ok" : pr.mType.ToString().Replace("FailedBecause", "") + " blk " + pr.mBlockerType + (pr.mBlockerObjectId != 0 ? " 0x" + pr.mBlockerObjectId.ToString("X") : "");
        }

        // A ring route as RouteToObjectRadius(o, 0.7) makes it (EA Counter and others), optionally with the doorway area ignored.
        static string DaRingText(Sim sel, GameObject o, bool port)
        {
            Route t = sel.CreateRoute();
            t.DoRouteFail = false;
            if (port) t.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
            t.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
            RoutePlanResult pr = t.PlanToPointRadialRange(o, o.Position, 0.7f, -1f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject, o.LotCurrent.LotId, new int[] { o.RoomId });
            return pr.Succeeded() ? "ok" : pr.mType.ToString().Replace("FailedBecause", "");
        }

        static string DaLot()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.LotCurrent == null) return "dooradj lot: no selected Sim on a lot";
            Lot lot = sel.LotCurrent;
            DaList(lot);
            System.Text.StringBuilder b = new System.Text.StringBuilder("dooradj lot " + lot.Name + ":");
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                b.Append(" [" + d.GetType().Name + " 0x" + d.ObjectId.Value.ToString("X") + " at " + BuAt(d.Position) + " fwd " + d.ForwardVector.x.ToString("0.0") + "," + d.ForwardVector.z.ToString("0.0") + " lock " + d.LockType + "]");
            int slots = 0, bad = 0, port = 0, clip = 0, ringBad = 0, ringPort = 0;
            for (int i = 0; i < sDaObjs.Count && i < 48; i++)
            {
                GameObject o = sDaObjs[i];
                float dd;
                CommonDoor door = DsNearestDoor(o.Position, lot, out dd);
                b.Append(" | #" + i + " " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + " at " + BuAt(o.Position) + " door " + dd.ToString("0.00") + " m " + DsLocal(o.Position, door) + "; slots:");
                foreach (Slot s in o.GetRoutingSlots())
                {
                    slots++;
                    Vector3 sp = o.GetPositionOfSlot(s, sel.SimDescription.AgeGenderSpecies, false);
                    float sd;
                    CommonDoor sdoor = DsNearestDoor(sp, lot, out sd);
                    string a = DaPlanText(sel, o, s, 0);
                    b.Append(" " + s.ToString().Replace("RoutingSlot_", "rs") + " " + a);
                    if (a != "ok")
                    {
                        bad++;
                        string p1 = DaPlanText(sel, o, s, 1), p2 = DaPlanText(sel, o, s, 2);
                        if (p1 == "ok") port++;
                        if (p2 == "ok") clip++;
                        b.Append(" (doorway ignored: " + p1 + ", through objects: " + p2 + ")");
                    }
                    b.Append(" " + DsLocal(sp, sdoor) + ";");
                }
                string ring = DaRingText(sel, o, false);
                b.Append(" ring 0.7 m " + ring);
                if (ring != "ok") { ringBad++; string rp = DaRingText(sel, o, true); if (rp == "ok") ringPort++; b.Append(" (doorway ignored: " + rp + ")"); }
            }
            return b.Append(" || objects " + sDaObjs.Count + ", slots " + slots + ", slot plans failed " + bad + ", of these plan with the doorway area ignored " + port + ", through objects " + clip + "; ring routes failed " + ringBad + ", of these plan with the doorway area ignored " + ringPort).ToString();
        }

        static string DaUse(string arg)
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.LotCurrent == null) return "dooradj use: no selected Sim";
            if (sDaObjs.Count == 0) DaList(sel.LotCurrent);
            int i;
            if (!int.TryParse(arg, out i) || i < 0 || i >= sDaObjs.Count) return "dooradj use: no object " + arg + " (" + sDaObjs.Count + " objects)";
            GameObject o = sDaObjs[i];
            if (DsIsSeat(o))
            {
                sDsSeats.Clear(); sDsSeats.Add(o);
                return "dooradj use -> " + DsSit("0");
            }
            Fridge fr = o as Fridge;
            if (fr == null) return "dooradj use: #" + i + " " + o.GetType().Name + " has no test order (fridge and seats only; counters and stoves: cook)";
            InteractionInstance ii = Fridge_GetRandomSnack.GetRandomSnackSingleton != null ? Fridge_GetRandomSnack.GetRandomSnackSingleton.CreateInstance(fr, sel, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true) : null;
            return DaQueue(sel, ii, "snack from " + fr.GetType().Name + " 0x" + fr.ObjectId.Value.ToString("X"));
        }

        static string DaQueue(Sim sel, InteractionInstance ii, string what)
        {
            sel.InteractionQueue.CancelAllInteractions();
            sDaRecent.Clear();
            bool q = ii != null && sel.InteractionQueue.Add(ii);
            if (q) PatchCounters()[kDaChkOrders]++;
            return "dooradj order: " + sel.FullName + " " + what + ": queued " + q;
        }

        static string DaCook()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sel.LotCurrent == null) return "dooradj cook: no selected Sim";
            Fridge fr = null;
            float best = 1e9f;
            foreach (Fridge f in sel.LotCurrent.GetObjects<Fridge>()) { float d = BuFlat(f.Position, sel.Position); if (f.InWorld && d < best) { best = d; fr = f; } }
            if (fr == null) return "dooradj cook: no fridge";
            foreach (Recipe rc in Recipe.Recipes)
            {
                if (rc == null || rc.CookingProcessData == null || !rc.CookingProcessData.UsesAStove) continue;
                Recipe.CanMakeFoodTestResult res = Food.CanMake(rc, true, true, Recipe.MealTime.DO_NOT_CHECK, Recipe.MealRepetition.MakeOne, fr.LotCurrent, sel, Recipe.MealQuantity.Single, 0, fr);
                if (res != Recipe.CanMakeFoodTestResult.Pass) continue;
                Fridge_Have.Definition def = new Fridge_Have.Definition(rc.GenericName, rc, new string[] { "dooradj" }, null, Recipe.MealDestination.SurfaceOrEat,
                    Recipe.MealQuantity.Single, Recipe.MealRepetition.MakeOne, false, 0);
                InteractionInstance ii = def.CreateInstance(fr, sel, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                return DaQueue(sel, ii, "cooks " + rc.Key + " (fridge 0x" + fr.ObjectId.Value.ToString("X") + ")");
            }
            return "dooradj cook: no stove recipe this Sim can make here";
        }

        static string DaSeen()
        {
            Sim sel = PlumbBob.SelectedActor;
            System.Text.StringBuilder b = new System.Text.StringBuilder("dooradj seen: cases " + sDaRecent.Count + ":");
            foreach (string s in sDaRecent) b.Append(" {" + s + "}");
            if (sel != null && sel.LotCurrent != null)
            {
                b.Append(" | food:");
                foreach (GameObject o in sel.LotCurrent.GetObjects<GameObject>())
                {
                    string n = o.GetType().Name;
                    if (!(o is Plate || n.Contains("Pan") || n.Contains("Pot") || n.Contains("Serving") || n.Contains("BakingDish") || n.Contains("Snack") || o is FoodProp)) continue;
                    if (!o.InWorld) continue;
                    b.Append(" " + n + " at " + BuAt(o.Position) + (o.Parent != null ? " on " + o.Parent.GetType().Name : ""));
                }
            }
            Sims3.Gameplay.CAS.Household hh = Sims3.Gameplay.CAS.Household.ActiveHousehold;
            if (hh != null)
                foreach (Sim s in hh.Sims)
                    b.Append(" | " + s.FirstName + " at " + BuAt(s.Position) + " " + (s.CurrentInteraction != null ? s.CurrentInteraction.GetType().Name : "idle") + ", queue " + s.InteractionQueue.Count
                        + (s.Posture != null ? ", " + s.Posture.GetType().Name : ""));
            return b.Append("; " + DaCounters()).ToString();
        }
    }
}
