using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // clipanim / clipanimhh (docs/882, default off). A player's wish (2026-12-11): more interactions and animations
    // "clip-able", so a Sim whose route to an object's routing slot or to its ring fails plays the animation anyway
    // instead of the route-fail balloon. Rules in ClipAnimCore.cs (the allow list, the strict end tests).
    //
    // No engine and no hook of its own: a ReachAssist task (ClipAnimCore.kTaskAnim, policy ClipAnimCore.Policy) at the two
    // places every failed plan already passes in blockeduse's SimRoutingComponent.DoRoute hook (BlockedUse.cs):
    //   slot routes   BuBegin -> RaSlotCase -> BuApproach: the walk up (a normal walk), the grace (the waiter's own:
    //                 npcclipgrace applies), the walk through objects to a free slot, else a snap of 2 m at most
    //   point routes  RouteReach2 -> RaPointCase -> ReachAssist.TryResolve: the grace, the repaired goal, the walk through
    //                 objects, the nearest free place within ClipAnimCore.kReach, else a snap of 1.5 m at most
    // [verified, decompiled: tools/static/route-reach + tools/static/clipanim-routes.astgrep.yml] The allow list's slot
    // acts walk with RoutingComponent.RouteToSlot / RouteToSlotAndCheckInUse / RouteToSlotList (Toilet.UseToilet and
    // Vomit, Bathtub.TakeBath, Shower.TakeShower, Sink.BrushTeeth, Bookshelf_ReadSomething, Mirror / VanityDresser
    // CheckSelfOutInMirror and AdmireSelf), ComeAndSee plans a ring round its target and hands it to DoRoute; all of them
    // answer a false route with `return false`.
    //
    // Stricter than blockeduse and reachuse2 (ReachPolicy.Strict), a player's rules:
    //   - an end place (a walk through objects, a snap) must be free by EA's own test: GameObject.IsRoutingSlotObstructed
    //     for a slot, Route.IsPointRoutable + Route.GetObstructionAtPoint for a point; never a crib, never on a Sim
    //   - a snap only inside the room the Sim stands in (no door, lock or privacy situation is passed), same level, at
    //     most 2 m (slot) / 1.5 m (point), and only after the act's own plan failed
    //   - a player's order is never done from a near spot: at its own place, or the game's answer
    //   - a plan that failed "portal locked", was aborted, or names a Sim as blocker keeps the game's answer
    //   - a cancel during the grace keeps the game's answer (nothing is planned or moved after it)
    // Results differ from EA's where the fix acts (the Sim uses the object instead of the balloon; docs/882 §6).
    // Off = compare mode: counted ("would"), nothing done. Counters 9300-9319. Check: ClipAnimCheck.
    public static partial class Fixes
    {
        const int kCaCases = 9300, kCaSlot = 9301, kCaPoint = 9302, kCaWould = 9303, kCaExempt = 9304, kCaCooling = 9305, kCaGrace = 9306,
            kCaRepair = 9307, kCaClip = 9308, kCaNear = 9309, kCaSnap = 9310, kCaSnapUnseen = 9311, kCaKept = 9312, kCaSlotRefused = 9313,
            kCaClipRefused = 9314, kCaSnapRefused = 9315, kCaOrder = 9316, kCaNearOrder = 9317, kCaStopped = 9318, kCaErrors = 9319;

        static string sCaLastError = "";
        static int sCaErrorLines;

        static void CaN(ReachPolicy p, int slot) { if (p != null && p.Task == ClipAnimCore.kTaskAnim) PatchCounters()[slot]++; }

        static void CaError(Exception e)
        {
            PatchCounters()[kCaErrors]++;
            sCaLastError = "clipanim: error: " + e.GetType().Name + ": " + e.Message;
            if (sCaErrorLines++ < 3) DiagLine(sCaLastError);
        }

        // EA's own tests of a point: a Sim can be sent there (Route.IsPointRoutable, the Go Here test) and nothing stands
        // on it (Route.GetObstructionAtPoint, the test of EA's destination-obstructed interrupt). count: a refusal is a
        // refused walk through objects.
        static bool CaEndOk(Sim sim, Vector3 at, Lot lot, bool count)
        {
            bool ok = false;
            try
            {
                Route probe = sim.CreateRoute();
                bool clear = BuValid(at) && probe != null && probe.IsPointRoutable(at) && !probe.GetObstructionAtPoint(at).IsValid;
                ok = ClipAnimCore.EndOk(clear, CcCrib(lot, at), BuSimAt(at, sim, lot));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CaError(e); }
            if (!ok && count) PatchCounters()[kCaClipRefused]++;
            return ok;
        }

        // A strict slot case in BuApproach: a wanted slot stays usable only when EA's slot test calls it free (Sims
        // counted) and it lies in no crib; the plan through objects is kept only when it ends on such a slot. alive false
        // (cancelled in the grace, destroyed, off the object's level): no slot, no plan. Returns clipOk.
        static bool CaStrictSlots(Sim sim, BuSlots s, bool clipOk, Vector3 clipEnd, bool alive)
        {
            int[] c = PatchCounters();
            float[] toEnd = new float[16];
            if (!alive)
            {
                for (int i = 0; i < s.N; i++) s.Usable[i] = false;
                return false;
            }
            try
            {
                for (int i = 0; i < s.N; i++)
                {
                    toEnd[i] = float.MaxValue;
                    if (!s.Usable[i]) continue;
                    GameObject o = s.Obj[i];
                    bool clear = !o.IsRoutingSlotObstructed(sim, s.Name[i], null, true, Route.RouteOption.None);
                    bool crib = o is Sims3.Gameplay.Objects.Beds.Crib || CcCrib(o.LotCurrent, s.Pos[i]);
                    if (!ClipAnimCore.EndOk(clear, crib, false)) { s.Usable[i] = false; c[kCaSlotRefused]++; continue; }
                    if (clipOk) toEnd[i] = BuFlat(s.Pos[i], clipEnd);
                }
                if (clipOk && ClipAnimCore.EndSlot(toEnd, s.N) < 0) { clipOk = false; c[kCaClipRefused]++; }
                return clipOk;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                CaError(e);
                for (int i = 0; i < s.N; i++) s.Usable[i] = false;  // on any doubt: the game's answer
                return false;
            }
        }

        // A strict snap onto a slot: only inside the room the Sim stands in. False = refused (counted).
        static bool CaSnapRoom(Sim sim, Vector3 slotPos)
        {
            bool same = false;
            try
            {
                LotLocation loc = default(LotLocation);
                World.GetLotLocationAtFloor(slotPos, ref loc);
                same = ClipAnimCore.SnapOk(true, loc.mRoom == sim.RoomId, true);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { CaError(e); }
            if (!same) PatchCounters()[kCaSnapRefused]++;
            return same;
        }

        static string CaCounters()
        {
            int[] c = PatchCounters();
            return "clipanim: cases " + c[kCaCases] + " (slot routes in scope " + c[kCaSlot] + ", point routes " + c[kCaPoint] + ", a player's order " + c[kCaOrder]
                + "); on: walked after the grace " + c[kCaGrace] + ", goal repaired " + c[kCaRepair] + ", clip walks " + c[kCaClip] + ", near spots " + c[kCaNear]
                + ", snaps faded " + c[kCaSnap] + ", snaps unseen " + c[kCaSnapUnseen] + "; kept " + c[kCaKept] + ", walk stopped " + c[kCaStopped] + ", cooling " + c[kCaCooling]
                + "; strict: slots refused " + c[kCaSlotRefused] + ", clip ends refused " + c[kCaClipRefused] + ", snaps refused " + c[kCaSnapRefused]
                + ", near spots not taken for an order " + c[kCaNearOrder] + "; exempt " + c[kCaExempt] + "; off: would " + c[kCaWould] + "; errors " + c[kCaErrors]
                + (sCaLastError.Length > 0 ? " (last: " + sCaLastError + ")" : "") + "; " + GlMembers(sBuMissing);
        }

        // ClipAnimCheck run: the rules with controls (read-only). Bug case: a household Sim's walk to a toilet whose slot is
        // free but boxed in by furniture fails; with clipanim + clipanimhh it walks through the furniture to the slot after
        // the grace (or snaps 2 m at most inside its room). result: the counters.
        public static object ClipAnimCheck(string what)
        {
            if (what == "result") return CaCounters();
            if (what != "run") return "clipanim <run|result>";
            bool on = ShortcutOn("clipanim"), hh = ShortcutOn("clipanimhh");
            const int S = ClipAnimCore.kSlot, P = ClipAnimCore.kPoint, N = ClipAnimCore.kNone;
            ReachPolicy p = ClipAnimCore.Policy();
            bool acts = ClipAnimCore.Act("|Toilet+UseToilet|Interaction`2|", "|ToiletCheap|Toilet|", false) == S
                && ClipAnimCore.Act("|Bathtub+TakeBath|", "|BathtubCheap|Bathtub|", false) == S
                && ClipAnimCore.Act("|ComeAndSeeComponent+ComeAndSee|", "|Sculpture|", false) == P
                && ClipAnimCore.Mine(S, true, true) && ClipAnimCore.Mine(P, false, true);
            bool steps = p.Strict && p.Grace && ReachAssistCore.Step(p, false, false, true, 3f, false, false, false) == ReachAssistCore.kClip
                && ClipAnimCore.EndOk(true, false, false) && ClipAnimCore.SnapOk(true, true, true) && ClipAnimCore.NearOk(false);
            bool scope = ReachAssistCore.Scope(true, true, on, hh) == HhSharedCore.kGo;
            bool fixedNow = acts && steps && scope;
            bool ctlAct = ClipAnimCore.Act("|Crib+PutChildInCrib|", "|Crib|", false) == N && ClipAnimCore.Act("|Toilet+UseToilet|", "|Sim|", true) == N
                && ClipAnimCore.Act("|Fridge_Have|", "|Fridge|", false) == N && !ClipAnimCore.Mine(S, false, true) && !ClipAnimCore.Mine(S, true, false)
                && !ClipAnimCore.Mine(P, true, true);
            bool ctlEnd = !ClipAnimCore.EndOk(false, false, false) && !ClipAnimCore.EndOk(true, true, false) && !ClipAnimCore.EndOk(true, false, true)
                && !ClipAnimCore.SnapOk(true, false, true) && !ClipAnimCore.SnapOk(true, true, false) && !ClipAnimCore.SnapOk(false, true, true)
                && !ClipAnimCore.NearOk(true) && !ReachAssistCore.PlanKind(18, false) && !ReachAssistCore.PlanKind(16, true)
                && ClipAnimCore.EndSlot(new float[] { 0.5f, 0.4f }, 2) < 0;
            bool ctlScope = ReachAssistCore.Scope(true, true, false, true) == HhSharedCore.kWould && ReachAssistCore.Scope(true, true, true, false) == HhSharedCore.kExempt;
            bool controls = ctlAct && ctlEnd && ctlScope;
            return "clipanim check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + "): an allow-listed animation whose free slot or ring furniture closes is played after the grace="
                + fixedNow + "; control: crib, a Sim as target, another task's act, another object's route kept=" + ctlAct
                + ", covered slot, crib, a Sim there, snap into another room, near spot for an order, locked door kept=" + ctlEnd
                + ", scope per switch (household needs the base switch)=" + ctlScope + "; controls ok=" + controls + "; verdict: "
                + GlVerdict(on && hh, fixedNow, controls, sBuMissing.Length == 0) + "; " + CaCounters();
        }
    }
}
