using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A horse on a whole jumping course, HorseJump.RunJumpingCourse (docs/12794). No tuning change, nothing new in a save. Ridden horses only: the tuning of the
    // order wants a person from teen up with Riding 2 in the saddle, so a free horse is refused.
    //
    //  coursenull    ON. A ridden horse that stands within 4.5 m of the first jump is first sent a few steps back (DoPlan). When the way to that place is 13.5 m or longer the game drops the idea
    //                and clears the course's route, which does not exist yet on a first plan: a null error ends the order. Fix: a first plan gets an empty route to clear.
    //  coursesmooth  OFF until a run has shown clean counters. The plan of all laps is put together in one go: Sim.PlanRunUsingPathPoints pauses only while it plans the first lap. Copying
    //                the further laps and smoothing the whole run stop the game: seven frames of 121-238 ms [logged, 2027-01-02]. Fix: a pause of one tick before the next piece once
    //                kCrsStretch has gone by, only inside that method, never on the ride to the run-up place. The course itself stays the same. One piece cannot be split.
    //                Its three hooks are put in only when the switch is on at load (a test needs a package built with --on coursesmooth).
    //
    // Counters: 126180 null errors in a first plan (off) / 126181 first plans that cleared the empty route (on) / 126182 errors of coursenull / 126183 courses planned (off) /
    // 126184 the same (on) / 126185 pauses that gave nothing: the task may not sleep, or no new tick came (on) / 126186 pauses (on) / 126187 longest stretch without a pause, microseconds (off) / 126188 the same (on) /
    // 126189 longest single piece, microseconds (both).
    public static partial class Fixes
    {
        const int kCrs = 126180;
        const int kCrsStretch = 4000;  // microseconds; a frame has 16700
        const int kCrsTasks = 64;

        // One course being planned. A task has at most one; none is kept in a save. The numbers below the line are for the check.
        class CrsPlan
        {
            public bool Laps;  // inside Sim.PlanRunUsingPathPoints: only there are the pieces the course's own
            public bool On;
            public long Tick;
            public uint Since;  // start of the stretch without a pause = of the work in this tick
            //
            public int Late;  // pieces begun although kCrsStretch had gone by
            public int Pauses, Empty;  // Empty: no new tick came
            public int StretchUs, PieceUs;
            public bool NullError, Cleared;
        }
        static readonly Dictionary<ulong, CrsPlan> sCrsPlans = new Dictionary<ulong, CrsPlan>();
        static ulong sCrsWatch;  // the check's rider, 0 = none
        static CrsPlan sCrsLast;  // her last finished plan

        static void ApplyHorseCourse()
        {
            Type course = typeof(HorseJump).GetNestedType("RunJumpingCourse", kStaticAll | System.Reflection.BindingFlags.Instance);
            if (course == null) { AppliedLog().Add("coursenull: not found: HorseJump.RunJumpingCourse"); return; }
            Patch(course, "DoPlan", new Type[] { typeof(Route), typeof(bool), typeof(bool).MakeByRefType() }, typeof(CrsPlanHook), "CourseHook", "CourseOrig");
        }

        public class CrsPlanHook
        {
            public Route CourseHook(Route r, bool bReplan, ref bool success)
            {
                if (bReplan || r != null) return CourseOrig(r, bReplan, ref success);
                Route spare = CrsSpare(this);
                CrsBegin();
                try
                {
                    Route made = CourseOrig(spare, false, ref success);
                    if (spare == null) return made;
                    CrsCleared(spare);
                    return made == spare ? null : made;  // no plan was made: the game's own answer
                }
                catch (NullReferenceException)
                {
                    CrsNullError(spare == null);
                    throw;
                }
                finally { CrsEnd(); }
            }
            public Route CourseOrig(Route r, bool bReplan, ref bool success) { return null; }  // receives HorseJump.RunJumpingCourse.DoPlan
        }

        // The horse: the one the told Sim rides; as in the game, the told one itself when it rides nothing.
        static Sim CrsHorse(object order)
        {
            Sim s = ((InteractionInstance)order).InstanceActor as Sim;
            return s == null ? null : s.Parent as Sim ?? s;
        }

        // An empty route, marked: the game takes the mark away when it clears the route.
        static Route CrsSpare(object order)
        {
            if (!ShortcutOn("coursenull")) return null;
            try
            {
                Sim horse = CrsHorse(order);
                if (horse == null) return null;
                Route r = horse.CreateRoute();
                r.SetOption(Route.RouteOption.DisableAvoidance, true);
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCrs + 2]++; return null; }
        }

        static void CrsCleared(Route spare)
        {
            if (spare.GetOption(Route.RouteOption.DisableAvoidance)) return;
            PatchCounters()[kCrs + 1]++;
            CrsPlan p = CrsMine();
            if (p != null) p.Cleared = true;
        }

        static void CrsNullError(bool gameRule)
        {
            PatchCounters()[gameRule ? kCrs : kCrs + 2]++;
            CrsPlan p = CrsMine();
            if (p != null) p.NullError = true;
        }

        static void CrsBegin()
        {
            if (sCrsPlans.Count >= kCrsTasks) sCrsPlans.Clear();
            sCrsPlans[Simulator.CurrentTask.Value] = new CrsPlan();
        }

        static void CrsEnd()
        {
            ulong task = Simulator.CurrentTask.Value;
            if (task == sCrsWatch) sCrsPlans.TryGetValue(task, out sCrsLast);
            sCrsPlans.Remove(task);
        }

        // The smoothing, to the end of the file (tools/static/check-live-map.ts reads the switch of the hooks from the code after this method).
        // From ApplyTuned: in Apply the switch still has its C# default, so a package that turns it on got no hooks (run multi-29g, 2027-01-02).
        static void ApplyCourseSmooth()
        {
            if (!ShortcutOn("coursesmooth")) return;  // every route of the game goes through the last two
            Patch(typeof(Sim), "PlanRunUsingPathPoints", new Type[] { typeof(List<ObjectGuid>), typeof(List<int>), typeof(List<Vector3>), typeof(List<Vector3>), typeof(uint), typeof(bool), typeof(bool), typeof(List<ObjectGuid>), typeof(Route) }, typeof(CrsLapsHook), "LapsHook", "LapsOrig");
            Patch(typeof(ScriptCore.Route), "InsertRouteSubPathsAtIndex", typeof(CrsRouteHook), "InsertHook", "InsertOrig");
            Patch(typeof(ScriptCore.Route), "SmoothenSubPathConnections", typeof(CrsRouteHook), "SmoothHook", "SmoothOrig");
        }

        // The laps begin or end. Training posts use the same method without a CrsPlan and are left alone.
        static void CrsLaps(bool begin)
        {
            CrsPlan p = CrsMine();
            if (p == null) return;
            p.Laps = begin;
            if (!begin) return;
            p.On = ShortcutOn("coursesmooth");
            CrsRestart(p);
            PatchCounters()[p.On ? kCrs + 4 : kCrs + 3]++;
        }

        public class CrsLapsHook
        {
            public Route LapsHook(List<ObjectGuid> objIds, List<int> pathIndices, List<Vector3> f, List<Vector3> b, uint numMaxPosts, bool bOneWay, bool returnToStartIfOne, List<ObjectGuid> objsToIgnoreForRoute, Route r)
            {
                if (sCrsPlans.Count == 0) return LapsOrig(objIds, pathIndices, f, b, numMaxPosts, bOneWay, returnToStartIfOne, objsToIgnoreForRoute, r);
                CrsLaps(true);
                try { return LapsOrig(objIds, pathIndices, f, b, numMaxPosts, bOneWay, returnToStartIfOne, objsToIgnoreForRoute, r); }
                finally { CrsLaps(false); }
            }
            public Route LapsOrig(List<ObjectGuid> objIds, List<int> pathIndices, List<Vector3> f, List<Vector3> b, uint numMaxPosts, bool bOneWay, bool returnToStartIfOne, List<ObjectGuid> objsToIgnoreForRoute, Route r) { return null; }  // receives Sim.PlanRunUsingPathPoints
        }

        static void CrsRestart(CrsPlan p)
        {
            p.Tick = Simulator.TicksElapsed();
            p.Since = SrcNowUs();
        }

        static CrsPlan CrsMine()
        {
            CrsPlan p;
            return sCrsPlans.Count > 0 && sCrsPlans.TryGetValue(Simulator.CurrentTask.Value, out p) ? p : null;
        }

        // Before a piece. Keeps nothing of ours in the sleeping frame.
        static void CrsPause()
        {
            CrsPlan p = CrsMine();
            if (p == null || !p.Laps) return;
            if (p.Tick != Simulator.TicksElapsed()) { CrsRestart(p); return; }  // the game paused by itself
            if (unchecked((int)(SrcNowUs() - p.Since)) < kCrsStretch) return;
            if (!p.On) { p.Late++; return; }
            if (!MayYield()) { p.Late++; PatchCounters()[kCrs + 5]++; return; }
            PatchCounters()[kCrs + 6]++;
            p.Pauses++;
            p = null;
            Simulator.Sleep(0);
            p = CrsMine();
            if (p == null) return;
            if (p.Tick != Simulator.TicksElapsed()) { CrsRestart(p); return; }
            p.Empty++;  // the same tick: the stretch goes on
            PatchCounters()[kCrs + 5]++;
        }

        static void CrsDone(uint since)
        {
            CrsPlan p = CrsMine();
            if (p == null || !p.Laps) return;
            uint now = SrcNowUs();
            int[] c = PatchCounters();
            int piece = unchecked((int)(now - since)), stretch = unchecked((int)(now - p.Since)), slot = p.On ? kCrs + 8 : kCrs + 7;
            if (piece > c[kCrs + 9]) c[kCrs + 9] = piece;
            if (stretch > c[slot]) c[slot] = stretch;
            if (piece > p.PieceUs) p.PieceUs = piece;
            if (stretch > p.StretchUs) p.StretchUs = stretch;
        }

        public class CrsRouteHook
        {
            public void InsertHook(uint pathIndex, Route r)
            {
                if (sCrsPlans.Count == 0) { InsertOrig(pathIndex, r); return; }
                CrsPause();
                uint since = SrcNowUs();
                InsertOrig(pathIndex, r);
                CrsDone(since);
            }
            public void InsertOrig(uint pathIndex, Route r) { }  // receives ScriptCore.Route.InsertRouteSubPathsAtIndex

            public void SmoothHook()
            {
                if (sCrsPlans.Count == 0) { SmoothOrig(); return; }
                CrsPause();
                uint since = SrcNowUs();
                SmoothOrig();
                CrsDone(since);
            }
            public void SmoothOrig() { }  // receives ScriptCore.Route.SmoothenSubPathConnections
        }
    }
}
