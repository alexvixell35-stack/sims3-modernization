using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of FriendCountOrder.cs (docs/12576): result = the counters.
    public static partial class Fixes
    {
        public static object FriendcountorderCheck(string what)
        {
            if (what == "time") { string l; try { l = FcoTime(); } catch (Exception ex) { l = "friendcountorder time failed: " + ex.GetType().Name + " " + ex.Message; } DiagLine(l); return l; }
            if (what != "result") return "friendcountorder <result|time>";
            int[] c = PatchCounters();
            string line = "friendcountorder result (switch " + (ShortcutOn("friendcountorder") ? "on" : "off") + "): would " + kFcoSlot + "=" + c[kFcoSlot] + ", fixed " + (kFcoSlot + 1) + "=" + c[kFcoSlot + 1] + ", errors " + (kFcoSlot + 2) + "=" + c[kFcoSlot + 2]
                + ", compared " + c[kFcoSlot + 3] + ", differed " + c[kFcoSlot + 4] + ", look-ups left out " + c[kFcoSlot + 5] + (sFcoOff ? ", STOPPED" : "");
            DiagLine(line);
            return line;
        }
        // 15 turns, the game's count and the hook one after the other for every Sim in town; the middle value of each. Every number must be the same.
        static string FcoTime()
        {
            CASAGSAvailabilityFlags humans = CASAGSAvailabilityFlags.HumanAgeMask;
            List<Sim> all = new List<Sim>();
            foreach (Sim s in LotManager.Actors) if (s != null && s.SimDescription != null) all.Add(s);
            List<float> ea = new List<float>(), us = new List<float>();
            int differ = 0, friends = 0;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int k = 0; k < 15; k++)
            {
                int a = 0, b = 0;
                for (int arm = 0; arm < 2; arm++)
                {
                    bool game = (arm + k) % 2 == 0;  // each goes first in every other turn
                    w.Restart();
                    if (game) foreach (Sim s in all) a += FcoHook.CountOrig(s, humans);
                    else foreach (Sim s in all) b += FcoHook.CountHook(s, humans);
                    (game ? ea : us).Add(w.GetElapsedTimeFloat() / all.Count);
                }
                if (a != b) differ++;
                friends = a;
            }
            w.Stop(); w.Dispose();
            ea.Sort(); us.Sort();
            return "friendcountorder time (switch " + (ShortcutOn("friendcountorder") ? "on" : "off") + "): " + all.Count + " Sims, " + friends + " friends, 15 turns, differ " + differ + "; us a count: game " + ea[7].ToString("F1") + ", hook " + us[7].ToString("F1")
                + "; verdict: " + (differ > 0 || friends == 0 ? "WRONG" : us[7] * 1.5f < ea[7] ? "FASTER" : "NOT WORTH IT");
        }
    }
}
