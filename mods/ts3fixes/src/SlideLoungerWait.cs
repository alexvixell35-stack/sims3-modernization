using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // slideloungerwait (tuning kSlideLoungerWait, ON by default: user rule 2026-12-22 for water / swim / dive fixes; docs/2147).
    // EA bug fix, stuck Sim.
    //
    // [verified, decompiled WaterSlide / DivingBoard.GetStateAndConfigureSMCForSimEnteringPool] With the Sim already in the
    // "Idle" state at the top, EA asks Queries.GetObjectsIntersectingObject(slide) and, while ANY PoolLounger is in the
    // answer, cancels the RelaxingPosture of the Sims using it, sleeps 3 ticks and asks again. The loop has no timeout and
    // no exit-reason test, and it does not look at whether the lounger is used at all: a lounger nobody lies on (left in
    // the pool by PoolLounger.RelaxingPosture.OnReset, by a failed TryToAddTemporary at GetOutOfLounger, or put there by
    // the player) keeps the Sim at the top for good, holding the slide's use list and line. A Sim that does not leave its
    // lounger has the same effect.
    // Fix: the wait ends when no lounger in the answer has had a Sim in its use list for kSlwIdleTicks, or after
    // kSlwHardTicks in all. It ends the way EA's own loop ends: our hook on the query (scoped to the slide or board whose
    // GetState... call is running) leaves the loungers out of the answer, so EA's loop breaks and EA's
    // EnableFootprintAndPushSims and slide follow. The Sim lands through the lounger (a brief, smooth clip). All Sims:
    // this ends a hang, results for a slide with no lounger are EA's.
    //
    // Counters: [28640] waits ended, no Sim on the lounger; [28641] waits ended at the hard cap; [28642] would end with the
    // switch off (once per wait); [28643] errors; [28644] waits that saw a lounger. Check: SlideLoungerWaitChecks.cs.
    public static partial class Fixes
    {
        const int kSlwIdle = 28640, kSlwHard = 28641, kSlwWould = 28642, kSlwErrors = 28643, kSlwWaits = 28644;
        internal const long kSlwIdleTicks = 30, kSlwHardTicks = 1800;  // ours, not EA tuning: about 1 s and 60 s at normal speed

        sealed class SlwWait { public long Start = -1, IdleSince = -1; public bool WouldCounted, Released; }
        static readonly Dictionary<ulong, SlwWait> sSlw = new Dictionary<ulong, SlwWait>();

        static void ApplySlideLoungerWait()
        {
            Type[] sig = new Type[] { typeof(Sim), typeof(StateMachineClient), typeof(Slot), typeof(Slot), typeof(Posture) };
            Patch(typeof(WaterSlide), "GetStateAndConfigureSMCForSimEnteringPool", sig, typeof(SlwSlideHook), "ConfigHook", "ConfigOrig");
            Patch(typeof(DivingBoard), "GetStateAndConfigureSMCForSimEnteringPool", sig, typeof(SlwBoardHook), "ConfigHook", "ConfigOrig");
            Patch(typeof(Sims3.Gameplay.Queries), "GetObjectsIntersectingObject", new Type[] { typeof(ObjectGuid) }, typeof(SlwQueryHook), "QueryHook", "QueryOrig");
        }

        // Pure (also used by the check). 0 = keep waiting as EA does, 1 = end: no Sim on any lounger for kSlwIdleTicks,
        // 2 = end: the wait as a whole reached kSlwHardTicks.
        internal static int SlwDecide(bool anyLounger, bool anyUsed, long idleFor, long waited)
        {
            if (!anyLounger) return 0;
            if (!anyUsed && idleFor >= kSlwIdleTicks) return 1;
            return waited >= kSlwHardTicks ? 2 : 0;
        }

        static GameObject[] SlwWithoutLoungers(GameObject[] r)
        {
            List<GameObject> l = new List<GameObject>(r.Length);
            foreach (GameObject g in r) if (!(g is PoolLounger)) l.Add(g);
            return l.ToArray();
        }

        // The query's answer for an object whose pool-entry call is running; EA's answer otherwise.
        static GameObject[] SlwAnswer(ulong id, GameObject[] r)
        {
            SlwWait w;
            if (r == null || r.Length == 0 || !sSlw.TryGetValue(id, out w)) return r;
            int[] c = PatchCounters();
            try
            {
                if (w.Released) return SlwWithoutLoungers(r);
                bool any = false, used = false;
                foreach (GameObject g in r)
                {
                    if (!(g is PoolLounger)) continue;
                    any = true;
                    if (g.ActorsUsingMe != null && g.ActorsUsingMe.Count > 0) used = true;
                }
                if (!any) { w.IdleSince = -1; return r; }
                long now = Simulator.TicksElapsed();
                if (w.Start < 0) { w.Start = now; c[kSlwWaits]++; }
                if (used) w.IdleSince = -1;
                else if (w.IdleSince < 0) w.IdleSince = now;
                int d = SlwDecide(true, used, w.IdleSince < 0 ? 0 : now - w.IdleSince, now - w.Start);
                if (d == 0) return r;
                if (!ShortcutOn("slideloungerwait"))
                {
                    if (!w.WouldCounted) { w.WouldCounted = true; c[kSlwWould]++; }
                    return r;
                }
                w.Released = true;
                c[d == 1 ? kSlwIdle : kSlwHard]++;
                return SlwWithoutLoungers(r);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSlwErrors]++; }
            return r;
        }

        static ulong SlwEnter(GameObject o)
        {
            try
            {
                ulong id = o.ObjectId.Value;
                if (id != 0) sSlw[id] = new SlwWait();
                return id;
            }
            catch (Exception) { PatchCounters()[kSlwErrors]++; return 0; }
        }

        public class SlwSlideHook
        {
            public string ConfigHook(Sim s, StateMachineClient smc, Slot insideSlot, Slot outsideSlot, Posture targetPosture)
            {
                ulong id = SlwEnter((GameObject)(object)this);
                try { return ConfigOrig(s, smc, insideSlot, outsideSlot, targetPosture); }
                finally { if (id != 0) sSlw.Remove(id); }
            }
            public string ConfigOrig(Sim s, StateMachineClient smc, Slot insideSlot, Slot outsideSlot, Posture targetPosture) { return null; } // receives WaterSlide.GetStateAndConfigureSMCForSimEnteringPool's original header
        }

        public class SlwBoardHook
        {
            public string ConfigHook(Sim s, StateMachineClient smc, Slot insideSlot, Slot outsideSlot, Posture targetPosture)
            {
                ulong id = SlwEnter((GameObject)(object)this);
                try { return ConfigOrig(s, smc, insideSlot, outsideSlot, targetPosture); }
                finally { if (id != 0) sSlw.Remove(id); }
            }
            public string ConfigOrig(Sim s, StateMachineClient smc, Slot insideSlot, Slot outsideSlot, Posture targetPosture) { return null; } // receives DivingBoard.GetStateAndConfigureSMCForSimEnteringPool's original header
        }

        public class SlwQueryHook
        {
            public static GameObject[] QueryHook(ObjectGuid objId)
            {
                GameObject[] r = QueryOrig(objId);
                return sSlw.Count == 0 ? r : SlwAnswer(objId.Value, r);
            }
            public static GameObject[] QueryOrig(ObjectGuid objId) { return null; } // receives Sims3.Gameplay.Queries.GetObjectsIntersectingObject's original header
        }
    }
}
