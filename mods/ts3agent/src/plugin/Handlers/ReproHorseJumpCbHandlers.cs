using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_horsejumpcb {phase: "start" | "poll" | "cut" | "end"} (repro-1221; forced repro horsejumpcb-forced; Pets world with a
    //   horse jump course, e.g. Appaloosa Plains). Builds "a course jump is deleted while a horse runs HorseJump+RunJumpingCourse"
    //   with EA's own interaction:
    //   start: picks a lot with at least 2 usable front jumps (not cavaletti, not down; a lot not used by an earlier start when
    //     there is one), a free front jump there and the nearest adult NPC horse (not in the active household, not wild, not a
    //     unicorn); the horse's queue is cancelled, it is moved 4 m behind the jump when it is over 15 m away, and EA's
    //     RunJumpingCourse.Singleton is pushed user-directed on that jump.
    //     Answer {"phase":"start","lot":"<name>","jumps":<n>,"queued":true}.
    //   poll: {"phase":"poll","running":<the horse's CurrentInteraction is that run and its HorseJumps has 2+ entries>} (for until).
    //   cut: destroys one other jump of the run's HorseJumps (GameObject.Destroy, as a sale or delete does) and cancels the horse's
    //     interactions, so EA's RunJumpingCourse.Cleanup runs with a course jump GetObject can no longer find; ts3fixes' hook judges
    //     it there. Answer {"phase":"cut","running":true,"course":<n>,"destroyed":true,"callbacks":<run's PostPlanCallback entries>}.
    //   end: counts the run's entries still on the static Route.PostPlanCallback ("left"), then takes them off (test cleanup, so
    //     the OFF arm does not leave a dead callback for the rest of the run). Answer {"phase":"end","left":<n>,"removed":<n>}.
    //   The switch is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproHorseJumpCb() { Dispatcher.Register("repro_horsejumpcb", ReproHorseJumpCb); }

        const BindingFlags kRhjAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static List<ulong> sRhjUsed = new List<ulong>();
        static HorseJump sRhjJump;
        static Sim sRhjHorse;
        static InteractionInstance sRhjRun;

        static bool RhjUsable(HorseJump j)
        {
            if (j == null || !j.InWorld || j.LotCurrent == null || !j.IsFrontJump) return false;
            foreach (string n in new string[] { "IsCavaletti", "IsDown" })
            {
                PropertyInfo p = typeof(HorseJump).GetProperty(n, kRhjAll);
                if (p != null && (bool)p.GetValue(j, null)) return false;
            }
            return true;
        }

        static int RhjCallbacks(object only)
        {
            Delegate d = Route.PostPlanCallback;
            if (d == null || only == null) return 0;
            int n = 0;
            foreach (Delegate x in d.GetInvocationList()) if (object.ReferenceEquals(x.Target, only)) n++;
            return n;
        }

        static List<ObjectGuid> RhjCourse(Type runT)
        {
            FieldInfo f = runT.GetField("HorseJumps", kRhjAll);
            return sRhjRun == null || f == null ? null : f.GetValue(sRhjRun) as List<ObjectGuid>;
        }

        static bool RhjRunning(Type runT)
        {
            if (sRhjHorse == null || sRhjHorse.HasBeenDestroyed || sRhjRun == null) return false;
            List<ObjectGuid> c = RhjCourse(runT);
            return sRhjHorse.CurrentInteraction == sRhjRun && c != null && c.Count >= 2;
        }

        static object ReproHorseJumpCb(Args a)
        {
            RequireLive();
            string phase = a.Str("phase", "start");
            Dictionary<string, object> r = Util.Obj();
            r["phase"] = phase;
            Type runT = typeof(HorseJump).GetNestedType("RunJumpingCourse", kRhjAll);
            if (runT == null) throw new McpException("repro_horsejumpcb: HorseJump+RunJumpingCourse not found");
            if (phase == "poll") { r["running"] = RhjRunning(runT); return r; }
            if (phase == "cut")
            {
                bool running = RhjRunning(runT);
                r["running"] = running;
                if (!running) throw new McpException("repro_horsejumpcb cut: the course run is not going");
                List<ObjectGuid> jumps = RhjCourse(runT);
                r["course"] = jumps.Count;
                r["callbacks"] = RhjCallbacks(sRhjRun);
                HorseJump gone = null;
                for (int i = jumps.Count - 1; i >= 0 && gone == null; i--)
                {
                    HorseJump j = GameObject.GetObject<HorseJump>(jumps[i]);
                    if (j != null && j != sRhjJump) gone = j;
                }
                if (gone == null) throw new McpException("repro_horsejumpcb cut: no other course jump");
                gone.Destroy();
                r["destroyed"] = GameObject.GetObject<HorseJump>(gone.ObjectId) == null;
                sRhjHorse.InteractionQueue.CancelAllInteractions();
                return r;
            }
            if (phase == "end")
            {
                int left = RhjCallbacks(sRhjRun), removed = 0;
                r["left"] = left;
                if (left > 0)
                {
                    foreach (Delegate x in Route.PostPlanCallback.GetInvocationList())
                        if (object.ReferenceEquals(x.Target, sRhjRun)) { Route.PostPlanCallback = (Route.PostPlanDelegate)Delegate.Remove(Route.PostPlanCallback, x); removed++; }
                }
                r["removed"] = removed;
                sRhjRun = null; sRhjJump = null; sRhjHorse = null;
                return r;
            }
            if (phase != "start") throw new McpException("repro_horsejumpcb: phase start|poll|cut|end");
            Dictionary<Lot, int> per = new Dictionary<Lot, int>();
            foreach (HorseJump j in Sims3.Gameplay.Queries.GetObjects<HorseJump>())
            {
                if (!RhjUsable(j)) continue;
                int n; per.TryGetValue(j.LotCurrent, out n); per[j.LotCurrent] = n + 1;
            }
            Lot best = null; int bn = 0; bool fresh = false;
            foreach (KeyValuePair<Lot, int> kv in per)
            {
                if (kv.Value < 2) continue;
                bool f = !sRhjUsed.Contains(kv.Key.LotId);
                if (best == null || (f && !fresh) || (f == fresh && kv.Value > bn)) { best = kv.Key; bn = kv.Value; fresh = f; }
            }
            if (best == null) throw new McpException("repro_horsejumpcb: no lot with 2 usable course jumps (" + per.Count + " lots with jumps)");
            sRhjUsed.Add(best.LotId);
            sRhjJump = null;
            foreach (HorseJump j in best.GetObjects<HorseJump>()) if (RhjUsable(j) && !j.InUse) { sRhjJump = j; break; }
            if (sRhjJump == null) throw new McpException("repro_horsejumpcb: every course jump on " + best.Name + " is in use");
            Household act = Household.ActiveHousehold;
            float bd = float.MaxValue; sRhjHorse = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || !s.InWorld || !s.IsHorse || s.IsWildAnimal || s.SimDescription.IsUnicorn || s.Household == act || s.SimDescription.ChildOrBelow) continue;
                float d = (s.Position - sRhjJump.Position).LengthSqr();
                if (d < bd) { bd = d; sRhjHorse = s; }
            }
            if (sRhjHorse == null) throw new McpException("repro_horsejumpcb: no adult NPC horse in the world (spawn_horse first)");
            sRhjHorse.InteractionQueue.CancelAllInteractions();
            if ((sRhjHorse.Position - sRhjJump.Position).Length() > 15f) sRhjHorse.SetPosition(sRhjJump.Position + sRhjJump.ForwardVector * -4f);
            FieldInfo sf = runT.GetField("Singleton", kRhjAll);
            InteractionDefinition def = sf == null ? null : sf.GetValue(null) as InteractionDefinition;
            if (def == null) throw new McpException("repro_horsejumpcb: RunJumpingCourse.Singleton not found");
            sRhjRun = def.CreateInstance(sRhjJump, sRhjHorse, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["lot"] = best.Name;
            r["jumps"] = bn;
            r["queued"] = sRhjRun != null && sRhjHorse.InteractionQueue.Add(sRhjRun);
            return r;
        }
    }
}
