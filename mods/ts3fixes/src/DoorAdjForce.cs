using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Forced repros for dooradjport / dooradjslot / dooradjsnap / dooradjjig and their hh variants (#907, docs/914,
    // repros dooradj{port,slot,snap,jig}-force, queue force-pr907-1221). "DoorAdjCheck force <op>":
    //   ready                       picks the household Sim and the NPC. Only when every household Sim sits, lies or rides: resets
    //       the selected one (EA's reset, a moment later); it is the one thing clean does not undo.
    //   setup <port|slot|snap|jig>  copies an object of the world (a fridge; for slot an object with two approach slots on
    //       one face) onto the household's home lot beside a door, at the first of a fixed set of spots where the game's own
    //       plan to one of its slots fails ("no destination" kind, no Sim blocker) and the fix's retry plans (doorway area
    //       ignored / the other slots), for both Sims; for jig a spot in front of a door the umbrella upgrade jig is refused
    //       on without AllowInFrontOfDoors and passes with it.
    //   gate                        the same test again for both Sims ("gate ok" or why not).
    //   port|slot|jig|snap <npc|hh> one plan / one placement test through the hooks; the verdict and the counter deltas. snap:
    //       the failed plan is handed to BuBegin, which decides whether the fix takes it. The grace, the walk and the snap
    //       after that (BuApproach) yield in the Sim's own task: not run here.
    //   clean                       destroys the copies.
    // SIMULATED: a Sim stands on the start spot (about 2.5 m out, on the object's side of the door) only while a command runs
    // and is back on its old place before the command returns, so it does not matter where it was (at work in a rabbit hole)
    // and no order of it is touched. Nothing walks.
    // Plans in setup and gate run with sDaBusy set, so DaAfterPlan neither counts nor retries them.
    public static partial class Fixes
    {
        static readonly List<GameObject> sDfMade = new List<GameObject>();
        static GameObject sDfObj, sDfJig;
        static CommonDoor sDfDoor;
        static Slot sDfSlot = Slot.None;
        static Vector3 sDfJigPos, sDfStart, sDfNpcStart;
        static Quaternion sDfJigRot;
        static Sim sDfHh, sDfNpc;
        static string sDfGroup = "";
        static int[] sDfBase = new int[0];
        static int sDfPlans;
        const int kDfMaxPlans = 600;

        static string DfForce(string arg)
        {
            string[] p = arg.Split(' ');
            string op = p[0], who = p.Length > 1 ? p[1] : "";
            if (op == "ready") return DfReadySims();
            if (op == "setup") return DfSetup(who);
            if (op == "gate") return DfGate();
            if (op == "clean") return DfClean();
            if (op == "port" || op == "slot" || op == "jig") return DfArm(op, who == "hh");
            if (op == "snap") return DfSnap(who == "hh");
            return "dooradj force <ready | setup port|slot|snap|jig | gate | port|slot|jig|snap npc|hh | clean>";
        }

        static List<CommonDoor> DfDoors(Lot lot)
        {
            List<CommonDoor> r = new List<CommonDoor>();
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>()) if (d != null && d.InWorld && r.Count < 40) r.Add(d);  // a ready house has its inner doors anywhere in the list
            return r;
        }

        static RoutePlanResult DfPlan(Sim sim, GameObject o, Slot[] slots, bool port)
        {
            sDfPlans++;
            Route t = sim.CreateRoute();
            t.DoRouteFail = false;
            if (port) t.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
            bool was = sDaBusy;
            sDaBusy = true;
            try { return t.PlanToSlot(o, slots); }
            finally { sDaBusy = was; }
        }

        // The case the fix takes: the game's plan fails on the slot (no Sim blocker, not a locked portal) and the fix's retry plans.
        static string DfCase(Sim sim, GameObject o, Slot w, bool slotGroup)
        {
            RoutePlanResult a = DfPlan(sim, o, new Slot[] { w }, false);
            if (a.Succeeded()) return "plans as it is";
            bool simBlk = a.mBlockerType == RouteBlockerType.Sim;
            if (!BlockedUseCore.Kind((int)a.mType, simBlk) || a.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked) return "fails as " + a.mType + " blk " + a.mBlockerType;
            if (!slotGroup) return DfPlan(sim, o, new Slot[] { w }, true).Succeeded() ? "" : "fails also with the doorway area ignored";
            Slot[] alts = DaAltSlots(o, w, sim);
            if (alts == null) return "no other slot on the face";
            Slot[] all = new Slot[alts.Length + 1];
            all[0] = w;
            Array.Copy(alts, 0, all, 1, alts.Length);
            return DfPlan(sim, o, all, false).Succeeded() ? "" : "the other slots fail too";
        }

        static bool DfSlotNearDoor(GameObject o, Slot w, Sim sim, CommonDoor d)
        {
            Vector3 p = o.GetPositionOfSlot(w, sim.SimDescription.AgeGenderSpecies, false);
            return BuValid(p) && DoorAdjCore.PortalNear(BuFlat(d.Position, p), d.Position.y - p.y, kDaReach);
        }

        // Fixed spots beside each door: on either side of the doorway (s), left or right of it (t), 0.5 / 0.7 / 0.9 m out from the
        // wall, 0.8 / 1.0 / 1.4 m along it, facing across the doorway's front or away from the wall. First spot with the case wins.
        static bool DfPlace(GameObject o, Lot lot, bool slotGroup, out string why)
        {
            why = "no door on the lot";
            float[] outs = { 0.5f, 0.7f, 0.9f }, alongs = { 0.8f, 1.0f, 1.4f };
            int noStart = 0, sides = 0;
            string best = "";  // why the last tried spot was refused: a side without a start spot must not hide it
            foreach (CommonDoor d in DfDoors(lot))
            {
                Vector3 f = d.ForwardVector;
                float n = (float)Math.Sqrt(f.x * f.x + f.z * f.z);
                if (n < 0.01f) continue;
                f = new Vector3(f.x / n, 0f, f.z / n);
                Vector3 r = new Vector3(f.z, 0f, -f.x);
                for (int s = 1; s >= -1; s -= 2)
                {
                    if (!DfStarts(d, f, s)) { noStart++; continue; }
                    sides++;
                    for (int t = 1; t >= -1; t -= 2)
                        foreach (float a in outs)
                            foreach (float b in alongs)
                                for (int face = 0; face < 2; face++)
                                {
                                    if (sDfPlans > kDfMaxPlans) { why = "no spot after " + sDfPlans + " plans (" + best + ")"; return false; }
                                    Vector3 pos = new Vector3(d.Position.x + f.x * s * a + r.x * t * b, d.Position.y, d.Position.z + f.z * s * a + r.z * t * b);
                                    Vector3 fw = face == 0 ? new Vector3(-r.x * t, 0f, -r.z * t) : new Vector3(f.x * s, 0f, f.z * s);
                                    o.SetPosition(pos);
                                    o.SetForward(fw);
                                    if (!o.InWorld) o.AddToWorld();
                                    foreach (Slot w in o.GetRoutingSlots())
                                    {
                                        if (w == Slot.None || !DfSlotNearDoor(o, w, sDfHh, d)) continue;
                                        string c = DfCase(sDfHh, o, w, slotGroup);
                                        if (c.Length == 0) c = DfCase(sDfNpc, o, w, slotGroup);
                                        if (c.Length == 0) { sDfDoor = d; sDfSlot = w; why = ""; return true; }
                                        best = c;
                                    }
                                }
                }
                why = "no spot at any door; last refusal: " + (best.Length == 0 ? "no slot near a door" : best) + "; door sides tried " + sides + ", without a free start spot " + noStart;
            }
            return false;
        }

        static GameObject DfCopy(GameObject src)
        {
            GameObject o = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(src.GetResourceKey()) as GameObject;
            if (o != null) sDfMade.Add(o);
            return o;
        }

        // Can be put elsewhere and back within one command: on its own feet, in nothing.
        static bool DfFree(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAdult
                && s.Parent == null && !s.IsInRidingPosture && s.RoutingComponent != null && s.RoutingComponent.RoutingParent == null;
        }

        // The household Sim (the selected one if it can be used) or the NPC nearest to the lot; a Sim in a rabbit hole only when there is no other.
        static Sim DfPick(bool hh, Lot lot)
        {
            Sim best = null;
            float bd = float.MaxValue;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!DfFree(s) || IsPlayerSim(s) != hh || (!hh && s.Service != null)) continue;
                float d = s == PlumbBob.SelectedActor ? -1f : BuFlat(s.Position, lot.Position);
                if (s.RabbitHoleCurrent != null || s.SimInRabbitHolePosture) d += 1e6f;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        static Lot DfLot()
        {
            Sim sel = PlumbBob.SelectedActor;
            Lot lot = sel == null ? null : sel.LotHome ?? sel.LotCurrent;
            return lot == null || lot.IsWorldLot ? null : lot;
        }

        static string DfReadySims()
        {
            Lot lot = DfLot();
            if (lot == null) return "dooradj force ready FAILED: no selected Sim with a lot";
            sDfHh = DfPick(true, lot);
            sDfNpc = DfPick(false, lot);
            if (sDfHh == null) PlumbBob.SelectedActor.SetObjectToReset();
            return "dooradj force ready: household " + (sDfHh != null ? "ok" : "sits, lies or rides, selected Sim reset") + ", npc " + (sDfNpc != null ? "ok" : "none");
        }

        // Where a Sim was before a command, and that place again after it.
        struct DfPlaceOf
        {
            Sim mSim;
            Vector3 mPos, mFwd;
            bool mGuest;
            public DfPlaceOf(Sim s)
            {
                mSim = s; mPos = s.Position; mFwd = s.ForwardVector;
                mGuest = VisitSituation.FindVisitSituationInvolvingGuest(s) != null;
            }
            public void Back()
            {
                if (mSim.HasBeenDestroyed) return;
                mSim.SetPosition(mPos);
                mSim.SetForward(mFwd);
                VisitSituation v = mGuest ? null : VisitSituation.FindVisitSituationInvolvingGuest(mSim);
                if (v != null) v.Exit();  // EA makes a visit of it when a Sim comes onto a home lot
            }
        }

        static bool DfStart(Sim s, Vector3 want)
        {
            Vector3 pos, fwd;
            if (!Sims3.Gameplay.GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(want), out pos, out fwd)) return false;
            if (BuFlat(pos, want) > 1.5f || Math.Abs(pos.y - want.y) > 0.5f) return false;
            s.SetPosition(pos);
            return true;
        }

        // Puts both Sims 1.8 to 3.2 m out from the door on side s; the second one finds a spot beside the first.
        static bool DfStarts(CommonDoor d, Vector3 f, int s)
        {
            // Inner rooms are small and furnished: nearer and further places too, on the doorway's line or 1 m to a side.
            float[] outs = { 2.5f, 1.8f, 3.2f }, sides = { 0f, 1f, -1f };
            bool found = false;
            foreach (float a in outs)
                foreach (float b in sides)
                {
                    if (found) break;
                    Vector3 want = new Vector3(d.Position.x + f.x * s * a + f.z * b, d.Position.y, d.Position.z + f.z * s * a - f.x * b);
                    found = DfStart(sDfHh, want) && DfStart(sDfNpc, want);
                }
            if (!found) return false;
            sDfStart = sDfHh.Position;
            sDfNpcStart = sDfNpc.Position;
            return true;
        }

        static string DfSetup(string group)
        {
            string head = "dooradj force setup " + group + ": ";
            Lot lot = DfLot();
            if (lot == null) return head + "FAILED: no selected Sim with a lot";
            DfClean();
            sDfGroup = group;
            sDfPlans = 0;
            sDfHh = DfPick(true, lot);
            sDfNpc = DfPick(false, lot);
            if (sDfHh == null || sDfNpc == null) return head + "FAILED: no " + (sDfHh == null ? "household Sim" : "NPC") + " young adult or adult on its own feet";
            DfPlaceOf hh = new DfPlaceOf(sDfHh), npc = new DfPlaceOf(sDfNpc);
            try { return head + (group == "jig" ? DfSetupJig(lot, sDfHh) : DfSetupObj(lot, group)); }
            finally { try { hh.Back(); } finally { npc.Back(); } }
        }

        static string DfSetupObj(Lot lot, string group)
        {
            List<GameObject> srcs = new List<GameObject>();
            List<ResourceKey> keys = new List<ResourceKey>();
            if (group == "slot")
            {
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>())
                {
                    if (srcs.Count >= 6) break;
                    if (o == null || !o.InWorld || o is Sim || o is CommonDoor || o.InInventory || !BuObjOk(o)) continue;
                    Slot[] rs = o.GetRoutingSlots();
                    if (rs == null || rs.Length < 2 || keys.Contains(o.GetResourceKey())) continue;
                    bool alts = false;
                    foreach (Slot w in rs) if (w != Slot.None && DaAltSlots(o, w, sDfHh) != null) { alts = true; break; }
                    if (alts) { srcs.Add(o); keys.Add(o.GetResourceKey()); }
                }
            }
            else
            {
                foreach (Fridge f in Sims3.Gameplay.Queries.GetObjects<Fridge>()) if (f != null && f.InWorld && srcs.Count < 2) srcs.Add(f);
            }
            if (srcs.Count == 0) return "FAILED: no " + (group == "slot" ? "object with two approach slots on one face" : "fridge") + " in the world to copy";
            string why = "";
            foreach (GameObject src in srcs)
            {
                GameObject o = DfCopy(src);
                if (o == null) { why = "copy of " + src.GetType().Name + " not made"; continue; }
                if (DfPlace(o, lot, group == "slot", out why))
                {
                    sDfObj = o;
                    return "object " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + " at " + BuAt(o.Position) + " slot " + sDfSlot + ", "
                        + sDfDoor.GetType().Name + " " + BuFlat(sDfDoor.Position, o.Position).ToString("0.0") + " m; plans " + sDfPlans + "; setup ok";
                }
                why = src.GetType().Name + ": " + why;
            }
            return "FAILED: " + why + " (plans " + sDfPlans + ")";
        }

        static bool DfJigTest(Sim sim, bool doors)
        {
            uint n = 0;
            ObjectPlacementError[] e = new ObjectPlacementError[8];
            TestObjectPlacementBooleans opt = TestObjectPlacementBooleans.Routable;
            if (doors) opt = (TestObjectPlacementBooleans)DoorAdjCore.WithDoorsAllowed((uint)opt);
            return World.TestObjectPlacement(sDfJig.ObjectId, opt, new ObjectGuid[] { sim.ObjectId }, sDfJigPos, sDfJigRot, 8u, ref n, ref e);
        }

        // Spots in front of each door (0.4 / 0.7 / 1.0 m out, on the doorway's line or 0.4 m to a side), facing out: the first
        // the jig is refused on as EA tests it (Umbrella.RouteToUpgradeJig: Routable, the Sim ignored) and passes on with
        // AllowInFrontOfDoors.
        static string DfSetupJig(Lot lot, Sim sel)
        {
            sDfJig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("umbrellaUpgrade_jig", ProductVersion.EP8) as GameObject;
            string kind = "umbrella upgrade jig";
            if (sDfJig == null) { sDfJig = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as GameObject; kind = "two-person social jig (no EP8)"; }
            if (sDfJig == null) return "FAILED: no jig made";
            sDfMade.Add(sDfJig);
            float[] outs = { 0.4f, 0.7f, 1.0f }, sides = { 0f, -0.4f, 0.4f };
            foreach (CommonDoor d in DfDoors(lot))
            {
                Vector3 f = d.ForwardVector;
                float n = (float)Math.Sqrt(f.x * f.x + f.z * f.z);
                if (n < 0.01f) continue;
                f = new Vector3(f.x / n, 0f, f.z / n);
                Vector3 r = new Vector3(f.z, 0f, -f.x);
                for (int s = 1; s >= -1; s -= 2)
                    foreach (float a in outs)
                        foreach (float b in sides)
                        {
                            sDfJigPos = new Vector3(d.Position.x + f.x * s * a + r.x * b, d.Position.y, d.Position.z + f.z * s * a + r.z * b);
                            sDfJigRot = Quaternion.MakeFromForwardVector(new Vector3(f.x * s, 0f, f.z * s));
                            if (!DfJigTest(sel, false) && DfJigTest(sel, true) && !DfJigTest(sDfNpc, false) && DfJigTest(sDfNpc, true))
                            {
                                sDfDoor = d;
                                return kind + " at " + BuAt(sDfJigPos) + ", " + d.GetType().Name + " " + a.ToString("0.0") + " m; setup ok";
                            }
                        }
            }
            return "FAILED: no spot in front of a door where only the door's keep-clear area refuses the " + kind;
        }

        // The case once more for one Sim, who stands on its start spot meanwhile.
        static string DfCaseAt(bool hh, bool slotGroup)
        {
            Sim sim = DfWho(hh);
            if (!DfFree(sim)) return "sits, lies or rides now";
            DfPlaceOf was = new DfPlaceOf(sim);
            try { sim.SetPosition(hh ? sDfStart : sDfNpcStart); return DfCase(sim, sDfObj, sDfSlot, slotGroup); }
            finally { was.Back(); }
        }

        static string DfGate()
        {
            Sim sel = sDfHh;
            if (sel == null || sel.HasBeenDestroyed || sDfNpc == null || sDfNpc.HasBeenDestroyed) return "dooradj force gate FAILED: setup not made";
            if (sDfGroup == "jig")
            {
                if (sDfJig == null) return "dooradj force gate FAILED: no jig";
                bool okSel = !DfJigTest(sel, false) && DfJigTest(sel, true), okNpc = !DfJigTest(sDfNpc, false) && DfJigTest(sDfNpc, true);
                return "dooradj force gate jig: household " + (okSel ? "ok" : "no case") + ", npc " + (okNpc ? "ok" : "no case") + (okSel && okNpc ? "; gate ok" : "; gate FAILED");
            }
            if (sDfObj == null || !BuObjOk(sDfObj)) return "dooradj force gate FAILED: no object";
            bool slotGroup = sDfGroup == "slot";
            string a = DfCaseAt(true, slotGroup), b = DfCaseAt(false, slotGroup);
            if (sDfGroup == "snap")
            {
                // the snap needs only the game's failed plan; the doorway retry result is not needed
                if (a == "fails also with the doorway area ignored") a = "";
                if (b == "fails also with the doorway area ignored") b = "";
            }
            return "dooradj force gate " + sDfGroup + ": household " + (a.Length == 0 ? "ok" : a) + ", npc " + (b.Length == 0 ? "ok" : b)
                + (a.Length == 0 && b.Length == 0 ? "; gate ok" : "; gate FAILED");
        }

        static string DfClean()
        {
            int n = 0;
            foreach (GameObject o in sDfMade) if (o != null && !o.HasBeenDestroyed) { o.Destroy(); n++; }
            sDfMade.Clear();
            sDfObj = null; sDfJig = null; sDfDoor = null; sDfSlot = Slot.None;
            return "dooradj force clean: " + n + " objects removed";
        }

        static Sim DfWho(bool hh) { return hh ? sDfHh : sDfNpc; }

        // The arm's counters for one switch: [would, fixed] slots as DaResult prints them (NPC = total minus household).
        static int DfDelta(int[] c, int total, int hhSlot, bool hh)
        {
            int now = hh ? c[hhSlot] : c[total] - c[hhSlot];
            int was = sDfBase.Length > total ? (hh ? sDfBase[hhSlot] : sDfBase[total] - sDfBase[hhSlot]) : 0;
            return now - was;
        }

        static string DfVerdict(bool on, bool ok, int would, int fix)
        {
            if (!on) return ok ? "NOBUG" : would > 0 ? "BROKEN" : "NOCASE";
            return ok && fix > 0 ? "FIXED" : ok ? "NOCASE" : "BROKEN";
        }

        static string DfArm(string group, bool hh)
        {
            Sim sim = DfWho(hh);
            string sw = "dooradj" + group + (hh ? "hh" : "");
            if (sim == null || sim.HasBeenDestroyed) return sw + " force: no Sim (setup not made)";
            if (group == "jig" ? sDfJig == null : sDfObj == null) return sw + " force: setup not made";
            bool on = ShortcutOn(sw);
            int[] c = PatchCounters();
            sDfBase = (int[])c.Clone();
            bool ok;
            string what;
            int would, fix;
            if (group == "jig")
            {
                DaJigScope prev = sDaJigScope;
                sDaJigScope = DaJigEnter(sim, null, sDfDoor, kDjUmbrella);  // as the Umbrella.RouteToUpgradeJig swap opens it
                try { ok = DfJigTest(sim, false); }
                finally { sDaJigScope = prev; }
                what = "jig at " + BuAt(sDfJigPos) + " in front of " + sDfDoor.GetType().Name + ": placement " + (ok ? "passes" : "refused");
                would = DfDelta(c, kDjWould, kDjWouldHh, hh);
                fix = DfDelta(c, kDjAllowed, kDjAllowedHh, hh);
            }
            else
            {
                if (!DfFree(sim)) return sw + " force: the Sim sits, lies or rides now; verdict: NOCASE";
                RoutePlanResult r;
                DfPlaceOf was = new DfPlaceOf(sim);
                try
                {
                    sim.SetPosition(hh ? sDfStart : sDfNpcStart);
                    Route t = sim.CreateRoute();
                    t.DoRouteFail = false;
                    r = t.PlanToSlot(sDfObj, sDfSlot);  // the game's RouteToSlot plan; RouteBackoff's Plan hook runs DaAfterPlan
                }
                finally { was.Back(); }
                ok = r.Succeeded();
                what = sDfObj.GetType().Name + " 0x" + sDfObj.ObjectId.Value.ToString("X") + " " + sDfSlot + " by " + sDfDoor.GetType().Name + ": plan " + (ok ? "ok" : r.mType.ToString());
                would = DfDelta(c, kDaWould, kDaWouldHh, hh);
                fix = group == "port" ? DfDelta(c, kDaPortOk, kDaPortHh, hh) : DfDelta(c, kDaSlotOk, kDaSlotHh, hh);
            }
            return sw + " force (switch " + (on ? "on" : "off") + "): " + (hh ? "household" : "npc") + " -> " + what
                + ", deltas would " + would + " fixed " + fix + "; verdict: " + DfVerdict(on, ok, would, fix);
        }

        // The failed plan and the decision on it, as SimRoutingComponent.DoRoute's hook makes them. BuBegin moves nothing.
        static string DfSnap(bool hh)
        {
            Sim sim = DfWho(hh);
            string sw = "dooradjsnap" + (hh ? "hh" : "");
            if (sim == null || sim.HasBeenDestroyed || sDfObj == null) return sw + " force: setup not made";
            if (!DfFree(sim)) return sw + " force: the Sim sits, lies or rides now; verdict: NOCASE";
            bool on = ShortcutOn(sw);
            int[] c = PatchCounters();
            sDfBase = (int[])c.Clone();
            sBuCool.Remove(BuCoolKey(sim, sDfObj));  // a decision on this copy a moment ago does not count
            RoutePlanResult r;
            BuCase k = null;
            DfPlaceOf was = new DfPlaceOf(sim);
            try
            {
                sim.SetPosition(hh ? sDfStart : sDfNpcStart);
                Route t = sim.CreateRoute();
                t.DoRouteFail = false;
                r = t.PlanToSlot(sDfObj, sDfSlot);
                if (!r.Succeeded()) k = BuBegin(sim, t);
            }
            finally { was.Back(); sBuCool.Remove(BuCoolKey(sim, sDfObj)); }
            int would = DfDelta(c, kDaSnapWould, kDaSnapWouldHh, hh), cases = DfDelta(c, kDaSnapCases, kDaSnapHh, hh);
            bool taken = k != null && k.Door;
            string v = r.Succeeded() ? "NOCASE" : k != null && !k.Door ? "NOCASE" : DfVerdict(on, taken, would, cases);
            return sw + " force (switch " + (on ? "on" : "off") + "): " + (hh ? "household" : "npc") + " -> " + sDfObj.GetType().Name + " " + sDfSlot + " by " + sDfDoor.GetType().Name
                + ": plan " + r.mType + ", " + (taken ? "taken for grace, walk or snap" : k != null ? "taken by another fix" : "left to the game's route failure")
                + ", deltas would " + would + " cases " + cases + "; verdict: " + v;
        }
    }
}
