using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of envlistreuse (EnvListExact.cs, docs/12589). force: the room check of up to 12 Sims who are indoors, EA's way and with the kept list in small
    // alternating turns: microseconds and bytes a check, and the objects of both lists. result = the counters of normal play since the switch was set.
    public static partial class Fixes
    {
        static int[] sElrFrom = new int[6];
        public static object EnvlistreuseCheck(string what)
        {
            string line;
            try { line = what == "result" ? ElrResult() : what == "force" ? ElrForce() : "envlistreuse <force|result>"; }
            catch (Exception ex) { line = "envlistreuse " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        static string ElrResult()
        {
            int[] c = PatchCounters(); int s = kElrSlot, reused = c[s + 1] - sElrFrom[1], listed = c[s + 2] - sElrFrom[2];
            return "envlistreuse result (switch " + (ShortcutOn("envlistreuse") ? "on" : "off") + "): would " + s + "=" + (c[s] - sElrFrom[0]) + ", reused " + (s + 1) + "=" + reused + ", errors " + (s + 5) + "=" + c[s + 5]
                + ", listed " + listed + ", percent " + (reused + listed == 0 ? 0 : 100 * reused / (reused + listed)) + ", verified " + c[s + 3] + ", differed " + c[s + 4] + ", off " + sExOff + ", foreign " + c[cEx + 12] + ", worker busy " + c[cExWorker];
        }
        delegate void ElrDo();
        static string ElrForce()
        {
            bool on = ShortcutOn("envlistreuse");
            string head = "envlistreuse force (switch " + (on ? "on" : "off") + "): ";
            MethodInfo m = typeof(SimUpdate).GetMethod("CalculateSimEnvironmentScore", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            int sims = 0, items = 0, differ = 0, served = 0;
            List<float> us = new List<float>(); List<long> bytes = new List<long>();
            int[] c = PatchCounters();
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (sims >= 12) break;
                if (s == null || s.HasBeenDestroyed || s.IsOutside || s.LotCurrent == null || s.LotCurrent.GetType() != typeof(Lot) || s.RabbitHoleEnvironmentScore != float.MinValue) continue;
                SimUpdate u = new SimUpdate(s);
                ElrDo check = (ElrDo)Bind(typeof(ElrDo), u, m);
                List<GameObject> live = s.LotCurrent.GetObjectsInRoom<GameObject>(s.RoomId);
                if (live.Count < 5) continue;
                sims++; items += live.Count;
                check();
                object[] kept = sEl.GetExact(s.LotCurrent, s.RoomId, 0, Simulator.TicksElapsed(), 1UL);
                if (on && (kept == null || !ListMemo.SameSet(kept, live))) differ++;
                int before = c[kElrSlot + 1];
                for (int k = 0; k < 5; k++)
                {
                    long b = GC.GetTotalMemory(false);
                    w.Restart();
                    for (int i = 0; i < 20; i++) check();
                    us.Add(w.GetElapsedTimeFloat() / 20f);
                    b = GC.GetTotalMemory(false) - b;
                    if (b >= 0) bytes.Add(b / 20);
                }
                served += c[kElrSlot + 1] - before;
            }
            w.Stop(); w.Dispose();
            us.Sort(); bytes.Sort();
            for (int i = 0; i < 6; i++) sElrFrom[i] = c[kElrSlot + i];
            return head + "Sims " + sims + ", objects a room " + (sims == 0 ? 0 : items / sims) + ", lists differ " + differ + ", served " + served + " of " + sims * 100 + "; a check: us " + (us.Count == 0 ? "-" : us[us.Count / 2].ToString("F0"))
                + ", bytes " + (bytes.Count == 0 ? -1 : bytes[bytes.Count / 2]) + "; verdict: " + (sims < 3 ? "NO STAGE" : differ > 0 ? "WRONG" : on && served > sims * 50 ? "FIXED" : !on && served == 0 ? "BROKEN" : "WRONG");
        }
    }
}
