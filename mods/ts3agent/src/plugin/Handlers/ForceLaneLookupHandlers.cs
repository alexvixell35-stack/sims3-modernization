using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Agent
{
    // lanelookup_force (repro lanelookup-force, docs/2997): the platform and the pool with the most open lanes in the town. Asks EA's own methods, so the same
    // calls run with and without the fix: the lane and the other slot of every slot, compared with the names of the lanes; the time to find the first and
    // the last lane; the time of the whole question of a Sim who crosses it.
    public static partial class Handlers
    {
        static void RegisterForceLaneLookup() { Dispatcher.Register("lanelookup_force", ForceLaneLookup); }

        static float LlUs(Sims3.Gameplay.Function what, int times)
        {
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < times; i++) what();
            float us = w.GetElapsedTimeFloat() / times;
            w.Dispose();
            return us;
        }

        static string LlAsk(string name, PortalComponent pc, Sim sim, ref bool slow, ref bool right)
        {
            uint lanes = pc.GetNumLanes();
            int wrong = 0;
            for (uint i = 0; i < lanes; i++)
            {
                Slot[] s = pc.GetSlotsForLaneIndex(i);
                if (pc.GetLaneIndexFromSlot(s[0]) != i || pc.GetLaneIndexFromSlot(s[1]) != i || pc.GetPairedSlot(s[0]) != s[1] || pc.GetPairedSlot(s[1]) != s[0]) wrong++;
            }
            foreach (Slot none in new Slot[] { Slot.None, pc.GetSlotsForLaneIndex(lanes)[0] })  // a lane that this one does not have
                if (pc.GetLaneIndexFromSlot(none) != uint.MaxValue || pc.GetPairedSlot(none) != Slot.None) wrong++;
            Slot first = pc.GetSlotsForLaneIndex(0)[0], last = pc.GetSlotsForLaneIndex(lanes - 1)[0];
            float a = LlUs(delegate { pc.GetLaneIndexFromSlot(first); }, 100), b = LlUs(delegate { pc.GetLaneIndexFromSlot(last); }, 100);
            // the Sim stands on the outer and on the inner end of twelve lanes for the length of a question. The faster of two tries, else a clean-up of
            // the script memory counts as part of the question.
            float step = 0f;
            long bytes = 0;
            Vector3 home = sim.Position;
            Sims3.Gameplay.Function ask = delegate { bool pref = true; pc.GetStartSlotsForApproachingSim(sim, sim.Position, ref pref); };
            try
            {
                for (uint i = 0; i < lanes; i += lanes / 12)
                    foreach (Slot end in pc.GetSlotsForLaneIndex(i))
                    {
                        sim.SetPosition(pc.Owner.GetPositionOfSlot(end));
                        long was = GC.GetTotalMemory(false);
                        float us = LlUs(ask, 1);
                        bytes = Math.Max(bytes, GC.GetTotalMemory(false) - was);
                        step = Math.Max(step, Math.Min(us, LlUs(ask, 1)));
                    }
            }
            finally { sim.SetPosition(home); }
            slow |= b > 5f * a;
            right &= wrong == 0;
            return name + " with " + lanes + " lanes, " + LlOpen(pc) + " open: wrong answers " + wrong
                + ", first lane " + a.ToString("0.0") + " us, last lane " + b.ToString("0.0") + " us, a Sim who crosses it up to " + (step / 1000f).ToString("0.0") + " ms and " + bytes / 1024 + " KB";
        }

        static int LlOpen(PortalComponent pc)
        {
            int n = 0;
            for (uint i = 0; i < pc.GetNumLanes(); i++) if (Slots.IsSlotEnabled(pc.Owner.ObjectId, (uint)pc.GetSlotsForLaneIndex(i)[1])) n++;
            return n;
        }

        static object ForceLaneLookup(Args a)
        {
            RequireLive();
            PortalComponent platform = null, pool = null;
            foreach (GameObject o in Queries.GetObjects<GameObject>())
            {
                PortalComponent pc = o.PortalComponent;
                if (pc is PlatformPortalComponent && (platform == null || LlOpen(pc) > LlOpen(platform))) platform = pc;
                if (pc is PoolPortalComponent && (pool == null || LlOpen(pc) > LlOpen(pool))) pool = pc;
            }
            if (platform == null || platform.GetNumLanes() < 20) throw new McpException("no platform with 20 lanes in this town");
            bool on = ModOn("lanelookup") == true, slow = false, right = true;
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["platform"] = LlAsk("platform", platform, Sim.ActiveActor, ref slow, ref right);
            r["pool"] = pool == null || pool.GetNumLanes() < 20 ? "no pool with 20 lanes" : LlAsk("pool", pool, Sim.ActiveActor, ref slow, ref right);
            r["line"] = "lanelookup force (switch " + (on ? "on" : "off") + "); verdict: " + (!right ? "WRONG ANSWER" : slow ? "BROKEN" : "FIXED");
            return r;
        }
    }
}
