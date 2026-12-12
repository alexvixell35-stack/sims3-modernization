using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // stair_trial (stacked-stairs work): timed multi-Sim stair walks, measured in game every frame.
    //   stair_trial {legs: [{sim, start?: [x,y,z], goal: [x,y,z], delay_ms?: 0, jitter_ms?: 0 (added (trial % 5) times)}], trials?: 10, timeout_min?: 5,
    //                landings?: [[x,y,z]...], radius?: 2.5, still_ms?: 1000, label?}
    //     Each trial: every leg's Sim walks to its start (Go Here, one Sim at a time, not measured, no placement), then each
    //     gets a user-directed Go Here to its goal after its delay. Sampled each frame until every Sim arrived (within 1 m
    //     flat of the goal, on the goal's level) or timeout_min sim-minutes passed.
    //   stair_trial {result: true} -> the last batch: per trial and leg arrived, sim-min, level sequence, level reversals
    //     (x,y,x: a down-then-back-up or up-then-back-down), Go Here ended early (route fail or cancel), stand-waits
    //     (no 5 cm of movement for still_ms wall-clock within radius of a landing, before arrival) with their lengths;
    //     plus totals. One batch at a time.
    public static partial class Handlers
    {
        static void RegisterStairTrial() { Dispatcher.Register("stair_trial", StairTrial); }

        sealed class StLeg
        {
            public Sim Sim;
            public Vector3 Start = Vector3.Invalid, Goal;
            public int DelayMs, JitterMs;
        }

        sealed class StRun
        {
            public bool Arrived, Ended, Sent;
            public float ArriveMin = -1f;
            public readonly List<int> Levels = new List<int>();
            public readonly List<int> WaitMs = new List<int>();
            public Vector3 StillAt = Vector3.Invalid;
            public int StillSince;
            public InteractionInstance Order;
        }

        static readonly List<string> sStLines = new List<string>();
        static bool sStBusy, sStStop;
        static int sStSetupFails;
        static string sStState = "idle";
        static int sStTotRuns, sStTotArrived, sStTotLate, sStTotEnded, sStTotRev, sStTotWaits, sStTotWaitMs, sStTotMaxWait;

        static object StairTrial(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("stop", false)) { sStStop = true; r["stopping"] = sStBusy; return r; }
            if (a.Bool("result", false))
            {
                r["state"] = sStState;
                r["totals"] = "runs " + sStTotRuns + " arrived " + sStTotArrived + " late " + sStTotLate + " ended_early " + sStTotEnded
                    + " reversals " + sStTotRev + " standwaits " + sStTotWaits + " wait_ms " + sStTotWaitMs + " max_wait_ms " + sStTotMaxWait + " setup_fails " + sStSetupFails;
                lock (sStLines) r["lines"] = new List<string>(sStLines);
                return r;
            }
            RequireLive();
            if (sStBusy) throw new McpException("a stair_trial batch is running");
            List<StLeg> legs = new List<StLeg>();
            foreach (object o in a.List("legs") ?? new List<object>())
            {
                Args l = new Args(o as Dictionary<string, object>);
                StLeg leg = new StLeg();
                leg.Sim = Util.FindSim(l, "sim");
                leg.Goal = StVec(l.List("goal"));
                if (l.Has("start")) leg.Start = StVec(l.List("start"));
                leg.DelayMs = l.Has("delay_ms") ? (int)l.Double("delay_ms") : 0;
                leg.JitterMs = l.Has("jitter_ms") ? (int)l.Double("jitter_ms") : 0;
                legs.Add(leg);
            }
            if (legs.Count == 0) throw new McpException("legs needed");
            List<Vector3> landings = new List<Vector3>();
            foreach (object o in a.List("landings") ?? new List<object>()) landings.Add(StVec(o as List<object>));
            int trials = a.Has("trials") ? (int)a.Double("trials") : 10;
            float timeout = a.Has("timeout_min") ? (float)a.Double("timeout_min") : 5f;
            float radius = a.Has("radius") ? (float)a.Double("radius") : 2.5f;
            int stillMs = a.Has("still_ms") ? (int)a.Double("still_ms") : 1000;
            string label = a.Has("label") ? a.Str("label") : "trial";
            lock (sStLines) sStLines.Clear();
            sStTotRuns = sStTotArrived = sStTotLate = sStTotEnded = sStTotRev = sStTotWaits = sStTotWaitMs = sStTotMaxWait = sStSetupFails = 0;
            sStStop = false;
            sStBusy = true;
            sStState = "running " + label;
            RunAsync("stair_trial", delegate
            {
                try { for (int t = 0; t < trials && !sStStop; t++) StOneTrial(label, t, legs, landings, timeout, radius, stillMs); sStState = "done " + label; }
                catch (Exception e) { sStState = "error " + DescribeError(e); }
                finally { sStBusy = false; }
            });
            r["started"] = label;
            r["legs"] = legs.Count;
            r["trials"] = trials;
            return r;
        }

        static string StP(Vector3 v) { return v.x.ToString("0.00") + "," + v.y.ToString("0.00") + "," + v.z.ToString("0.00"); }

        static Vector3 StVec(List<object> v)
        {
            if (v == null || v.Count != 3) throw new McpException("a point is [x,y,z]");
            return new Vector3(Convert.ToSingle(v[0]), Convert.ToSingle(v[1]), Convert.ToSingle(v[2]));
        }

        static void StOneTrial(string label, int t, List<StLeg> legs, List<Vector3> landings, float timeout, float radius, int stillMs)
        {
            StRun[] runs = new StRun[legs.Count];
            for (int i = 0; i < legs.Count; i++) runs[i] = new StRun();
            // setup walk (not measured, no teleport: a placed Sim keeps a stale routing level on upper floors): every Sim
            // walks to its start one after another, so the setup itself does not crowd the stairs
            for (int i = 0; i < legs.Count; i++)
            {
                Sim s = legs[i].Sim;
                s.InteractionQueue.CancelAllInteractions();
                if (legs[i].Start == Vector3.Invalid) continue;
                float sm0 = (float)SimClock.ElapsedTime(TimeUnit.Minutes);
                for (int k = 0; k < 3 && !StAt(s, legs[i].Start); k++)
                {
                    InteractionInstance go = StOrder(s, legs[i].Start);
                    while (!StAt(s, legs[i].Start) && s.InteractionQueue.HasInteraction(go) && !sStStop
                           && (float)SimClock.ElapsedTime(TimeUnit.Minutes) - sm0 < 15f) Simulator.Sleep(5);
                }
                if (!StAt(s, legs[i].Start)) sStSetupFails++;
            }
            if (sStStop) return;
            Simulator.Sleep(30);  // let the setup walks settle before the orders
            int t0 = System.Environment.TickCount;
            float m0 = (float)SimClock.ElapsedTime(TimeUnit.Minutes);
            while (true)
            {
                int now = System.Environment.TickCount;
                float min = (float)SimClock.ElapsedTime(TimeUnit.Minutes) - m0;
                bool open = false;
                for (int i = 0; i < legs.Count; i++)
                {
                    StLeg leg = legs[i];
                    StRun run = runs[i];
                    Sim s = leg.Sim;
                    if (!run.Sent)
                    {
                        open = true;
                        if (now - t0 < leg.DelayMs + (t % 5) * leg.JitterMs) continue;
                        run.Order = StOrder(s, leg.Goal);
                        run.Sent = true;
                        if (run.Order == null) run.Ended = true;
                        continue;
                    }
                    if (run.Arrived || run.Ended) continue;
                    Vector3 p = s.Position;
                    int lv = s.Level;
                    if (run.Levels.Count == 0 || run.Levels[run.Levels.Count - 1] != lv) run.Levels.Add(lv);
                    float dx = p.x - leg.Goal.x, dz = p.z - leg.Goal.z;
                    if (StAt(s, leg.Goal))
                    {
                        run.Arrived = true;
                        run.ArriveMin = min;
                        StWaitEnd(run, now, stillMs);
                        continue;
                    }
                    bool queued = s.InteractionQueue.HasInteraction(run.Order);
                    if (!queued)
                    {
                        run.Ended = true;
                        StWaitEnd(run, now, stillMs);
                        continue;
                    }
                    open = true;
                    bool near = false;
                    foreach (Vector3 l in landings)
                    {
                        float lx = p.x - l.x, lz = p.z - l.z;
                        if (lx * lx + lz * lz < radius * radius && Math.Abs(p.y - l.y) < 1.2f) { near = true; break; }
                    }
                    if (run.StillAt != Vector3.Invalid && near && (p - run.StillAt).Length() < 0.05f) continue;
                    StWaitEnd(run, now, stillMs);
                    run.StillAt = near ? p : Vector3.Invalid;
                    run.StillSince = now;
                }
                if (!open || min > timeout || sStStop) break;
                Simulator.Sleep(1);
            }
            int end = System.Environment.TickCount;
            for (int i = 0; i < legs.Count; i++)
            {
                StRun run = runs[i];
                if (!run.Arrived && !run.Ended) StWaitEnd(run, end, stillMs);
                int rev = 0;
                for (int k = 2; k < run.Levels.Count; k++) if (run.Levels[k] == run.Levels[k - 2]) rev++;
                int wsum = 0, wmax = 0;
                foreach (int w in run.WaitMs) { wsum += w; if (w > wmax) wmax = w; }
                sStTotRuns++;
                if (run.Arrived) sStTotArrived++;
                else if (run.Ended) sStTotEnded++;
                else sStTotLate++;
                sStTotRev += rev;
                sStTotWaits += run.WaitMs.Count;
                sStTotWaitMs += wsum;
                if (wmax > sStTotMaxWait) sStTotMaxWait = wmax;
                StringBuilder b = new StringBuilder();
                b.Append(label).Append(" t").Append(t).Append(' ').Append(legs[i].Sim.FirstName)
                 .Append(run.Arrived ? " arrived " + run.ArriveMin.ToString("0.0") + "min" : run.Ended ? " ENDED" : " LATE")
                 .Append(" levels ").Append(string.Join(">", run.Levels.ConvertAll(delegate (int x) { return x.ToString(); }).ToArray()))
                 .Append(" rev ").Append(rev).Append(" waits ").Append(run.WaitMs.Count);
                if (run.WaitMs.Count > 0) b.Append(" [").Append(string.Join(",", run.WaitMs.ConvertAll(delegate (int x) { return x.ToString(); }).ToArray())).Append("ms]");
                lock (sStLines) { sStLines.Add(b.ToString()); if (sStLines.Count > 400) sStLines.RemoveAt(0); }
            }
            foreach (StLeg leg in legs) leg.Sim.InteractionQueue.CancelAllInteractions();
            Simulator.Sleep(10);
        }

        // a user-directed Go Here, as go_here queues it (null when the queue refused it)
        static InteractionInstance StOrder(Sim s, Vector3 pos)
        {
            InteractionInstance ii = Terrain.GoHere.GetSingleton(s, pos).CreateInstance(Terrain.Singleton, s,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            Terrain.GoHere gh = ii as Terrain.GoHere;
            if (gh != null) gh.SetDestination(pos, false);
            SetClickHit(ii, pos);
            return s.InteractionQueue.Add(ii) ? ii : null;
        }

        static bool StAt(Sim s, Vector3 g)
        {
            Vector3 p = s.Position;
            float dx = p.x - g.x, dz = p.z - g.z;
            return dx * dx + dz * dz < 1f && Math.Abs(p.y - g.y) < 1.2f;
        }

        static void StWaitEnd(StRun run, int now, int stillMs)
        {
            if (run.StillAt != Vector3.Invalid && now - run.StillSince >= stillMs) run.WaitMs.Add(now - run.StillSince);
            run.StillAt = Vector3.Invalid;
        }
    }
}
