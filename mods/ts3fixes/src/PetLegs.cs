using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // petlegs (docs/12789), OFF by default until a run has shown clean counters. No tuning change, nothing new in a save.
    //
    // A gallop is put together from legs, each a Route.PlanFromPoint of its own. Our rule in AsyncKindStart (routableasync) keeps every such plan of an animal on the game's own
    // thread: 32 stalls of 80-107 ms with GallopAround on the stack in 1835 s [logged, 2027-01-02].
    //
    // The worker may take a leg [verified, native/ts3native]: the job runs the game's whole IC_Route_PlanFromPoint with its own copy of the point. The START asks for a caller that
    // may sleep, a quiet world and a route nobody follows; it asks nothing about the follower's species or the shape of the goal, and [RouteAsync] Kinds=2 has the IC hooked.
    // Plans of animals with a ring as goal run there already as Route.Plan (kind 0).
    //
    // Fix: a second swap on Route.PlanFromPoint, outside RouteBackoff's. For a leg of a grown horse nobody rides, in her own GallopAround and her own task, the START is sent here and
    // the task sleeps until the answer is there; then the hooks below run as ever and their call of the game collects it. A refused START is planned as before. The bodies of
    // RouteBackoffHook are not changed: Sims asleep in them are in saves. Works with and without gallopturn and legpause, which only change who asks for the legs.
    //
    // An accepted START is no proof: ts3native plans the leg on the thread after all when the job was skipped, went stale or never began, and tells nobody. Handing over a finished
    // answer is a copy, a plan costs 9-20 ms [logged]: a leg whose answer took kPlgLong or more counts as planned on the thread.
    //
    // Counters: 126070 legs planned on the game's thread (off) / 126071 answer of the worker used (on) / 126072 errors / 126073 planned on the thread all the same: START refused, or
    // the answer took too long to be the worker's (on) / 126074 of 126071, shut ones planned again on the thread / 126075 of those where the thread found a way / 126076 further legs
    // left out because she was told to stop / 126077 longest plan on the thread, microseconds (both) / 126078 longest answer after an accepted START, microseconds / 126079 switched
    // itself off for this session.
    public static partial class Fixes
    {
        const int kPlg = 126070;
        const int kPlgStarts = 3, kPlgHopeless = 10;  // tries of a START, one a tick / refused legs in a row after which one try is enough
        const int kPlgChecks = 20, kPlgWrong = 5;     // failures looked at twice when none differed / different answers that end it
        const float kPlgMoved = 0.5f;                 // metres; a leg is longer

        const int kPlgLong = 3000;                    // microseconds; an answer that took longer was planned on the thread
        const int kPlgHorses = 64;

        static int sPlgRefused, sPlgChecked;
        static readonly Dictionary<ulong, Vector3> sPlgBegan = new Dictionary<ulong, Vector3>();              // horse: where she stood when her present gallop was begun to be planned
        static readonly Dictionary<ulong, WeakReference> sPlgFirst = new Dictionary<ulong, WeakReference>();  // horse: its first leg found, the route the game joins the others to
        // the check only: this horse is watched, how often she slept in a plan, whether she does now; gallops dropped because of a move; plans and answers of kPlgLong or more
        static Sim sPlgWatch;
        static int sPlgSleeps, sPlgMoves, sPlgLongPlans, sPlgLate;
        static bool sPlgAsleep;

        static void ApplyPetLegs()
        {
            Patch(typeof(ScriptCore.Route), "PlanFromPoint", typeof(PlgHook), "LegHook", "LegOrig");
        }

        static bool PlgFar(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return x * x + z * z > kPlgMoved * kPlgMoved;
        }

        // The horse when this plan is a leg of her own free gallop, else null.
        static Sim PlgHorse(ScriptCore.Route r)
        {
            try
            {
                IScriptProxy p = r.Follower;
                Sim s = p != null ? p.Target as Sim : null;
                if (s == null || s.SimDescription == null || !s.SimDescription.IsHorse || !s.SimDescription.AdultOrAbove || Simulator.CurrentTask != s.ObjectId) return null;
                if (!(s.CurrentInteraction is Sim.GallopAround) || s.BeingRiddenPosture != null || sInRoutableCheck || sInWdCheck) return null;
                return s;
            }
            catch (Exception) { PatchCounters()[kPlg + 2]++; return null; }
        }

        // Without routableasync every PlanFromPoint goes to the worker by the older way already.
        static bool PlgOn() { return ShortcutOn("petlegs") && ShortcutOn("routableasync") && PatchCounters()[kPlg + 5] < kPlgWrong; }

        // Told to stop while the legs are planned: those found are enough. Never the first leg, a gallop without a way would show a failed walk.
        static bool PlgEnough(Sim s, Vector3 from)
        {
            if (!s.HasExitReason(ExitReason.Default) || !PlgFar(from, s.PositionOnFloor)) return false;
            PatchCounters()[kPlg + 6]++;
            return true;
        }

        // A leg from the place she stands on begins a new gallop.
        static void PlgBegin(Sim s, Vector3 from)
        {
            ulong id = s.ObjectId.Value;
            if (PlgFar(from, s.PositionOnFloor) && sPlgBegan.ContainsKey(id)) return;
            if (sPlgBegan.Count >= kPlgHorses) { sPlgBegan.Clear(); sPlgFirst.Clear(); }
            sPlgBegan[id] = s.PositionOnFloor;
            sPlgFirst.Remove(id);
        }

        // True: she was moved since her gallop was begun, it starts at the wrong place. The legs found already are one route, the first one's: it gets the game's "no way", so that
        // she does not follow it. Every further leg comes here again, she still stands elsewhere.
        static bool PlgMoved(Sim s)
        {
            ulong id = s.ObjectId.Value;
            Vector3 began;
            if (!sPlgBegan.TryGetValue(id, out began) || !PlgFar(began, s.PositionOnFloor)) return false;
            if (s == sPlgWatch) sPlgMoves++;
            WeakReference w;
            ScriptCore.Route first = sPlgFirst.TryGetValue(id, out w) ? w.Target as ScriptCore.Route : null;
            if (first == null) return true;
            RoutePlanResult no = default(RoutePlanResult);
            no.mType = RoutePlanResultType.FailedBecauseNoPathToDestination;
            first.PlanResult = no;
            return true;
        }

        static void PlgFound(Sim s, ScriptCore.Route leg, RoutePlanResult r)
        {
            ulong id = s.ObjectId.Value;
            if (r.mType == RoutePlanResultType.Succeeded && !sPlgFirst.ContainsKey(id)) sPlgFirst[id] = new WeakReference(leg);
        }

        // True: it took as long as a plan.
        static bool PlgTook(int slot, uint since)
        {
            int us = unchecked((int)(SrcNowUs() - since));
            int[] c = PatchCounters();
            if (us > c[slot]) c[slot] = us;
            if (us < kPlgLong) return false;
            if (slot == kPlg + 7) sPlgLongPlans++;
            else sPlgLate++;
            return true;
        }

        static bool PlgLookTwice() { return PatchCounters()[kPlg + 5] > 0 || sPlgChecked < kPlgChecks; }

        // The thread's answer to a leg the worker found shut.
        static void PlgCompared(bool found)
        {
            int[] c = PatchCounters();
            sPlgChecked++;
            c[kPlg + 4]++;
            if (!found) return;
            if (++c[kPlg + 5] != kPlgWrong) return;
            c[kPlg + 9] = 1;
            DiagLine("petlegs: the worker missed a way " + kPlgWrong + " times, off for this session");
        }

        public partial class RouteBackoffHook
        {
            // True: the leg is with the worker. The game's rules for doors are asked first, as for every job (force).
            internal bool PlgStart(Sims3.Gameplay.Actors.Sim s, Vector3 p, ref bool pre)
            {
                if (!AsyncEligible(s, "asyncreplan") || !MayYield()) return false;  // MayYield: a plan made inside a call from the game's own code must not sleep, no try then
                DoorMirror.SyncRoute(this, p);
                PreCb(2, ref pre, true);
                int tries = sPlgRefused >= kPlgHopeless ? 1 : kPlgStarts;
                for (int i = 0; i < tries; i++)
                {
                    if (i > 0) Simulator.Sleep(0);
                    AsyncPoint(0, p.x); AsyncPoint(1, p.y); AsyncPoint(2, p.z);
                    if (GetOption2((Sims3.SimIFace.Route.RouteOption2)(kArStart | 2UL << 56))) { sPlgRefused = 0; return true; }
                }
                sPlgRefused++;
                return false;
            }
            internal void PlgWait(Sims3.Gameplay.Actors.Sim s)
            {
                bool seen = s == sPlgWatch;
                if (seen) { sPlgSleeps++; sPlgAsleep = true; }
                try { AsyncWait(); }
                finally { if (seen) sPlgAsleep = false; }
            }
            internal void PlgDrop() { GetOption2(kAsyncCancel); }
            internal List<Door> PlgDoors() { return PrePlanCbCore.Snapshot(LockedDoors()); }
            internal void PlgDoorsBack(List<Door> doors) { RestoreDoors(doors); }
            internal RoutePlanResult PlgShut() { return FailFast(RoutePlanResultType.FailedBecauseNoPathToDestination); }
        }

        public class PlgHook : RouteBackoffHook
        {
            public RoutePlanResult LegHook(Vector3 startPosition)
            {
                Sim s = PlgHorse(this);
                if (s == null) return LegOrig(startPosition);
                int[] c = PatchCounters();
                bool on = PlgOn(), pre = false, job = false;
                uint since;
                RoutePlanResult r;
                if (on)
                {
                    PlgBegin(s, startPosition);
                    if (PlgMoved(s) || PlgEnough(s, startPosition)) return PlgShut();
                    job = PlgStart(s, startPosition, ref pre);
                    if (!job && (s.HasBeenDestroyed || PlgMoved(s))) return PlgShut();  // a refused START has slept too
                }
                if (!job)
                {
                    since = SrcNowUs();
                    r = LegOrig(startPosition);
                    PlgTook(kPlg + 7, since);
                    c[on ? kPlg + 3 : kPlg]++;
                    if (on) PlgFound(s, this, r);
                    return r;
                }
                try
                {
                    PlgWait(s);
                    if (s.HasBeenDestroyed || PlgMoved(s)) return PlgShut();
                    since = SrcNowUs();
                    List<Door> doors = pre ? PlgDoors() : null;
                    r = LegOrig(startPosition);  // the hooks below; their call of the game collects the worker's answer
                    PlgDoorsBack(doors);
                    bool late = PlgTook(kPlg + 8, since);
                    c[late ? kPlg + 3 : kPlg + 1]++;
                    if (!late && r.mType != RoutePlanResultType.Succeeded && PlgLookTwice())
                    {
                        since = SrcNowUs();
                        r = PlanFromPointOrig(startPosition);  // the game's own body, no job and no memo in between
                        PlgTook(kPlg + 7, since);
                        PlgCompared(r.mType == RoutePlanResultType.Succeeded);
                    }
                    PlgFound(s, this, r);
                    return r;
                }
                finally { PlgDrop(); }
            }
            public RoutePlanResult LegOrig(Vector3 startPosition) { return default(RoutePlanResult); }  // receives what stood on Route.PlanFromPoint before
        }
    }
}
