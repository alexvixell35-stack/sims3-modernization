using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Routing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Which part (seat, bed side) of an object a Sim walks to (docs/981). Three switches, each with a household variant,
    // default on but rslothide(hh) and rslotlog; off = compare mode (counted, nothing changed). Rules in RouteSlotCore.cs.
    //
    // [verified, decompiled] SimRoutingComponent.RouteToUnusedPart (beds, sofas, benches, sectionals, sauna, trampoline)
    // calls PlanToUnusedPart, which adds one slot destination per part with a weight: 0 in use, 250 another Sim is walking
    // to it, 1000 the preferred part, 500 any other free part; plus a "near the object" ring (weight 0.001) while the Sim is
    // far. It also registers a one-time segment-complete callback that runs PlanToUnusedPart again (lastSegment) on the
    // same route, so the next replan of the walk (after a door, an obstacle) uses the new weights. The planner takes the
    // highest weight it can reach (docs/99 §4.1, docs/98 §8.4).
    //
    // rslotfull / rslotfullhh: PlanToUnusedPart computes "some part weighs more than 0" and never reads it. With every
    //   part taken the Sim plans and walks anyway (to the ring, or a taken part) and fails there. Logs: 1,145 walks to an
    //   object with no free part left after the walk (mean 11.6 m, 174 logs, up to 34 times per Sim and bed in one run;
    //   slotretry "no free slot" lines). Fix: with every part taken at the start (none holding the Sim) and the Sim's own
    //   pick, RouteToUnusedPart answers false at once: no walk, no shrug (EA's end result without the walk). A player's
    //   order keeps EA's walk and shrug.
    // rslotclaim / rslotclaimhh: the "another Sim walks to it" test reads part.Container.RoutingReferenceList and matches
    //   the walker's planned slot by name only. (a) DoRoute files the walker under the route's destination object, which
    //   PlanToUnusedPart sets to the last part's container, so on a seating group (sectional pieces, benches side by side)
    //   a walker is filed under the wrong piece: a claim is missed on its piece and a same-named slot of the last piece
    //   counts as claimed. (b) The Sim's own walk counts: in the segment-complete re-plan the walker is in that list with
    //   its own plan, so its own target part weighs 250 (the claim test comes before the preference) and any other free
    //   part (500) wins: a Sim coming through a door switches to another seat or the far bed side. Fix: for the length of
    //   the game's PlanToUnusedPart call, each container's list holds exactly the other Sims whose plan ends on one of its
    //   parts' slots (name and place within 0.5 m); the lists are put back as they were right after. EA's own code then
    //   weighs the parts.
    // rslotnear / rslotnearhh: a bed's preferred side (1000) is the side nearest by air to where the Sim stands
    //   (GetPartClosestToHit without a click), so from the next room the Sim walks around the bed to the wall side. For
    //   the Sim's own picks, a preference that equals that by-air answer is dropped (every free side 500): the planner's
    //   tie rule then takes the side it reaches first [inferred from docs/98 §8.4 and docs/99 §4.1, not measured]. A
    //   click on a side, or a preference other than the by-air nearest one, stays. Beds only (a seat choice may be on
    //   purpose: next to a partner).
    // Hooks: RouteToUnusedPart through slotretry's swap (SlotRetry.cs PartsHook calls RslPartsPre first); a new swap of
    // SimRoutingComponent.PlanToUnusedPart (static, with a stub). rslotlog writes one line per case. Counters 6580-6611.
    // Check: RouteSlotCheck.
    public static partial class Fixes
    {
        const int kRslFullCases = 6580, kRslFullSkip = 6581, kRslFullWould = 6582, kRslFullDirected = 6583, kRslFullExempt = 6584;
        const int kRslClaimPlans = 6590, kRslClaimSelf = 6591, kRslClaimFalse = 6592, kRslClaimMissed = 6593, kRslClaimApplied = 6594,
            kRslClaimWould = 6595, kRslClaimExempt = 6596, kRslClaimMoved = 6597;
        const int kRslNearCases = 6600, kRslNearDrop = 6601, kRslNearWould = 6602, kRslNearDirected = 6603, kRslNearKept = 6604, kRslNearExempt = 6605;
        const int kRslErrors = 6610, kRslLines = 6611;
        const int kRslListCases = 6612, kRslListFiltered = 6613, kRslListWould = 6614, kRslListExempt = 6615, kRslListFallback = 6616, kRslListAllClaimed = 6617;
        const int kRslHideCases = 6700, kRslHideOnePlan = 6701, kRslHideWould = 6702, kRslHideExempt = 6703, kRslHideNoPath = 6704, kRslHideTaken = 6705;
        const int kRslDustCases = 6710, kRslDustNearest = 6711, kRslDustWould = 6712, kRslDustExempt = 6713;

        static readonly LineCapCore sRslCap = new LineCapCore(20, 60000, 400);
        static string sRslLast = "", sRslLastError = "", sRslMissing = "";
        static bool sRslBusy;

        static void ApplyRouteSlot()
        {
            sRslMissing = "";
            if (!Patch(typeof(SimRoutingComponent), "PlanToUnusedPart",
                new Type[] { typeof(Route), typeof(List<PartData>), typeof(PartData), typeof(bool), typeof(bool).MakeByRefType() },
                typeof(RslPlanHook), "PlanHook", "PlanOrig")) sRslMissing = "SimRoutingComponent.PlanToUnusedPart";
            if (!Patch(typeof(Sim.HideUnderObject), "Run", Type.EmptyTypes, typeof(RslHideHook), "RunHook", "RunOrig")) sRslMissing += " Sim.HideUnderObject.Run";
            Type[] dust = new Type[] { typeof(InteractionInstance) };
            if (!Patch(typeof(MultiSeatObject), "RouteToObjectForDusting", dust, typeof(RslDustSeatHook), "DustHook", "DustOrig")) sRslMissing += " MultiSeatObject.RouteToObjectForDusting";
            if (!Patch(typeof(PicnicTable), "RouteToObjectForDusting", dust, typeof(RslDustPicnicHook), "DustHook", "DustOrig")) sRslMissing += " PicnicTable.RouteToObjectForDusting";
            sRslMissing = sRslMissing.Trim();
            if (sRslMissing.Length > 0) AppliedLog().Add("rslot: not found: " + sRslMissing);
        }

        static void RslLine(string text)
        {
            sRslLast = text;
            if (ShortcutOn("rslotlog") && sRslCap.Take(System.Environment.TickCount)) { PatchCounters()[kRslLines]++; DiagLine("rslot: " + text); }
        }

        static void RslError(Exception e)
        {
            int n = PatchCounters()[kRslErrors]++;
            sRslLastError = "rslot: error: " + e.GetType().Name + ": " + e.Message;
            if (n < 3) DiagLine(sRslLastError);
        }

        // the action the walk serves: the queue's head (a posture transition such as EnterSleeping runs for it), else the
        // current interaction
        static InteractionInstance RslAction(Sim s)
        {
            InteractionQueue q = s.InteractionQueue;
            InteractionInstance head = q != null ? q.GetHeadInteraction() : null;
            return head ?? s.CurrentInteraction;
        }

        static int RslScope(Sim s, string sw)
        {
            bool player = IsPlayerSim(s) || s == PlumbBob.SelectedActor;
            return HhSharedCore.Scope(true, SlrHuman(s), player, ShortcutOn(sw), ShortcutOn(sw + "hh"));
        }

        // Called first by slotretry's RouteToUnusedPart hook. true = answered here (rslotfull): the caller returns `result`.
        static bool RslPartsPre(Sim s, List<PartData> parts, ref PartData preferredPart, out bool result)
        {
            result = false;
            if (s == null || parts == null || parts.Count == 0 || sRslBusy || !SlrHuman(s) || Simulator.CurrentTask != s.ObjectId) return false;
            try
            {
                int[] c = PatchCounters();
                int inUse = 0, free = 0;
                bool mine = false, bed = true;
                foreach (PartData p in parts)
                {
                    if (p == null || p.Container == null) { bed = false; continue; }
                    if (p.InUse) { inUse++; if (p.ContainedSim == s) mine = true; } else free++;
                    if (!(p.Container is IBed)) bed = false;
                }
                InteractionInstance ii = RslAction(s);
                bool directed = HhDirected(ii);
                string who = BuWho(s) + " " + s.FullName + ", " + (ii != null ? ii.GetType().Name : "none") + " -> " + parts[0].Container.GetType().Name;

                if (RouteSlotCore.Full(parts.Count, inUse, mine))
                {
                    c[kRslFullCases]++;
                    if (directed) { c[kRslFullDirected]++; return false; }
                    int sc = RslScope(s, "rslotfull");
                    if (sc == HhSharedCore.kWould) { c[kRslFullWould]++; RslLine("full, would skip the walk: " + who + " (" + parts.Count + " parts)"); return false; }
                    if (sc != HhSharedCore.kGo) { c[kRslFullExempt]++; return false; }
                    c[kRslFullSkip]++;
                    RslLine("full, no walk: " + who + " (" + parts.Count + " parts, all taken)");
                    return true;
                }

                if (preferredPart != null && bed)
                {
                    c[kRslNearCases]++;
                    Slot near;
                    bool airNearest = PartComponent.GetNearestPart(s.Position, parts, out near) == preferredPart;
                    if (directed) { c[kRslNearDirected]++; return false; }
                    if (!RouteSlotCore.NearDrop(bed, directed, airNearest, free)) { c[kRslNearKept]++; return false; }
                    int sc = RslScope(s, "rslotnear");
                    if (sc == HhSharedCore.kWould) { c[kRslNearWould]++; return false; }
                    if (sc != HhSharedCore.kGo) { c[kRslNearExempt]++; return false; }
                    c[kRslNearDrop]++;
                    preferredPart = null;
                    RslLine("near, by-air preference dropped: " + who + " (" + free + " free sides)");
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RslError(e); }
            return false;
        }

        // the part of `parts` whose slot `pr` ends on (name and place), or null
        static PartData RslClaimed(List<PartData> parts, RoutePlanResult pr)
        {
            Slot slot = (Slot)pr.mDestSlotNameHash;
            if (slot == Slot.None) return null;
            foreach (PartData p in parts)
            {
                if (p == null || p.RoutingSlot == null || p.RouteTarget == null || p.Container == null) continue;
                if (Array.IndexOf(p.RoutingSlot, slot) < 0) continue;
                float d2 = (p.RouteTarget.GetPositionOfSlot(slot) - pr.mDestination).LengthSqr();
                if (RouteSlotCore.Claims(true, d2)) return p;
            }
            return null;
        }

        static bool RslWalkPlan(Sim w, out RoutePlanResult pr)
        {
            pr = default(RoutePlanResult);
            if (w == null || w.HasBeenDestroyed || w.RoutingComponent == null) return false;
            FollowSubPathRouteAction f = w.RoutingComponent.GetCurrentRouteAction() as FollowSubPathRouteAction;
            if (f == null || f.RouteToBeFollowed == null) return false;
            pr = f.RouteToBeFollowed.PlanResult;
            return true;
        }

        // EA's claim test for one part against one list (PlanToUnusedPart's own loop), optionally without one Sim
        static bool RslEaClaim(PartData p, List<Sim> list, Sim without)
        {
            if (p.InUse || list == null) return false;
            foreach (Sim w in list)
            {
                if (w == null || w == without) continue;
                RoutePlanResult pr;
                if (!RslWalkPlan(w, out pr)) continue;
                if (Array.IndexOf(p.RoutingSlot, (Slot)pr.mDestSlotNameHash) >= 0) return true;
            }
            return false;
        }

        public static class RslPlanHook
        {
            public static void PlanHook(Route r, List<PartData> parts, PartData preferredPart, bool lastSegment, out bool alreadyClose)
            {
                Sim s = null;
                List<GameObject> boxes = null;
                List<List<Sim>> saved = null;
                try
                {
                    if (!sRslBusy && r != null && parts != null && parts.Count > 0 && r.Follower != null) s = r.Follower.Target as Sim;
                    // EA plans the last segment again from a routing event of the engine: no Sim's task runs then
                    if (s != null && SlrHuman(s) && (lastSegment || Simulator.CurrentTask == s.ObjectId))
                    {
                        // the containers of the list and every Sim filed under any of them
                        boxes = new List<GameObject>();
                        List<Sim> walkers = new List<Sim>();
                        foreach (PartData p in parts)
                        {
                            if (p == null || p.Container == null || boxes.Contains(p.Container)) continue;
                            boxes.Add(p.Container);
                            List<Sim> l = p.Container.RoutingReferenceList;
                            if (l != null) foreach (Sim w in l) if (w != null && !walkers.Contains(w)) walkers.Add(w);
                        }
                        // the lists rslotclaim gives the game's code: per container the other Sims whose plan ends on its parts
                        List<Sim>[] want = new List<Sim>[boxes.Count];
                        for (int i = 0; i < want.Length; i++) want[i] = new List<Sim>();
                        foreach (Sim w in walkers)
                        {
                            if (w == s) continue;
                            RoutePlanResult pr;
                            if (!RslWalkPlan(w, out pr)) continue;
                            PartData cp = RslClaimed(parts, pr);
                            if (cp != null) want[boxes.IndexOf(cp.Container)].Add(w);
                        }
                        bool differs = false, moves = false, self = false, falseClaim = false, missed = false;
                        foreach (PartData p in parts)
                        {
                            if (p == null || p.Container == null || p.InUse) continue;
                            List<Sim> orig = p.Container.RoutingReferenceList;
                            bool ea = RslEaClaim(p, orig, null);
                            bool ours = RslEaClaim(p, want[boxes.IndexOf(p.Container)], null);
                            if (!RouteSlotCore.Differs(ea, ours)) continue;
                            differs = true;
                            if (RouteSlotCore.MovesWeight(false, ea, ours, p == preferredPart)) moves = true;
                            if (ea && !RslEaClaim(p, orig, s)) self = true;
                            else if (ea) falseClaim = true;
                            else missed = true;
                        }
                        if (differs)
                        {
                            int[] c = PatchCounters();
                            c[kRslClaimPlans]++;
                            if (self) c[kRslClaimSelf]++;
                            if (falseClaim) c[kRslClaimFalse]++;
                            if (missed) c[kRslClaimMissed]++;
                            if (moves) c[kRslClaimMoved]++;
                            string head = BuWho(s) + " " + s.FullName + " -> " + boxes[0].GetType().Name + " (" + parts.Count + " parts, " + boxes.Count + " objects"
                                + (lastSegment ? ", re-plan" : "") + (self ? ", own walk" : "") + (falseClaim ? ", other piece's walker" : "") + (missed ? ", missed walker" : "") + ")";
                            int sc = RslScope(s, "rslotclaim");
                            if (sc == HhSharedCore.kWould) { c[kRslClaimWould]++; RslLine("claim, would fix: " + head); boxes = null; }
                            else if (sc != HhSharedCore.kGo) { c[kRslClaimExempt]++; boxes = null; }
                            else
                            {
                                c[kRslClaimApplied]++;
                                RslLine("claim fixed: " + head);
                                saved = new List<List<Sim>>(boxes.Count);
                                for (int i = 0; i < boxes.Count; i++)
                                {
                                    List<Sim> l = boxes[i].RoutingReferenceList;
                                    saved.Add(l != null ? new List<Sim>(l) : null);
                                    if (l == null && want[i].Count > 0) { boxes[i].AddToRoutingReferenceList(want[i][0]); l = boxes[i].RoutingReferenceList; }
                                    if (l == null) continue;
                                    l.Clear();
                                    l.AddRange(want[i]);
                                }
                            }
                        }
                        else boxes = null;
                    }
                    else boxes = null;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RslError(e); RslRestore(boxes, saved); boxes = null; saved = null; }
                sRslBusy = true;
                try { PlanOrig(r, parts, preferredPart, lastSegment, out alreadyClose); }
                finally { sRslBusy = false; RslRestore(boxes, saved); }
            }

            public static void PlanOrig(Route r, List<PartData> parts, PartData preferredPart, bool lastSegment, out bool alreadyClose)
            { alreadyClose = false; }  // receives the original body
        }

        static void RslRestore(List<GameObject> boxes, List<List<Sim>> saved)
        {
            if (boxes == null || saved == null) return;
            for (int i = 0; i < saved.Count && i < boxes.Count; i++)
            {
                try
                {
                    List<Sim> l = boxes[i].RoutingReferenceList;
                    if (l == null) continue;
                    l.Clear();
                    if (saved[i] != null) l.AddRange(saved[i]);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RslError(e); }
            }
        }

        // ---- rslotlist / rslotlisthh: slot lists (RoutingComponent.RouteToSlot Slot[] core, step in slotretry's hook) ----
        // [verified, decompiled] One plan to every slot of the list, all weight 1 (no preferred slot): no "another Sim walks to
        // it" test at all, so a second Sim takes the slot a first one is walking to and the later one fails or waits there.
        // Fix: without a preferred slot, slots another Sim's plan ends on (same object, name and place within 0.5 m; the walker
        // is filed under the object by DoRoute) are left out of the first plan while a slot is left; when that plan fails
        // where the Sim stands, the whole list is planned again (EA's answer). Returns the list the first plan uses.
        static Slot[] RslListUse(Sim s, IGameObject destObj, Slot[] slotNames, Slot preferredSlot)
        {
            try
            {
                if (preferredSlot != Slot.None || slotNames.Length < 2) return slotNames;
                GameObject go = destObj as GameObject;
                List<Sim> l = go != null ? go.RoutingReferenceList : null;
                if (l == null || l.Count == 0) return slotNames;
                bool[] claimed = new bool[slotNames.Length];
                int n = 0;
                foreach (Sim w in l)
                {
                    if (w == null || w == s) continue;
                    RoutePlanResult pr;
                    if (!RslWalkPlan(w, out pr)) continue;
                    int i = Array.IndexOf(slotNames, (Slot)pr.mDestSlotNameHash);
                    if (i < 0 || claimed[i]) continue;
                    if (!RouteSlotCore.Claims(true, (go.GetPositionOfSlot(slotNames[i]) - pr.mDestination).LengthSqr())) continue;
                    claimed[i] = true; n++;
                }
                if (n == 0) return slotNames;
                int[] c = PatchCounters();
                c[kRslListCases]++;
                if (!RouteSlotCore.ListFilter(slotNames.Length, n, false)) { c[kRslListAllClaimed]++; return slotNames; }
                string head = BuWho(s) + " " + s.FullName + " -> " + go.GetType().Name + " (" + slotNames.Length + " slots, " + n + " claimed)";
                int sc = RslScope(s, "rslotlist");
                if (sc == HhSharedCore.kWould) { c[kRslListWould]++; RslLine("list, would skip claimed slots: " + head); return slotNames; }
                if (sc != HhSharedCore.kGo) { c[kRslListExempt]++; return slotNames; }
                Slot[] use = new Slot[slotNames.Length - n];
                for (int i = 0, j = 0; i < slotNames.Length; i++) if (!claimed[i]) use[j++] = slotNames[i];
                c[kRslListFiltered]++;
                RslLine("list, claimed slots left out: " + head);
                return use;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { RslError(e); return slotNames; }
        }

        // the index in `all` of use[idx] (-1 when none)
        static int RslListIndex(Slot[] use, Slot[] all, int idx)
        {
            if (use == all) return idx;
            if (idx < 0 || idx >= use.Length) return -1;
            return Array.IndexOf(all, use[idx]);
        }

        // ---- rslothide / rslothidehh: pet HideUnderObject ----
        // [verified, decompiled] Sim.HideUnderObject.Run takes the nearest part, plans and walks to one of its slots, and on a
        // failed walk drops that part and plans the next: one full plan (and a route-fail reaction) per part. Fix: one plan to
        // one slot of every free part (the slot EA would pick: the part's nearest one, or its north-facing seat slot); a part
        // taken on arrival is dropped and the rest planned again. Then EA's own Run takes the part the pet stands at (a
        // zero-length walk). No part reachable: the game's answer (route-fail reaction, false) after that one plan.
        public class RslHideHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                Sim a = ii.InstanceActor as Sim;
                GameObject t = ii.Target as GameObject;
                List<PartData> free = null;
                List<Slot> slots = null;
                try
                {
                    if (a != null && t != null && t.PartComponent != null && Simulator.CurrentTask == a.ObjectId)
                    {
                        free = new List<PartData>();
                        slots = new List<Slot>();
                        foreach (PartData p in t.PartComponent.GetParts())
                        {
                            if (p == null || p.InUse || p.RoutingSlot == null || p.RoutingSlot.Length == 0 || p.RouteTarget != t) continue;
                            Slot best = Slot.None;
                            float bd = float.MaxValue;
                            SitData sd = p as SitData;
                            foreach (Slot sl in p.RoutingSlot)
                            {
                                if (sd != null && sd.GetSitDirection(sl) == SitDirection.N) { best = sl; break; }
                                float d = (t.GetPositionOfSlot(sl) - a.Position).LengthSqr();
                                if (d < bd) { bd = d; best = sl; }
                            }
                            if (best == Slot.None || slots.Contains(best)) continue;
                            free.Add(p); slots.Add(best);
                        }
                        if (!RouteSlotCore.HideOnePlan(free.Count)) free = null;
                        else
                        {
                            int[] c = PatchCounters();
                            c[kRslHideCases]++;
                            bool player = IsPlayerSim(a);
                            int sc = HhSharedCore.Scope(true, true, player, ShortcutOn("rslothide"), ShortcutOn("rslothidehh"));
                            if (sc == HhSharedCore.kWould) { c[kRslHideWould]++; free = null; }
                            else if (sc != HhSharedCore.kGo) { c[kRslHideExempt]++; free = null; }
                            else c[kRslHideOnePlan]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { RslError(e); free = null; }
                if (free == null) return RunOrig();
                // No catch round the walks: a reset must unwind the pet's stack.
                ii.RequestWalkStyle(Sim.WalkStyle.PetRun);
                while (free.Count > 0)
                {
                    int idx;
                    if (!a.RouteToSlot(t, slots.ToArray(), out idx) || idx < 0 || idx >= free.Count)
                    {
                        PatchCounters()[kRslHideNoPath]++;
                        RslLine("hide, no part reachable in one plan: " + a.FullName + " -> " + t.GetType().Name);
                        ii.UnrequestWalkStyle(Sim.WalkStyle.PetRun);
                        return false;
                    }
                    if (!free[idx].InUse) break;
                    PatchCounters()[kRslHideTaken]++;
                    free.RemoveAt(idx); slots.RemoveAt(idx);
                }
                ii.UnrequestWalkStyle(Sim.WalkStyle.PetRun);  // EA's Run requests it again
                return RunOrig();
            }

            public bool RunOrig() { return false; }
        }

        // ---- rslotdust / rslotdusthh: Private Eye "dust for fingerprints" on a sofa or picnic table ----
        // [verified, decompiled] MultiSeatObject / PicnicTable.RouteToObjectForDusting ask RouteToForSitting with RoutingSlot_0
        // as the preferred seat: the first seat weighs 1000, so the detective always walks to that end. Fix: no preferred seat
        // (every free seat 500), so the planner takes the free seat it reaches first.
        static int RslDustScope(InteractionInstance ii)
        {
            Sim a = ii != null ? ii.InstanceActor as Sim : null;
            if (a == null) return HhSharedCore.kNone;
            int[] c = PatchCounters();
            c[kRslDustCases]++;
            int sc = RslScope(a, "rslotdust");
            if (sc == HhSharedCore.kWould) c[kRslDustWould]++;
            else if (sc != HhSharedCore.kGo) c[kRslDustExempt]++;
            else { c[kRslDustNearest]++; RslLine("dust, no fixed first seat: " + a.FullName + " -> " + ii.Target.GetType().Name); }
            return sc;
        }

        static bool RslDust(ISittable seat, InteractionInstance ii)
        {
            SitData d; Slot sl; object ctx;
            return seat.RouteToForSitting(ii.InstanceActor as Sim, Slot.None, false, out d, out sl, out ctx);
        }

        public class RslDustSeatHook
        {
            public bool DustHook(InteractionInstance ii)
            {
                if (RslDustScope(ii) == HhSharedCore.kGo) return RslDust((ISittable)(object)this, ii);
                return DustOrig(ii);
            }

            public bool DustOrig(InteractionInstance ii) { return false; }
        }

        public class RslDustPicnicHook
        {
            public bool DustHook(InteractionInstance ii)
            {
                if (RslDustScope(ii) == HhSharedCore.kGo) return RslDust((ISittable)(object)this, ii);
                return DustOrig(ii);
            }

            public bool DustOrig(InteractionInstance ii) { return false; }
        }

        // ---- check ----

        static string RslCounters()
        {
            int[] c = PatchCounters();
            return "rslot: full: cases " + c[kRslFullCases] + ", no walk " + c[kRslFullSkip] + ", would " + c[kRslFullWould] + ", directed kept " + c[kRslFullDirected]
                + ", exempt " + c[kRslFullExempt] + "; claim: plans differing " + c[kRslClaimPlans] + " (own walk " + c[kRslClaimSelf] + ", other piece's walker "
                + c[kRslClaimFalse] + ", missed walker " + c[kRslClaimMissed] + ", weight moved " + c[kRslClaimMoved] + "), fixed " + c[kRslClaimApplied]
                + ", would " + c[kRslClaimWould] + ", exempt " + c[kRslClaimExempt] + "; near: bed preferences " + c[kRslNearCases] + ", dropped " + c[kRslNearDrop]
                + ", would " + c[kRslNearWould] + ", directed kept " + c[kRslNearDirected] + ", kept " + c[kRslNearKept] + ", exempt " + c[kRslNearExempt]
                + "; list: with a claimed slot " + c[kRslListCases] + ", filtered " + c[kRslListFiltered] + ", would " + c[kRslListWould] + ", exempt " + c[kRslListExempt]
                + ", full list after a failed filtered plan " + c[kRslListFallback] + ", every slot claimed " + c[kRslListAllClaimed]
                + "; hide: cases " + c[kRslHideCases] + ", one plan " + c[kRslHideOnePlan] + ", would " + c[kRslHideWould] + ", exempt " + c[kRslHideExempt]
                + ", no part reachable " + c[kRslHideNoPath] + ", reached part taken " + c[kRslHideTaken]
                + "; dust: cases " + c[kRslDustCases] + ", nearest free seat " + c[kRslDustNearest] + ", would " + c[kRslDustWould] + ", exempt " + c[kRslDustExempt]
                + "; lines " + c[kRslLines] + "; errors " + c[kRslErrors] + (sRslLastError.Length > 0 ? " (last: " + sRslLastError + ")" : "") + "; "
                + GlMembers(sRslMissing) + (sRslLast.Length > 0 ? "; last: " + sRslLast : "");
        }

        // One line per base switch (forced repros <sw>-force, queue force-pr921-1221), each written to ts3native.log:
        // "<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors 6610=n, ...". "switch on" = the base or the hh switch.
        static string RslResult(string sw, int would, int fixd, params int[] more)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw) || ShortcutOn(sw + "hh");
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append(sw).Append(" result (switch ").Append(on ? "on" : "off").Append("): would ").Append(would).Append('=').Append(c[would])
                .Append(", fixed ").Append(fixd).Append('=').Append(c[fixd]).Append(", errors ").Append(kRslErrors).Append('=').Append(c[kRslErrors]);
            for (int i = 0; i + 1 < more.Length; i += 2) b.Append(", ").Append(kRslMore[more[i]]).Append(' ').Append(more[i + 1]).Append('=').Append(c[more[i + 1]]);
            b.Append("; hh ").Append(ShortcutOn(sw + "hh") ? "on" : "off");
            string line = b.ToString();
            DiagLine(line);
            return line;
        }

        static readonly string[] kRslMore = { "cases", "directed", "exempt", "own walk", "other piece", "missed", "kept", "fallback", "all claimed", "no path", "taken", "plans" };

        // RouteSlotCheck run: the rules with controls. result: one result line per switch (logged), then the counters and the last line.
        public static object RouteSlotCheck(string what)
        {
            if (what == "result")
            {
                return RslResult("rslotfull", kRslFullWould, kRslFullSkip, 0, kRslFullCases, 1, kRslFullDirected, 2, kRslFullExempt) + "\n"
                    + RslResult("rslotclaim", kRslClaimWould, kRslClaimApplied, 11, kRslClaimPlans, 3, kRslClaimSelf, 4, kRslClaimFalse, 5, kRslClaimMissed, 2, kRslClaimExempt) + "\n"
                    + RslResult("rslotnear", kRslNearWould, kRslNearDrop, 0, kRslNearCases, 1, kRslNearDirected, 6, kRslNearKept, 2, kRslNearExempt) + "\n"
                    + RslResult("rslotlist", kRslListWould, kRslListFiltered, 0, kRslListCases, 2, kRslListExempt, 7, kRslListFallback, 8, kRslListAllClaimed) + "\n"
                    + RslResult("rslothide", kRslHideWould, kRslHideOnePlan, 0, kRslHideCases, 2, kRslHideExempt, 9, kRslHideNoPath, 10, kRslHideTaken) + "\n"
                    + RslResult("rslotdust", kRslDustWould, kRslDustNearest, 0, kRslDustCases, 2, kRslDustExempt) + "\n"
                    + RslCounters();
            }
            if (what != "run") return "rslot <run|result>";
            bool on = ShortcutOn("rslotfull") || ShortcutOn("rslotclaim") || ShortcutOn("rslotnear") || ShortcutOn("rslotlist") || ShortcutOn("rslothide") || ShortcutOn("rslotdust");
            bool fixedNow = on && RouteSlotCore.Full(2, 2, false) && RouteSlotCore.Claims(true, 0.01f) && RouteSlotCore.NearDrop(true, false, true, 2)
                && RouteSlotCore.MovesWeight(false, true, false, true) && RouteSlotCore.ListFilter(3, 1, false) && RouteSlotCore.HideOnePlan(2);
            bool controls = !RouteSlotCore.Full(2, 1, false) && !RouteSlotCore.Full(2, 2, true) && !RouteSlotCore.Claims(false, 0f)
                && !RouteSlotCore.Claims(true, 1f) && !RouteSlotCore.NearDrop(true, true, true, 2) && !RouteSlotCore.NearDrop(false, false, true, 2)
                && !RouteSlotCore.NearDrop(true, false, false, 2) && !RouteSlotCore.NearDrop(true, false, true, 1)
                && RouteSlotCore.Weight(false, true, true) == RouteSlotCore.kClaimed
                && !RouteSlotCore.ListFilter(3, 1, true) && !RouteSlotCore.ListFilter(3, 3, false) && !RouteSlotCore.ListFilter(3, 0, false) && !RouteSlotCore.HideOnePlan(1);
            return "rslot check (switches " + (on ? "on" : "off") + "): no walk to a full object, claims by place without the walker, bed side by walk, slot lists skip claimed slots, pets plan once=" + fixedNow
                + "; control: a free part, the walker's own part, a slot of another name or place, a click, not a bed, one free side, a preferred slot, every slot claimed, one free part kept=" + controls
                + "; verdict: " + GlVerdict(on, fixedNow, controls, sRslMissing.Length == 0) + "; " + RslCounters();
        }
    }
}
