using System;
using System.Collections.Generic;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // simblockmemo / simblockmemohh (docs/977 §2, default off). Sim-avoidance replans that cannot give a new answer.
    //
    // [verified, decompiled ObstacleEncounteredRouteInterruptAction / DestinationObstructedRouteInterruptAction] A walking
    // Sim that stops for a Sim runs the game's stand-and-wait with "blocked by people" set on its route and, while the plan
    // stays failed, replans that route at the top of every wait cycle (one wait animation, about 3.7 sim-min), up to 50
    // sim-min. [measured, routefaillog lines in ~560 run logs, docs/977 §1] of 6009 failed household replans that named a
    // Sim as blocker, 3944 (66%) were the same route asking again with the same result, the same blocker and the walker,
    // the blocker and the goal in the same place to 0.1 m: 101 s of sim-thread planning, 672 of them 50 ms or longer.
    //
    // Fix, in the Replan hook (RouteBackoff.cs ReplanHook), rules in SimBlockMemoCore: a Replan of a route that has "blocked
    // by people" set and still holds the failure of its last real plan returns that failure without planning when the
    // scene has not moved (the walker, the goal and every Sim within kSceneRadiusM of either, to 5 cm), at most
    // kSimBlockMemoMaxSkips times in a row and within kSimBlockMemoMaxAgeMin of the real plan. The route is not touched (it
    // already holds that result), so every caller takes the branch it took last time. A change the hash cannot see (a door,
    // an object moved) is planned for at the next real plan, two wait cycles later at most.
    //
    // Scope: simblockmemo = Sims the player does not control; simblockmemohh = household and selected Sims (each alone,
    // HhSharedCore.Scope). Off: counts what it would skip (6543). Counters 6540-6549.
    public static partial class Fixes
    {
        const int kSbmAsks = 6540, kSbmRemembered = 6541, kSbmAnswered = 6542, kSbmWould = 6543, kSbmMsSaved = 6544, kSbmCapped = 6545,
            kSbmChanged = 6546, kSbmErrors = 6547, kSbmExempt = 6548, kSbmOld = 6549;

        static readonly Dictionary<ulong, SimBlockMemoCore.Entry> sSbm = new Dictionary<ulong, SimBlockMemoCore.Entry>();
        static readonly Dictionary<ulong, DateAndTime> sSbmAt = new Dictionary<ulong, DateAndTime>();

        static long SbmScene(Sims3.Gameplay.Actors.Sim sim, Vector3 goal)
        {
            long h = 0;
            unchecked
            {
                Vector3 p = sim.Position;
                h += SimBlockMemoCore.Mix(sim.ObjectId.Value, p.x, p.y, p.z);
                if (goal != Vector3.Invalid) h += SimBlockMemoCore.Mix(1UL, goal.x, goal.y, goal.z);
                foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>(p, SimBlockMemoCore.kSceneRadiusM))
                    if (s != sim) { Vector3 q = s.Position; h += SimBlockMemoCore.Mix(s.ObjectId.Value, q.x, q.y, q.z); }
                if (goal != Vector3.Invalid)
                    foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>(goal, SimBlockMemoCore.kSceneRadiusM))
                        if (s != sim) { Vector3 q = s.Position; h += SimBlockMemoCore.Mix(s.ObjectId.Value ^ 0x5555UL, q.x, q.y, q.z); }
            }
            return h;
        }

        static Sims3.Gameplay.Actors.Sim SbmSim(ScriptCore.Route r)
        {
            IScriptProxy f = r.Follower;
            return f != null ? f.Target as Sims3.Gameplay.Actors.Sim : null;
        }

        // Before the real Replan. True = answered (res = the route's own failed result, nothing planned).
        static bool SbmAnswer(ScriptCore.Route r, out RoutePlanResult res)
        {
            res = default(RoutePlanResult);
            if (sSbm.Count == 0) return false;
            int[] c = PatchCounters();
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                SimBlockMemoCore.Entry e;
                if (sim == null || !sSbm.TryGetValue(sim.ObjectId.Value, out e)) return false;
                bool people = r.GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople);
                RoutePlanResult cur = r.PlanResult;
                if (!object.ReferenceEquals(e.Route, r) || !people || cur.Succeeded()) return false;
                c[kSbmAsks]++;
                DateAndTime at;
                float age = sSbmAt.TryGetValue(sim.ObjectId.Value, out at) ? SimClock.ElapsedTime(TimeUnit.Minutes, at) : float.NaN;
                int d = SimBlockMemoCore.Decide(e, r, people, true, (int)cur.mType, cur.mBlockerObjectId, SbmScene(sim, r.GetApproximateOriginalDestination()),
                    age, Instantiator.kSimBlockMemoMaxSkips, Instantiator.kSimBlockMemoMaxAgeMin);
                if (d == SimBlockMemoCore.kChanged) { c[kSbmChanged]++; return false; }
                if (d == SimBlockMemoCore.kCapped) { c[kSbmCapped]++; return false; }
                if (d == SimBlockMemoCore.kOld) { c[kSbmOld]++; return false; }
                if (d != SimBlockMemoCore.kAnswer) return false;
                int s = HhSharedCore.Scope(true, true, IsPlayerSim(sim), ShortcutOn("simblockmemo"), ShortcutOn("simblockmemohh"));
                if (s == HhSharedCore.kExempt) { c[kSbmExempt]++; return false; }
                if (s != HhSharedCore.kGo) { c[kSbmWould]++; e.Skips++; return false; }  // compare mode: the cap still applies, so "would" counts the same asks
                e.Skips++;
                c[kSbmAnswered]++;
                c[kSbmMsSaved] += e.Ms;
                res = cur;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSbmErrors]++; return false; }  // on any doubt the route plans as usual
        }

        static void SbmForget(ScriptCore.Route r)
        {
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                SimBlockMemoCore.Entry e;
                if (sim != null && sSbm.TryGetValue(sim.ObjectId.Value, out e) && object.ReferenceEquals(e.Route, r)) { sSbm.Remove(sim.ObjectId.Value); sSbmAt.Remove(sim.ObjectId.Value); }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbmErrors]++; }
        }

        // After every real Replan of a Sim's route: remember a people-blocked failure, forget anything else.
        static void SbmNote(ScriptCore.Route r, RoutePlanResult res, uint t0)
        {
            try
            {
                Sims3.Gameplay.Actors.Sim sim = SbmSim(r);
                if (sim == null) return;
                ulong id = sim.ObjectId.Value;
                bool people = r.GetOption(Sims3.SimIFace.Route.RouteOption.BlockedByPeople);
                bool failed = !res.Succeeded();
                if (!people || !failed)
                {
                    if (sSbm.Count > 0) { sSbm.Remove(id); sSbmAt.Remove(id); }
                    return;
                }
                if (sSbm.Count > 128) { sSbm.Clear(); sSbmAt.Clear(); }  // bound: entries of Sims that left (one per Sim at most)
                SimBlockMemoCore.Entry e;
                sSbm.TryGetValue(id, out e);
                int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                e = SimBlockMemoCore.Note(e, r, true, true, (int)res.mType, res.mBlockerObjectId, SbmScene(sim, r.GetApproximateOriginalDestination()), ms);
                sSbm[id] = e;
                sSbmAt[id] = SimClock.CurrentTime();
                PatchCounters()[kSbmRemembered]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSbmErrors]++; }
        }
    }
}
