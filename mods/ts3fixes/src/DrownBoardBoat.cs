using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // drownboardboat (tuning kDrownBoardBoat, ON by default: water / boat improvement, user rule 12-22; docs/2188).
    //
    // [verified, decompiled] A Sim swimming in the ocean (SwimmingInPool posture, container Ocean) that gets Fatigued or
    // Exhausted gets the Drowning buff (BuffFatigued / BuffExhausted.OnAddition). BuffDrowning.OnAddition then queues EA's
    // GetOutOfPool on the ocean (UserDirected, not autonomous, AddNextIfPossible); its Run is Ocean.RouteToEdge: a swim to
    // Ocean.GetPositionOnShoreLine, the nearest shore point. If the Drowning buff times out while the Sim still swims, it
    // dies (BuffDrowning.OnTimeout). EA never looks at the Sim's own boat, even when it floats a few metres away after the
    // Sim got out into the water (Boat.GetOutIntoWater sets SwimmingInPool.LastBoat; the driver also keeps Sim.ReservedBoat
    // and BoatOwnable.DriverInTheWaterSimId). Boarding from the water is EA's own path: Boat.BoardBoat's tuning allows the
    // SwimmingInPool posture, Boat.CreateGetInRoute plans a swim route when the Sim swims, and SwimmingInPool.OnExitPosture
    // skips its "park the boat at home" step when the current interaction is BoardBoat on that boat.
    // Fix: after EA's OnAddition queued its GetOutOfPool, when the Sim's own boat (reserved boat, else LastBoat) is nearer
    // than EA's shore point and EA's BoardBoat test passes for it, EA's BoardBoat goes into the queue right before that
    // GetOutOfPool, with the same priority. BoardBoat swims to the boat and gets in; the Drowning buff ends with the swim
    // posture (StopSwimmingUpdates). When BoardBoat fails or is cancelled, the Sim still swims and EA's GetOutOfPool runs next
    // (the shore route, unchanged). When it succeeds, GetOutOfPool's own test fails (no SwimmingInPool posture left) and the
    // queue drops it. Never when another player-directed interaction is queued, never a teleport, no EA tuning value changed,
    // the Drowning timer untouched. Household Sims included: EA's own interaction and a real swim (CLAUDE.md, docs/1024).
    // The hook goes in only when the switch is on at load; with the switch turned off at runtime it counts "would".
    // Counters: [28880] boarded first (NPC), [28881] boarded first (household or selected), [28882] would (switch off),
    // [28883] errors, [28884] kept: a player-directed interaction is queued, [28885] kept: EA's BoardBoat test failed,
    // [28886] kept: shore nearer than the boat, [28887] kept: the queue refused the insert.
    // Check: DrownBoardBoatChecks.cs.
    public static partial class Fixes
    {
        const int kDbbNpc = 28880, kDbbHh = 28881, kDbbWould = 28882, kDbbErrors = 28883, kDbbPlayer = 28884, kDbbTest = 28885, kDbbFar = 28886, kDbbRefused = 28887;

        // GetOutOfPool is internal to Sims3GameplaySystems: its type by name, once.
        static readonly Type sDbbGoop = typeof(SwimmingInPool).Assembly.GetType("Sims3.Gameplay.Pools.GetOutOfPool");

        static void ApplyDrownBoardBoat()
        {
            if (!ShortcutOn("drownboardboat")) return;
            if (sDbbGoop == null) { AppliedLog().Add("drownboardboat: not found: Sims3.Gameplay.Pools.GetOutOfPool"); return; }
            Patch(typeof(BuffDrowning), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(DbbHook), "AddHook", "AddOrig");
        }

        // Pure (also used by the check): board first? The boat must be strictly nearer than the shore point; no shore
        // point (EA's RouteToEdge fails then) counts as infinitely far.
        internal static bool DbbBoatFirst(float boatDist, float shoreDist, bool shoreKnown)
        {
            if (boatDist < 0f || float.IsNaN(boatDist)) return false;
            return !shoreKnown || boatDist < shoreDist;
        }

        // Pure: does a queued interaction stand for a player order? Not autonomous and at least UserDirected priority.
        internal static bool DbbPlayerOrder(bool autonomous, InteractionPriorityLevel level)
        {
            return !autonomous && level >= InteractionPriorityLevel.UserDirected;
        }

        static int DbbGoopCount(Sim a)
        {
            int n = 0;
            if (a == null || a.InteractionQueue == null) return 0;
            foreach (InteractionInstance ii in a.InteractionQueue.InteractionList)
                if (ii != null && ii.GetType() == sDbbGoop) n++;
            return n;
        }

        // The Sim's own boats, reserved first (the driver), then the last boat it got out of (also passengers).
        internal static List<BoatOwnable> DbbOwnBoats(Sim a, SwimmingInPool sp)
        {
            List<BoatOwnable> r = new List<BoatOwnable>();
            BoatOwnable res = a.GetReservedBoat() as BoatOwnable, last = sp.LastBoat;
            if (res != null && !res.HasBeenDestroyed && res.InWorld) r.Add(res);
            if (last != null && last != res && !last.HasBeenDestroyed && last.InWorld) r.Add(last);
            return r;
        }

        // After EA's OnAddition. Returns the counter slot it bumped, or -1 when the state is not ours (not an ocean
        // swimmer, EA queued no GetOutOfPool, no own boat).
        internal static int DbbAfter(Sim a, int goopBefore)
        {
            if (a == null || a.HasBeenDestroyed || !a.IsHuman || a.InteractionQueue == null) return -1;
            SwimmingInPool sp = a.Posture as SwimmingInPool;
            Ocean ocean = sp != null ? sp.ContainerPool as Ocean : null;
            if (ocean == null || goopBefore != 0 || DbbGoopCount(a) != 1) return -1;  // exactly EA's one new GetOutOfPool
            InteractionInstance goop = null;
            bool player = false, boarding = false;
            foreach (InteractionInstance ii in a.InteractionQueue.InteractionList)
            {
                if (ii == null) continue;
                if (ii.GetType() == sDbbGoop) { if (ii.Target == ocean) goop = ii; continue; }
                if (ii is Boat.BoardBoat) boarding = true;
                if (DbbPlayerOrder(ii.Autonomous, ii.GetPriority().Level)) player = true;
            }
            if (goop == null || boarding) return -1;
            List<BoatOwnable> boats = DbbOwnBoats(a, sp);
            if (boats.Count == 0) return -1;
            int[] c = PatchCounters();
            if (player) { c[kDbbPlayer]++; return kDbbPlayer; }  // the player queued something: EA's order stays
            Vector3 pos = a.Position, shore = ocean.GetPositionOnShoreLine(pos);
            bool shoreKnown = shore != Vector3.Invalid;
            float shoreDist = shoreKnown ? (shore - pos).Length() : float.MaxValue;
            BoatOwnable pick = null;
            float best = float.MaxValue;
            foreach (BoatOwnable b in boats)
            {
                float d = (b.Position - pos).Length();
                if (d < best && DbbBoatFirst(d, shoreDist, shoreKnown)) { best = d; pick = b; }
            }
            if (pick == null) { c[kDbbFar]++; return kDbbFar; }
            InteractionInstance board = Boat.BoardBoat.Singleton.CreateInstance(pick, a, goop.GetPriority(), false, true);
            if (board == null || !board.Test()) { c[kDbbTest]++; return kDbbTest; }  // EA's own test: own boat (owner lot = home lot), room, not routing
            if (!ShortcutOn("drownboardboat")) { c[kDbbWould]++; return kDbbWould; }  // switch off after load: EA's shore swim only
            InteractionInstance before = goop;
            if (!a.InteractionQueue.AddNext(board, delegate (InteractionInstance x, InteractionInstance y) { return y == before; }))
            { c[kDbbRefused]++; return kDbbRefused; }
            int slot = IsPlayerSim(a) ? kDbbHh : kDbbNpc;
            c[slot]++;
            return slot;
        }

        public class DbbHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                Sim a = bm != null ? bm.Actor : null;
                int before = 0;
                try { before = DbbGoopCount(a); } catch (Exception) { }
                AddOrig(bm, bi, travelReaddition);
                try { DbbAfter(a, before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDbbErrors]++; }  // EA's queue as EA left it
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffDrowning.OnAddition's original body
        }
    }
}
