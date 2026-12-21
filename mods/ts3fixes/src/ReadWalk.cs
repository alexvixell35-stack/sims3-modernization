using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // readwalk (docs/686 §22, default off). The parent of a bedtime story walks twice and stands in between.
    //
    // [verified, decompiled] Bed.Bed_ReadToSleep.Run (parent; Target = the child): once the child's head is its
    // Bed_BeReadToSleep half and the child is moving into a bed, the parent walks to 3-5 m of the bed
    // (Sim.RouteToObjectRadialRange(bed, 3, 5); only when farther than 5 m or standing on a routing slot's footprint),
    // then loops LoopIdle + Sleep(0) until the child's half runs (the child is in the bed), and only then walks to the
    // sit slot of the child's part (RouteToSlot(part.RouteTarget, part.RoutingSlotForSit)). The child's part is chosen by
    // EnterRelaxing when it reaches the bed (mEntryPart; Bed.SetContainedObject claims it).
    // Fix: as soon as the child's part is known (claimed, EnterRelaxing's entry part, or the bed's only part) the parent
    // walks straight to that part's sit slot: in place of the 3-5 m walk (RouteToObjectRadialRange hook) or from inside
    // the idle loop (LoopIdle hook, the parent's own task). EA's last RouteToSlot then finds the parent there. The game's
    // path stays when the sit slot lies within 0.7 m of the child's way (its position to its entry slot), the part has
    // no sit slot, or the plan fails (planned with DoRouteFail off: no route-fail balloon; EA then walks as before). One
    // try per story.
    // Scope: one switch for every Sim, household included (user-approved 2026-11-24). Off = compare mode: counted.
    // readlane / readlanehh (docs/686 §22.8, default off, RlTry below): a parent idling on a portal lane end steps off it.
    // readwalklog writes one line per act. Counters 4590-4595, readlane 27273-27278 (were 6020-6025, taken on upstream/main). Check: ReadWalkCheck. Swaps: Sim.LoopIdle (its step in LoopIdleHook.cs),
    // Sim.RouteToObjectRadialRange (both with a stub).
    public static partial class Fixes
    {
        const int kRwWalkFar = 4590, kRwWalkNear = 4591, kRwWould = 4592, kRwKept = 4593, kRwFailed = 4594, kRwErrors = 4595;
        const int kRlCases = 27273, kRlStepped = 27274, kRlWould = 27275, kRlExempt = 27276, kRlNoSpot = 27277, kRlErrors = 27278;

        static readonly Type sRwType = typeof(Bed).GetNestedType("Bed_ReadToSleep", BindingFlags.NonPublic);
        static readonly Type sRwEnterType = typeof(Bed).Assembly.GetType("Sims3.Gameplay.Objects.Beds.EnterRelaxing");
        static readonly FieldInfo sRwEntryPart = sRwEnterType != null ? sRwEnterType.GetField("mEntryPart", kInstAll) : null;
        static readonly Dictionary<ulong, bool> sRwTried = new Dictionary<ulong, bool>();  // Bed_ReadToSleep instance ids with a decision
        static readonly Dictionary<ulong, bool> sRlTried = new Dictionary<ulong, bool>();  // readlane: the same, for the lane-end test
        static readonly List<Vector3> sRlEnds = new List<Vector3>();
        static readonly LineCapCore sRwCap = new LineCapCore(20, 60000, 300);
        static readonly string[] kRwWhy = { "", "", "no sit slot", "sit slot on the child's way", "" };
        static string sRwLast = "", sRwLastError = "", sRwMissing = "";

        static void ApplyReadWalk()
        {
            sRwMissing = (sRwType == null ? "Bed.Bed_ReadToSleep " : "") + (sRwEntryPart == null ? "EnterRelaxing.mEntryPart " : "");
            if (!sLoopIdleSwapped) sRwMissing += "Sim.LoopIdle ";  // the step runs in LoopIdleHook (LoopIdleHook.cs)
            if (!Patch(typeof(Sim), "RouteToObjectRadialRange", new Type[] { typeof(IGameObject), typeof(float), typeof(float) }, typeof(RwRadialHook), "RadialHook", "RadialOrig"))
                sRwMissing += "Sim.RouteToObjectRadialRange";
            sRwMissing = sRwMissing.Trim();
            if (sRwMissing.Length > 0) AppliedLog().Add("readwalk: not found: " + sRwMissing);
        }

        // readwalk (docs/686 §22): the story's parent idles while the child gets into bed: walk to the sit slot now.
        // Sim.LoopIdle step, before the idle (LoopIdleHook, LoopIdleHook.cs)
        static void RwIdleBefore(Sim me)
        {
            if (sRwType != null && me.InteractionQueue != null)
            {
                InteractionInstance ii = me.InteractionQueue.GetCurrentInteraction();
                if (ii != null && ii.GetType() == sRwType) { RwTry(me, ii, null); RlTry(me, ii); }
            }
        }

        // readwalk: the 3-5 m walk to the child's bed becomes the walk to the sit slot when the part is known.
        public class RwRadialHook
        {
            public bool RadialHook(IGameObject destObj, float minRadius, float maxRadius)
            {
                Sim me = (Sim)(object)this;
                if (sRwType != null && destObj is Bed && me.InteractionQueue != null)
                {
                    InteractionInstance ii = me.InteractionQueue.GetCurrentInteraction();
                    if (ii != null && ii.GetType() == sRwType && RwTry(me, ii, (Bed)destObj)) return true;
                }
                return RadialOrig(destObj, minRadius, maxRadius);
            }

            public bool RadialOrig(IGameObject destObj, float minRadius, float maxRadius) { return false; }  // receives the original body
        }

        static void RwLine(string text)
        {
            sRwLast = text;
            if (ShortcutOn("readwalklog") && sRwCap.Take(System.Environment.TickCount)) DiagLine("readwalk: " + text);
        }

        // True = the parent walked to the sit slot (the radial walk is skipped). No catch round the walk: a reset must
        // unwind the Sim's stack.
        static bool RwTry(Sim me, InteractionInstance ii, Bed far)
        {
            if (sRwTried.ContainsKey(ii.Id)) return false;
            Sim child = ii.Target as Sim;
            InteractionInstance link = ii.LinkedInteractionInstance;
            if (child == null || link == null || child.InteractionQueue == null || Simulator.CurrentTask != me.ObjectId) return false;
            BedData part = null;
            GameObject target = null;
            Slot slot = Slot.None;
            string geo = "";  // where the sit slot, the child and its entry slot lie (readwalklog: why a story is kept)
            int step;
            try
            {
                bool childIn = child.CurrentInteraction == link;
                if (!childIn && child.InteractionQueue.GetHeadInteraction() != link) return false;  // the child's way to a bed is not the story's yet
                InteractionInstance trans = child.InteractionQueue.TransitionInteraction;
                Bed bed = far ?? (trans != null ? trans.Target as Bed : null);
                if (bed == null || bed.PartComp == null) return false;  // the child is not on its way to a bed yet
                part = bed.PartComp.GetPartSimIsIn(child);
                if (part == null && trans != null && sRwEntryPart != null && trans.GetType() == sRwEnterType) part = sRwEntryPart.GetValue(trans) as BedData;
                if (part == null && bed.PartComp.PartDataList.Count == 1) foreach (BedData p in bed.PartComp.PartDataList.Values) part = p;
                float clear = 0f;
                if (part != null && part.RoutingSlot != null && part.RoutingSlot.Length > 0)
                {
                    slot = part.RoutingSlotForSit;
                    target = part.RouteTarget;
                    if (slot != Slot.None && target != null)
                    {
                        Vector3 sp = target.GetPositionOfSlot(slot), cp = child.Position;
                        Vector3 ep = part.ContainedSim == child ? cp : target.GetPositionOfSlot(part.RoutingSlot[0]);
                        clear = ReadWalkCore.SegDistSq(sp.x, sp.z, cp.x, cp.z, ep.x, ep.z);
                        geo = "; " + slot + " " + sp.x.ToString("F1") + "/" + sp.z.ToString("F1") + ", child " + cp.x.ToString("F1") + "/" + cp.z.ToString("F1")
                            + ", entry " + part.RoutingSlot[0] + " " + ep.x.ToString("F1") + "/" + ep.z.ToString("F1") + ", " + System.Math.Sqrt(clear).ToString("F2") + " m off the way";
                    }
                }
                step = ReadWalkCore.Step(childIn, part != null, slot != Slot.None && target != null, clear);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RwError(e); sRwTried[ii.Id] = true; return false; }
            if (step == ReadWalkCore.kWaitPart || step == ReadWalkCore.kKeepChildIn) return false;  // later, or EA walks now anyway
            if (sRwTried.Count >= 256) sRwTried.Clear();
            sRwTried[ii.Id] = true;
            int[] c = PatchCounters();
            string who = me.FullName + " to " + child.FullName + "'s bed (" + (far != null ? "instead of the 3-5 m walk" : "while the child gets in") + ")" + geo;
            if (step != ReadWalkCore.kWalk) { c[kRwKept]++; RwLine("kept, " + kRwWhy[step] + ": " + who); return false; }
            if (!ShortcutOn("readwalk")) { c[kRwWould]++; RwLine("would walk: " + who); return false; }
            Route r = me.CreateRoute();
            r.DoRouteFail = false;
            if (!r.PlanToSlot(target, slot).Succeeded()) { c[kRwFailed]++; RwLine("plan failed, the game's walk: " + who); return false; }
            if (!me.DoRoute(r)) { c[kRwFailed]++; RwLine("walk ended early, the game's walk: " + who); return false; }
            c[far != null ? kRwWalkFar : kRwWalkNear]++;
            RwLine("walked: " + who);
            return true;
        }

        // readlane / readlanehh (docs/686 §22.8, default off). [verified, decompiled Bed.Bed_ReadToSleep.Run] While the
        // child walks to the bed the parent idles where it stands; EA moves it first only when it is farther than 5 m or
        // stands on one of the bed's routing slot footprints, so that it is not in the child's way. A parent that stopped
        // on a door's lane end (often where the 3-5 m walk ends, just inside the bedroom door) is in the child's way all
        // the same: a standing Sim's footprint fails the lane-end cell test of every plan's portal edge (0x634500 ->
        // 0x6338A0, docs/686 §7a), so the child's stand-and-wait replans answer DestinationPortalLocked with no blocker,
        // nothing is pushed, and both wait until the timeout fails the child's route (s2852: Martina Collins, 3 x 21
        // sim-min, Rosemarie on the far lane end of the bedroom door). Fix, once per story, in the parent's own idle loop
        // (LoopIdle step): a parent within kLaneEnd of a portal lane end on its floor walks to a free spot of its own
        // room (the game's push plan: same room, rings 2-3 m, away from the lane end first), not near any lane end and
        // not on the bed's routing slot footprints. The story goes on; nothing is pushed, cancelled or teleported.
        // A failed plan or walk keeps the game's wait. Household and selected parents need readlanehh as well.
        static void RlTry(Sim me, InteractionInstance ii)
        {
            if (sRlTried.ContainsKey(ii.Id)) return;
            Sim child = ii.Target as Sim;
            InteractionInstance link = ii.LinkedInteractionInstance;
            if (child == null || link == null || child.InteractionQueue == null || Simulator.CurrentTask != me.ObjectId) return;
            int[] c = PatchCounters();
            Bed bed;
            Vector3 p;
            int step;
            Lot lot = me.LotCurrent;
            try
            {
                InteractionInstance trans = child.InteractionQueue.TransitionInteraction;
                bed = trans != null ? trans.Target as Bed : null;
                bool childToBed = bed != null && child.InteractionQueue.GetHeadInteraction() == link && trans.GetType().Name != "GetOutOfBed";  // EA's own test (the class is internal)
                bool childIn = child.CurrentInteraction == link;
                p = me.Position;
                bool onEnd = false;
                if (!childIn && childToBed && lot != null && !lot.IsWorldLot)
                {
                    PrxLaneEnds(lot, p, sRlEnds);
                    onEnd = PrxNearEnd(sRlEnds, p.x, p.y, p.z, ReadWalkCore.kLaneEnd) >= 0;
                }
                bool on = ShortcutOn("readlane");
                step = ReadWalkCore.LaneStep(childIn, childToBed, onEnd, on, !IsPlayerSim(me) || ShortcutOn("readlanehh"));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RlError(e); sRlTried[ii.Id] = true; return; }
            if (step == ReadWalkCore.kLaneNotYet) return;
            if (sRlTried.Count >= 256) sRlTried.Clear();
            sRlTried[ii.Id] = true;
            if (step == ReadWalkCore.kLaneClear) return;
            c[kRlCases]++;
            string who = me.FullName + " (" + ShlWho(me) + ") waits on a lane end at " + V(p) + " while " + child.FullName + " walks to " + bed.GetType().Name;
            if (step == ReadWalkCore.kLaneWould) { c[kRlWould]++; RwLine("readlane would step off: " + who); return; }
            if (step == ReadWalkCore.kLaneExempt) { c[kRlExempt]++; RwLine("readlane exempt (household, readlanehh off): " + who); return; }
            Slot[] bedSlots;
            try { bedSlots = bed.GetRoutingSlots(); }
            catch (ResetException) { throw; }
            catch (Exception e) { RlError(e); return; }
            Vector3 end = sRlEnds[PrxNearEnd(sRlEnds, p.x, p.y, p.z, ReadWalkCore.kLaneEnd)];
            int plans = 0;
            for (int i = 0; i < PetRelaxCore.kCandidates && plans < kPrxMaxPlans; i++)
            {
                float x, z;
                if (!PetRelaxCore.Candidate(i, p.x, p.z, end.x, end.z, out x, out z) || PrxNearEnd(sRlEnds, x, p.y, z, ReadWalkCore.kLaneSpot) >= 0) continue;
                Vector3 spot = new Vector3(x, p.y, z);
                if (RlOnBedSlot(bed, bedSlots, spot)) continue;  // EA's own rule: not on the bed's routing slots
                Route r = me.CreateRoute();
                if (!r.IsPointRoutable(spot)) continue;
                r.SetValidRooms(lot.LotId, new int[] { me.RoomId });  // the game's push plan: stay in this room
                r.DoRouteFail = false;
                plans++;
                if (!r.PlanToPoint(spot).Succeeded()) continue;
                bool ok = me.DoRoute(r);  // no catch round the walk: a reset must unwind the Sim's stack
                Vector3 now = me.Position;
                if (!ok || PrxNearEnd(sRlEnds, now.x, now.y, now.z, ReadWalkCore.kLaneEnd) >= 0) break;  // stopped on the way: the game's wait as it was
                c[kRlStepped]++;
                RwLine("readlane stepped off: " + who + ", now at " + V(now));
                return;
            }
            c[kRlNoSpot]++;
            RwLine("readlane kept, no free spot or walk (" + plans + " plans): " + who);
        }

        static bool RlOnBedSlot(Bed bed, Slot[] slots, Vector3 at)
        {
            for (int i = 0; slots != null && i < slots.Length; i++)
                if (World.ObjectFootprintContainsPoint(bed.ObjectId, (uint)slots[i], at)) return true;
            return false;
        }

        static void RlError(Exception e)
        {
            int n = PatchCounters()[kRlErrors]++;
            sRwLastError = "readlane: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sRwLastError);
        }

        static void RwError(Exception e)
        {
            int n = PatchCounters()[kRwErrors]++;
            sRwLastError = "readwalk: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sRwLastError);
        }

        // ---- check ----

        static string RwCounters()
        {
            int[] c = PatchCounters();
            return "readwalk: walks to the sit slot: instead of the 3-5 m walk " + c[kRwWalkFar] + ", while the child gets in " + c[kRwWalkNear]
                + "; off: would " + c[kRwWould] + "; kept (no sit slot, slot on the child's way) " + c[kRwKept] + "; plan or walk failed (the game's walk) " + c[kRwFailed]
                + "; errors " + c[kRwErrors] + (sRwLastError.Length > 0 ? " (last: " + sRwLastError + ")" : "") + "; " + GlMembers(sRwMissing)
                + "; readlane (parent on a lane end): cases " + c[kRlCases] + ", stepped off " + c[kRlStepped] + ", would " + c[kRlWould] + ", exempt " + c[kRlExempt]
                + ", no spot or walk " + c[kRlNoSpot] + ", errors " + c[kRlErrors]
                + (sRwLast.Length > 0 ? "; last: " + sRwLast : "");
        }

        // Repro aid (readwalk-force, docs/686 §22.6): the story as autonomy starts it. EA's Sim_ReadToSleep_PickBook, pushed
        // as the parent's own autonomous pick, takes a random book (no picker), then fetches it and runs Bed_ReadToSleep;
        // its menu test hides it while the child is out of bed, its running test does not.
        static string RwForce(string names)
        {
            string[] n = names.Split('|');
            if (n.Length != 2) return "force: Parent Name|Child Name";
            Sim parent = null, child = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s.FullName == n[0]) parent = s;
                else if (s.FullName == n[1]) child = s;
            }
            if (parent == null || child == null) return "force: Sim not found";
            InteractionInstance ia = Sim.Sim_ReadToSleep_PickBook.Singleton.CreateInstance(child, parent, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            bool queued = parent.InteractionQueue.Add(ia);
            return "force: Sim_ReadToSleep_PickBook " + (queued ? "queued" : "refused") + " for " + parent.FullName + " -> " + child.FullName;
        }

        // ReadLaneCheck result: readlane's counters as one log line (queue logRequire reads ts3native.log): would = a parent on a
        // lane end seen with the switch off (the game's idle ran on), fixed = stepped off, errors.
        public static object ReadLaneCheck(string what)
        {
            if (what != "result") return "readlane <result>";
            int[] c = PatchCounters();
            string line = "readlane result (switch " + (ShortcutOn("readlane") ? "on" : "off") + "): would " + kRlWould + "=" + c[kRlWould] + ", fixed " + kRlStepped + "=" + c[kRlStepped]
                + ", errors " + kRlErrors + "=" + c[kRlErrors] + ", cases " + kRlCases + "=" + c[kRlCases] + ", exempt " + kRlExempt + "=" + c[kRlExempt]
                + ", no spot " + kRlNoSpot + "=" + c[kRlNoSpot] + "; hh " + (ShortcutOn("readlanehh") ? "on" : "off");
            DiagLine(line);
            return line;
        }

        // ReadWalkCheck run: the rules with controls. result: the counters and the last line.
        public static object ReadWalkCheck(string what)
        {
            if (what == "result") return RwCounters();
            if (what != null && what.StartsWith("force:")) return RwForce(what.Substring(6));
            if (what != "run") return "readwalk <run|result|force:Parent Name|Child Name>";
            bool on = ShortcutOn("readwalk");
            bool fixedNow = ReadWalkCore.Step(false, true, true, 4f) == ReadWalkCore.kWalk && on;
            bool controls = ReadWalkCore.Step(true, true, true, 4f) == ReadWalkCore.kKeepChildIn && ReadWalkCore.Step(false, false, true, 4f) == ReadWalkCore.kWaitPart
                && ReadWalkCore.Step(false, true, false, 4f) == ReadWalkCore.kKeepNoSlot && ReadWalkCore.Step(false, true, true, 0.1f) == ReadWalkCore.kKeepOnRoute
                && ReadWalkCore.SegDistSq(0f, 1f, -1f, 0f, 1f, 0f) == 1f && ReadWalkCore.SegDistSq(3f, 0f, -1f, 0f, 1f, 0f) == 4f
                && ReadWalkCore.LaneStep(false, true, true, true, true) == ReadWalkCore.kLaneStep && ReadWalkCore.LaneStep(true, true, true, true, true) == ReadWalkCore.kLaneNotYet
                && ReadWalkCore.LaneStep(false, true, false, true, true) == ReadWalkCore.kLaneClear && ReadWalkCore.LaneStep(false, true, true, true, false) == ReadWalkCore.kLaneExempt;
            return "readwalk check (switch " + (on ? "on" : "off") + "): the story's parent walks to the sit slot once the child's part is known=" + fixedNow
                + "; control: child in bed, part unknown, no slot, slot on the child's way kept=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, sRwMissing.Length == 0) + "; " + RwCounters();
        }
    }
}
