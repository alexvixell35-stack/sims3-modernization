using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // slotsealmemo (docs/2010 §2, default off, NPCs only; rules in SlotSealMemoCore.cs).
    //
    // The resort wedding arch at Sparkling Sands (Isla Paradiso): ResortManager.TryHaveWedding sends the couple out of the
    // resort tower and WeddingCeremony.RouteToWeddingArch pushes RouteToWeddingArchSlot on each partner (giver RoutingSlot_0,
    // receiver RoutingSlot_1; the guests go to seats or the 4-20 m cone, never to these slots). Neither slot can be planned
    // to: every logged plan to them failed, in every IP soak since 2026-11-17 (247 failed plans, 244 cut by the unseen
    // deadline, 3 EA "no path" answers of 159-208 ms), also from 0.0-2.1 m beside the arch, where each plan still flooded
    // the resort's ~125 doors until the 220 ms cap (docs/2010 §1). Each of those is a lock918 hitch frame of ~230 ms.
    //
    // With the switch on, a plan to an object's slots that failed with no path after a real search (kMinMs) from within
    // 3 m of a wanted slot, on its level, marks every slot the route wanted as sealed (per object, per "through objects"
    // option, so blockeduse's plan through objects is judged on its own record). A later Route.Plan of an NPC whose every
    // wanted slot is sealed returns that failure at once, as the game's own plan would, and the game's failure path runs
    // (blockeduse: EA's "near the object" walk, the grace, the snap; weddingarchkeep: EA's wedding without the arch).
    // Every 8th such plan runs for real; a plan that reaches a sealed slot drops the entry. An entry dies when its object
    // moves, on any world or lot event and any build/buy enter (WmStamp, SearchStallMemos.cs), and at world quit.
    //
    // Never answered: household, selected and unknown-scope Sims (IsPlayerSim, true on any doubt), stuck-check and
    // own-check plans, a Sim standing on a wanted slot, while build/buy or edit town is open. Recorded from any Sim.
    //
    // Hook: none of its own. RouteBackoffHook.PlanHook asks SsmAnswer next to iafailmemo and calls SsmAfter after the plan,
    // both only when the tuning was on at load (sSsmArmed, ApplySlotSealMemo from ApplyTuned); the switch is read per plan.
    // Counters 9710-9719. Check: SlotSealMemoCheck.
    public static partial class Fixes
    {
        const int kSsmSlot = 9710, kSsmRecorded = 9710, kSsmAnswered = 9711, kSsmMsSaved = 9712, kSsmVerify = 9713, kSsmOpened = 9714,
            kSsmStale = 9715, kSsmHousehold = 9716, kSsmOnSlot = 9717, kSsmErrors = 9718, kSsmNotRecorded = 9719,
            kSsmWould = 21002;  // a plan the switch would record as sealed, runtime switch off (EA's plan kept, nothing stored)
        const int kSsmLogMax = 40;

        sealed class SsmEntry
        {
            public Vector3 Pos;            // the object's position at the record
            public long Stamp;             // WmStamp at the record
            public int Ms, Uses;           // the recorded plan's time; answers since the last real plan
            public object Result;          // the recorded RoutePlanResult (boxed), replayed by the answers
            public readonly List<uint> Slots = new List<uint>();
        }

        static bool sSsmArmed;
        static int sSsmLogged;
        static readonly Dictionary<ulong, SsmEntry> sSsm = new Dictionary<ulong, SsmEntry>();

        static void ApplySlotSealMemo()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed.
            if (sSsmArmed || !Instantiator.kSlotSealMemo) return;
            WmHook();
            World.OnWorldQuitEventHandler += delegate { sSsm.Clear(); };
            sSsmArmed = true;
            AppliedLog().Add("slotsealmemo: armed in Route.Plan (PlanHook)");
        }

        static void SsmLog(string s)
        {
            if (sSsmLogged >= kSsmLogMax) return;
            sSsmLogged++;
            DiagLine("slotsealmemo: " + s);
        }

        static ulong SsmKey(GameObject o, bool through) { return (o.ObjectId.Value << 1) | (through ? 1UL : 0UL); }

        static float SsmFlat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return (float)Math.Sqrt(dx * dx + dz * dz); }

        public partial class RouteBackoffHook
        {
            // the route's wanted slots: (object, slot) pairs with weight above 0; false when the route has none or one is unreadable
            bool SsmSlots(Sim sim, List<GameObject> objs, List<uint> slots, out float nearest, out float dy)
            {
                nearest = float.MaxValue; dy = 0f;
                BuRec rec;
                if (!sBuRecs.TryGetValue(Handle, out rec) || rec.N == 0) return false;
                Vector3 at = sim.Position;
                for (int i = 0; i < rec.N; i++)
                {
                    SlotArrayDestination d = rec.D[i];
                    GameObject o = d != null ? d.mTargetObject as GameObject : null;
                    if (o == null || o.HasBeenDestroyed || d.mSlotTargets == null) return false;
                    if (!(d.Weight > 0f)) continue;
                    foreach (SlotArrayDestination.SlotTarget t in d.mSlotTargets)
                    {
                        if (t == null || t.mSlot == Slot.None || !(t.mWeight > 0f)) continue;
                        Vector3 p = o.GetPositionOfSlot(t.mSlot, sim.SimDescription.AgeGenderSpecies, false);
                        if (!BuValid(p)) return false;
                        objs.Add(o); slots.Add((uint)t.mSlot);
                        float f = SsmFlat(p, at);
                        if (f < nearest) { nearest = f; dy = p.y - at.y; }
                    }
                }
                return slots.Count > 0;
            }

            Sim SsmSim()
            {
                IScriptProxy f = Follower;
                Sim sim = f != null ? f.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) return null;
                if (sStuckIn || sInOwnCheck || sInRoutableCheck || sUfInLeg) return null;  // probes and our own legs plan from elsewhere
                return sim;
            }

            // Route.Plan, before the search: true = res is the remembered failure
            bool SsmAnswer(out RoutePlanResult res)
            {
                res = default(RoutePlanResult);
                if (sSsm.Count == 0 || !ShortcutOn("slotsealmemo") || !WorldMemoMayUse()) return false;
                int[] c = PatchCounters();
                try
                {
                    Sim sim = SsmSim();
                    if (sim == null) return false;
                    List<GameObject> objs = new List<GameObject>();
                    List<uint> slots = new List<uint>();
                    float nearest, dy;
                    if (!SsmSlots(sim, objs, slots, out nearest, out dy)) return false;
                    bool through = GetOption(Sims3.SimIFace.Route.RouteOption.PassThroughObjects);
                    bool all = true, fresh = true;
                    float moved = 0f;
                    long stamp = WmStamp();
                    SsmEntry first = null;
                    for (int i = 0; i < slots.Count && all; i++)
                    {
                        SsmEntry e;
                        if (!sSsm.TryGetValue(SsmKey(objs[i], through), out e) || !e.Slots.Contains(slots[i])) { all = false; break; }
                        if (e.Stamp != stamp) fresh = false;
                        moved = Math.Max(moved, (objs[i].Position - e.Pos).Length());
                        if (first == null) first = e;
                    }
                    int a = SlotSealMemoCore.Answer(!IsPlayerSim(sim), all, fresh, moved, nearest, first != null ? first.Uses : 0);
                    switch (a)
                    {
                        case SlotSealMemoCore.kStale:
                            for (int i = 0; i < objs.Count; i++) sSsm.Remove(SsmKey(objs[i], through));
                            c[kSsmStale]++;
                            return false;
                        case SlotSealMemoCore.kHousehold: c[kSsmHousehold]++; return false;
                        case SlotSealMemoCore.kOnSlot: c[kSsmOnSlot]++; return false;
                        case SlotSealMemoCore.kVerify: first.Uses = 0; c[kSsmVerify]++; return false;
                        case SlotSealMemoCore.kAnswer: break;
                        default: return false;
                    }
                    first.Uses++;
                    c[kSsmAnswered]++;
                    c[kSsmMsSaved] += first.Ms;
                    res = FailFast((RoutePlanResult)first.Result);
                    SsmLog("answered " + sim.FullName + " -> " + objs[0].GetType().Name + " 0x" + objs[0].ObjectId.Value.ToString("X") + ", " + slots.Count + " slot(s)"
                        + (through ? " through objects" : "") + ", " + nearest.ToString("0.0") + " m away, saved ~" + first.Ms + " ms");
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { c[kSsmErrors]++; SsmLog("error " + e.GetType().Name + ": " + e.Message); return false; }
            }

            // Route.Plan, after the search (t0: SrcNowUs at the plan's start)
            void SsmAfter(RoutePlanResult r, uint t0)
            {
                if (!WorldMemoMayUse()) return;
                if (!ShortcutOn("slotsealmemo"))
                {
                    // Switch off at runtime: the same read-only record test, only for failed plans (the on path's cost there).
                    if (r.mType != RoutePlanResultType.FailedBecauseNoPathToDestination) return;
                    try
                    {
                        Sim sim = SsmSim();
                        if (sim == null) return;
                        List<GameObject> objs = new List<GameObject>();
                        List<uint> slots = new List<uint>();
                        float nearest, dy;
                        bool slotRoute = SsmSlots(sim, objs, slots, out nearest, out dy);
                        int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                        bool moving = r.mBlockerType == RouteBlockerType.Sim || r.mBlockerType == RouteBlockerType.Vehicle;
                        if (SlotSealMemoCore.Record(true, moving, slotRoute, nearest, dy, ms) == SlotSealMemoCore.kRecYes) PatchCounters()[kSsmWould]++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kSsmErrors]++; }
                    return;
                }
                bool ok = r.mType == RoutePlanResultType.Succeeded;
                if (ok && sSsm.Count == 0) return;
                int[] c = PatchCounters();
                try
                {
                    Sim sim = SsmSim();
                    if (sim == null) return;
                    List<GameObject> objs = new List<GameObject>();
                    List<uint> slots = new List<uint>();
                    float nearest, dy;
                    bool slotRoute = SsmSlots(sim, objs, slots, out nearest, out dy);
                    bool through = GetOption(Sims3.SimIFace.Route.RouteOption.PassThroughObjects);
                    if (ok)
                    {
                        // a plan reached slots of a sealed object: that record no longer holds
                        for (int i = 0; i < objs.Count; i++)
                            if (sSsm.Remove(SsmKey(objs[i], through))) { c[kSsmOpened]++; SsmLog("opened " + objs[i].GetType().Name + " 0x" + objs[i].ObjectId.Value.ToString("X") + ", " + sim.FullName + " reached a slot"); }
                        return;
                    }
                    int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                    bool moving = r.mBlockerType == RouteBlockerType.Sim || r.mBlockerType == RouteBlockerType.Vehicle;
                    int d = SlotSealMemoCore.Record(r.mType == RoutePlanResultType.FailedBecauseNoPathToDestination, moving, slotRoute, nearest, dy, ms);
                    if (d == SlotSealMemoCore.kRecNo) return;
                    if (d != SlotSealMemoCore.kRecYes) { c[kSsmNotRecorded]++; return; }
                    if (sSsm.Count >= SlotSealMemoCore.kMax) sSsm.Clear();
                    long stamp = WmStamp();
                    for (int i = 0; i < objs.Count; i++)
                    {
                        ulong key = SsmKey(objs[i], through);
                        SsmEntry e;
                        if (!sSsm.TryGetValue(key, out e) || e.Stamp != stamp || (objs[i].Position - e.Pos).Length() > SlotSealMemoCore.kMovedM)
                        {
                            e = new SsmEntry();
                            sSsm[key] = e;
                        }
                        e.Pos = objs[i].Position; e.Stamp = stamp; e.Ms = ms; e.Uses = 0; e.Result = r;
                        if (!e.Slots.Contains(slots[i])) e.Slots.Add(slots[i]);
                    }
                    c[kSsmRecorded]++;
                    SsmLog("sealed " + objs[0].GetType().Name + " 0x" + objs[0].ObjectId.Value.ToString("X") + " at " + BuAt(objs[0].Position) + ", " + slots.Count + " slot(s)"
                        + (through ? " through objects" : "") + ": " + sim.FullName + " failed " + r.mType + " (blocker " + r.mBlockerType + ") from " + nearest.ToString("0.0") + " m in " + ms + " ms");
                }
                catch (ResetException) { throw; }
                catch (Exception e) { c[kSsmErrors]++; SsmLog("error " + e.GetType().Name + ": " + e.Message); }
            }
        }

        // Harness check (agent "check slotsealmemo [probe]"): the rules as the game build sees them; "probe" also places a
        // wedding arch next to the active Sim when the lot has none (deleted again) and plans the active Sim to its two
        // routing slots, strict and through objects, to tell an arch that cannot be planned to anywhere from one lot's placement.
        public static object SlotSealMemoCheck(string what)
        {
            if (what == "result")
            {
                // also to ts3native.log (a queue's logRequire reads the log)
                int[] k = PatchCounters();
                string line = "slotsealmemo result (switch " + (ShortcutOn("slotsealmemo") ? "on" : "off") + "): would " + kSsmWould + "=" + k[kSsmWould]
                    + ", fixed " + kSsmAnswered + "=" + k[kSsmAnswered] + ", errors " + kSsmErrors + "=" + k[kSsmErrors] + ", recorded " + kSsmRecorded + "=" + k[kSsmRecorded]
                    + ", verify " + kSsmVerify + "=" + k[kSsmVerify] + ", opened " + kSsmOpened + "=" + k[kSsmOpened];
                DiagLine(line);
                return line;
            }
            bool rec = SlotSealMemoCore.Record(true, false, true, 0.4f, 0f, 240) == SlotSealMemoCore.kRecYes;
            bool ctlFast = SlotSealMemoCore.Record(true, false, true, 0.4f, 0f, 0) == SlotSealMemoCore.kRecFast;
            bool ctlFar = SlotSealMemoCore.Record(true, false, true, 40f, 0f, 240) == SlotSealMemoCore.kRecFar;
            bool ctlSim = SlotSealMemoCore.Record(true, true, true, 0.4f, 0f, 240) == SlotSealMemoCore.kRecNo;
            bool ans = SlotSealMemoCore.Answer(true, true, true, 0f, 40f, 0) == SlotSealMemoCore.kAnswer;
            bool ctlHh = SlotSealMemoCore.Answer(false, true, true, 0f, 40f, 0) == SlotSealMemoCore.kHousehold;
            bool ctlStale = SlotSealMemoCore.Answer(true, true, false, 0f, 40f, 0) == SlotSealMemoCore.kStale;
            bool ok = rec && ctlFast && ctlFar && ctlSim && ans && ctlHh && ctlStale;
            int[] c = PatchCounters();
            string s = (ok ? "OK" : "FAIL") + " slotsealmemo: record " + rec + ", fast " + ctlFast + ", far " + ctlFar + ", sim blocker " + ctlSim
                + ", answer " + ans + ", household " + ctlHh + ", stale " + ctlStale + "; armed " + sSsmArmed + ", switch " + ShortcutOn("slotsealmemo")
                + ", entries " + sSsm.Count + ", recorded " + c[kSsmRecorded] + ", answered " + c[kSsmAnswered] + " (~" + c[kSsmMsSaved] + " ms), verify " + c[kSsmVerify]
                + ", opened " + c[kSsmOpened] + ", stale " + c[kSsmStale] + ", errors " + c[kSsmErrors];
            if (what != "probe") return s;
            return s + "; " + SsmProbe();
        }

        static string SsmProbe()
        {
            Sim sim = Sim.ActiveActor;
            Sims3.Gameplay.Core.Lot lot = sim != null ? sim.LotCurrent : null;
            if (lot == null) return "probe: no active Sim on a lot";
            Sims3.Gameplay.Objects.Decorations.WeddingArch arch = null;
            foreach (Sims3.Gameplay.Objects.Decorations.WeddingArch a in lot.GetObjects<Sims3.Gameplay.Objects.Decorations.WeddingArch>()) { arch = a; break; }
            bool placed = arch == null;
            if (placed)
            {
                string why;
                arch = WaPlaceArch(sim, lot, out why);
                if (arch == null) return "probe: no arch (" + why + ")";
            }
            try
            {
                string s = "probe arch 0x" + arch.ObjectId.Value.ToString("X") + " at " + BuAt(arch.Position) + (placed ? " (placed by the check)" : " (the lot's own)") + ", Sim at " + BuAt(sim.Position);
                foreach (Slot slot in new Slot[] { Slot.RoutingSlot_0, Slot.RoutingSlot_1 })
                    foreach (bool through in new bool[] { false, true })
                    {
                        Route r = sim.CreateRoute();
                        r.DoRouteFail = false;
                        if (through) r.SetOption(Route.RouteOption.PassThroughObjects, true);
                        int t0 = System.Environment.TickCount;
                        r.PlanToSlot(arch, slot);
                        RoutePlanResult pr = r.PlanResult;
                        s += "; " + slot + (through ? " through objects" : "") + " at " + BuAt(arch.GetPositionOfSlot(slot)) + ": " + pr.mType + " blocker " + pr.mBlockerType
                            + ", " + unchecked(System.Environment.TickCount - t0) + " ms";
                    }
                return s;
            }
            finally { if (placed) arch.Destroy(); }
        }
    }
}
