using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // searchpace_force (repro searchpace-force, docs/2973): how long does an idle Sim wait for its turn in the town's action search queue?
    // And in how many ticks does a row of searches on the Sim's own lot run: on the Sim's own task (autsliceown), and as the queue's task (autqlong)?
    //   {op: "run"}    first the two rows (off: about 90 ms of searches, on: the same number of searches), then looks at the queue every tick for 60 sim-minutes: its length, and for each Sim the ticks from joining to leaving it.
    //                  Run it with the switch off first: that wait is what "on" is compared with
    //   {op: "read"}   the result
    public static partial class Handlers
    {
        static Dictionary<string, object> sSpf;
        static float sSpfWait;  // mean ticks in the queue with the switch off

        static void RegisterForceSearchPace() { Dispatcher.Register("searchpace_force", ForceSearchPace); }

        delegate InteractionInstance SpfFind(CommodityKind c, bool town);
        static readonly int[] sSpfCount = new int[2];  // searches of the off part: own task, queue

        static FieldInfo SpfFx(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes", false);
                FieldInfo f = t == null ? null : t.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
                if (f != null) return f;
            }
            throw new McpException("this ts3fixes has no field " + name);
        }

        // EA's search on the Sim's lot, again and again. kind 0: on the Sim's own task, 1: as if the queue's task ran it
        static void SpfRow(Sim s, int kind, out float ms, out long ticks)
        {
            const BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic;
            bool on = ModOn("autqpace") == true;
            Autonomy a = s.Autonomy;
            FieldInfo type = typeof(Autonomy).GetField("mCurrentSearchType", bf);
            FieldInfo search = SpfFx("sAqpSearch"), pace = SpfFx("sAqpOn");
            SpfFind find = (SpfFind)Delegate.CreateDelegate(typeof(SpfFind), a, typeof(Autonomy).GetMethod("FindBestAction", bf, null, new Type[] { typeof(CommodityKind), typeof(bool) }, null));  // bind-ok: EA's method, swapped or not
            a.IncrementAutonomyDisabled();
            object was = type.GetValue(a);
            FieldInfo force = typeof(Autonomy).GetField("mForceRunLocalAutonomy", bf);  // also for a Sim out of view
            force.SetValue(a, true);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            Simulator.Sleep(0u);
            w.Start();
            long t0 = Simulator.TicksElapsed();
            int n = 0;
            ms = 0f;
            try
            {
                while (on ? n < sSpfCount[kind] : ms < 90f && n < 400)
                {
                    type.SetValue(a, AutonomySearchType.Autonomy);
                    if (on && kind == 1) { search.SetValue(null, true); pace.SetValue(null, true); }
                    find(CommodityKind.None, false);
                    n++;
                    ms = w.GetElapsedTimeFloat() / 1000f;
                }
                ticks = Simulator.TicksElapsed() - t0;
            }
            finally
            {
                if (kind == 1) search.SetValue(null, false);
                type.SetValue(a, was);
                force.SetValue(a, false);
                a.DecrementAutonomyDisabled();
                w.Dispose();
            }
            if (!on) sSpfCount[kind] = n;
        }

        [DoesntRequireTuning]
        sealed class SpfJob : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            class Definition : InteractionDefinition<Sim, Sim, SpfJob>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "ts3agent: searches for a test"; }
            }
            internal static readonly InteractionDefinition Singleton = new Definition();
            internal static float sMs;
            internal static long sTicks;
            internal static string sError;

            protected override bool Run()
            {
                try { SpfRow(Actor, 0, out sMs, out sTicks); }
                catch (ResetException) { throw; }
                catch (Exception e) { sError = DescribeError(e); }
                if (sTicks < 0) sTicks = 0;
                return true;
            }
        }

        // the two rows; true = other scripts could run in between in both. A pause lets one tick or more pass, more at a high speed
        static bool SpfRows(StringBuilder line)
        {
            Sim s = null;
            foreach (Sim h in Household.ActiveHousehold.Sims) if (h.IsHuman && h.SimDescription.YoungAdultOrAbove && h.LotCurrent != null && !h.LotCurrent.IsWorldLot) { s = h; break; }
            if (s == null) throw new McpException("no grown household Sim on a lot");
            SpfJob.sTicks = -1; SpfJob.sError = null;
            s.InteractionQueue.CancelAllInteractions();
            ForceHelp.Push("searchpace", s, SpfJob.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, true));
            for (int i = 0; i < 600 && SpfJob.sTicks < 0 && SpfJob.sError == null; i++) Simulator.Sleep(5u);
            if (SpfJob.sError != null) throw new McpException("own task: " + SpfJob.sError);
            if (SpfJob.sTicks < 0) throw new McpException("the household Sim has not started the searches");
            float ms; long ticks;
            SpfRow(s, 1, out ms, out ticks);
            line.Append(sSpfCount[0] + " searches on the Sim's own task let " + SpfJob.sTicks + " ticks pass, " + sSpfCount[1] + " as the queue " + ticks + " (" + SpfJob.sMs.ToString("F0") + " and " + ms.ToString("F0") + " ms from start to end); ");
            if (ModOn("autqpace") != true && (SpfJob.sMs < 60f || ms < 60f)) throw new McpException("too little to search on this lot: " + line);
            return SpfJob.sTicks >= 5 && ticks >= 2;
        }

        static void SpfRun(Dictionary<string, object> r)
        {
            StringBuilder rows = new StringBuilder();
            bool pauses = SpfRows(rows);
            const BindingFlags bf = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            object mgr = typeof(AutonomyManager).GetField("sInstance", bf).GetValue(null);
            LinkedList<Autonomy> high = (LinkedList<Autonomy>)typeof(AutonomyManager).GetField("mAutonomyQueueHighLOD", bf).GetValue(mgr);
            LinkedList<Autonomy> low = (LinkedList<Autonomy>)typeof(AutonomyManager).GetField("mAutonomyQueueLowLOD", bf).GetValue(mgr);
            bool on = ModOn("autqpace") == true;
            Simulator.Sleep(600u);  // the queue settles after the switch
            Dictionary<Autonomy, long> since = new Dictionary<Autonomy, long>();
            List<Autonomy> gone = new List<Autonomy>();
            long looks = 0, length = 0, left = 0, waited = 0, longest = 0;
            DateAndTime t0 = SimClock.CurrentTime();
            for (int i = 0; i < 100000 && SimClock.ElapsedTime(TimeUnit.Minutes, t0) < 60f; i++)
            {
                long now = Simulator.TicksElapsed();
                looks++;
                length += high.Count + low.Count;
                gone.Clear();
                foreach (KeyValuePair<Autonomy, long> kv in since) if (!high.Contains(kv.Key) && !low.Contains(kv.Key)) gone.Add(kv.Key);
                foreach (Autonomy g in gone) { long w = now - since[g]; since.Remove(g); left++; waited += w; if (w > longest) longest = w; }
                foreach (Autonomy q in high) if (!since.ContainsKey(q)) since[q] = now;
                foreach (Autonomy q in low) if (!since.ContainsKey(q)) since[q] = now;
                Simulator.Sleep(0u);
            }
            float wait = left == 0 ? 0f : waited / (float)left;
            r["line"] = rows.ToString() + LotManager.Actors.Count + " Sims; " + left + " turns in an hour, a turn came after " + wait.ToString("F0") + " ticks on average, " + longest + " at most; "
                + (length / (float)Math.Max(1, looks)).ToString("F1") + " Sims in the queue on average";
            if (left < 20) throw new McpException("too few turns to judge: " + r["line"]);
            if (!on)
            {
                sSpfWait = wait;
                if (pauses) throw new McpException("the searches pause with the switches off: " + r["line"]);
                if (wait < 20f) throw new McpException("no queue to speak of, use a fuller town: " + r["line"]);
                r["ok"] = false;
                return;
            }
            if (sSpfWait <= 0f) throw new McpException("run it with the switch off first");
            r["ok"] = pauses && wait < sSpfWait * 0.5f;
        }

        static object ForceSearchPace(Args a)
        {
            if (a.Str("op", "read") == "run")
            {
                RequireLive();
                if (sSpf != null && !sSpf.ContainsKey("done")) throw new McpException("still running");
                Dictionary<string, object> r = sSpf = Util.Obj();
                RunAsync("searchpace_force", delegate
                {
                    try { SpfRun(r); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sSpf == null) throw new McpException("not started");
            if (!sSpf.ContainsKey("done")) throw new McpException("still running");
            if (sSpf.ContainsKey("error")) throw new McpException((string)sSpf["error"]);
            return "autqpace force (switch " + (ModOn("autqpace") == true ? "on" : "off") + "): " + sSpf["line"] + "; verdict: " + ((bool)sSpf["ok"] ? "FIXED" : "BROKEN");
        }
    }
}
