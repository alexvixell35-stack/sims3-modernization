using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_horsejumpcb (forced repro horsejumpcb-forced, docs/2089; a Pets world with a horse jump, e.g. Appaloosa Plains).
    //   One command, no queue and no ride: the state a course run is in when one of its jumps was deleted is built on an
    //   HorseJump+RunJumpingCourse instance that never runs, and EA's own Cleanup is called on it.
    //   Instance: EA's Singleton.CreateInstance on a jump and a Sim (a horse when there is one). mActiveRoute = the Sim's CreateRoute()
    //   (not planned); EA's own PersistPostLoad puts the PostPlanDelegate on Route.PostPlanCallback; HorseJumps gets one guid
    //   that belongs to no object.
    //   Control: the same with HorseJumps empty. EA's Cleanup must not throw and must take its callback off, in both arms.
    //   Answer {"line":"horsejumpcb force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", ...}. BROKEN = Cleanup threw, the
    //   callback is still there, would (9998) up; FIXED = no throw, none left, 9996 and 9997 up. A callback that is left is
    //   taken off before the answer. No jump, Sim or queue is changed.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproHorseJumpCb() { Dispatcher.Register("repro_horsejumpcb", ReproHorseJumpCb); }

        const BindingFlags kRhjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kRhjRemoved = 9996, kRhjMissing = 9997, kRhjWould = 9998, kRhjErr = 9999;

        static int[] RhjCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kRhjErr) throw new McpException("setup: ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        // The entries of this run on the static Route.PostPlanCallback; takeOff = remove them as well.
        static int RhjCallbacks(object run, bool takeOff)
        {
            Delegate d = Route.PostPlanCallback;
            if (d == null) return 0;
            int n = 0;
            foreach (Delegate x in d.GetInvocationList())
            {
                if (!object.ReferenceEquals(x.Target, run)) continue;
                n++;
                if (takeOff) Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Remove(Route.PostPlanCallback, x);
            }
            return n;
        }

        // Builds one run, calls EA's Cleanup on it. threw = the exception's type name or null; left = callbacks still there.
        static void RhjCleanupOnce(Type runT, HorseJump jump, Sim sim, bool missing, out string threw, out int left)
        {
            FieldInfo sf = runT.GetField("Singleton", kRhjAll), rf = runT.GetField("mActiveRoute", kRhjAll), jf = runT.GetField("HorseJumps", kRhjAll);
            MethodInfo add = runT.GetMethod("PersistPostLoad", kRhjAll);
            InteractionDefinition def = sf == null ? null : sf.GetValue(null) as InteractionDefinition;
            if (def == null || rf == null || jf == null || add == null) throw new McpException("setup: RunJumpingCourse members not found");
            InteractionInstance run = def.CreateInstance(jump, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ObjectGuid> jumps = run == null ? null : jf.GetValue(run) as List<ObjectGuid>;
            if (jumps == null) throw new McpException("setup: no RunJumpingCourse instance");
            if (missing)
            {
                ObjectGuid gone = new ObjectGuid(0x7FFFFFF0DEAD0001UL);
                if (GameObject.GetObject<HorseJump>(gone) != null) throw new McpException("setup: the made-up guid belongs to an object");
                jumps.Add(gone);
            }
            Route route = sim.CreateRoute();
            if (route == null) throw new McpException("setup: CreateRoute gave no route");
            threw = null; left = 0;
            try
            {
                rf.SetValue(run, route);
                add.Invoke(run, null);
                int n = RhjCallbacks(run, false);
                if (n != 1) throw new McpException("setup: " + n + " callbacks of the run instead of 1");
                try { run.Cleanup(); }
                catch (Exception e) { threw = e.GetType().Name; }
                left = RhjCallbacks(run, false);
            }
            finally
            {
                RhjCallbacks(run, true);
                rf.SetValue(run, null);
                jumps.Clear();
            }
        }

        static object ReproHorseJumpCb(Args a)
        {
            RequireLive();
            Type runT = typeof(HorseJump).GetNestedType("RunJumpingCourse", kRhjAll);
            if (runT == null) throw new McpException("setup: HorseJump+RunJumpingCourse not found");
            HorseJump jump = null;
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>())
                if (j != null && j.InWorld && !j.HasBeenDestroyed && !j.InUse) { jump = j; break; }
            if (jump == null) throw new McpException("setup: no free horse jump in this world (Appaloosa Plains has them)");
            Sim sim = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || s.InteractionQueue == null) continue;
                if (sim == null || s.IsHorse) sim = s;
                if (s.IsHorse) break;
            }
            if (sim == null) throw new McpException("setup: no Sim in the world");

            string ctlThrew, threw;
            int ctlLeft, left;
            RhjCleanupOnce(runT, jump, sim, false, out ctlThrew, out ctlLeft);
            bool ctl = ctlThrew == null && ctlLeft == 0;
            int[] c0 = RhjCounters();
            RhjCleanupOnce(runT, jump, sim, true, out threw, out left);
            int[] c1 = RhjCounters();
            int removed = c1[kRhjRemoved] - c0[kRhjRemoved], gone = c1[kRhjMissing] - c0[kRhjMissing];
            int would = c1[kRhjWould] - c0[kRhjWould], err = c1[kRhjErr] - c0[kRhjErr];
            bool? on = ModOn("horsejumpcb");
            string verdict = !ctl || err > 0 ? "NOBUG"
                : on != true && threw != null && left == 1 && would > 0 ? "BROKEN"
                : on == true && threw == null && left == 0 && removed > 0 && gone > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "horsejumpcb force (switch " + (on == true ? "on" : "off") + "): EA's course Cleanup with one jump gone, on a "
                + (sim.IsHorse ? "horse" : "Sim") + ": " + (threw == null ? "no exception" : "threw " + threw) + ", callbacks left " + left
                + "; control without a missing jump: " + (ctlThrew == null ? "no exception" : "threw " + ctlThrew) + ", callbacks left " + ctlLeft
                + "; would " + would + ", callbacks removed " + removed + ", jumps dropped " + gone + ", errors " + err + "; verdict: " + verdict;
            r["would_9998"] = would; r["removed_9996"] = removed; r["missing_9997"] = gone; r["errors_9999"] = err;
            return r;
        }
    }
}
