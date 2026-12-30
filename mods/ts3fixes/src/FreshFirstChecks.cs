using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of FreshFirst.cs (docs/12617). Real: the town's AutonomyManager, its two lists and its own "who is next".
    // SIMULATED: which Sims wait and when they were searched last. Lists, times and marks are put back in the same step. Nothing is saved.
    public static partial class Fixes
    {
        delegate LinkedList<Autonomy> FsqNextFn();

        static string FsqCounts(int w)
        {
            int[] c = PatchCounters();
            return "would " + w + "=" + (c[w] > 0 ? 1 : 0) + ", done " + (w + 1) + "=" + (c[w + 1] > 0 ? 1 : 0) + ", errors " + (w + 2) + "=" + c[w + 2];
        }

        static List<Autonomy> FsqTownies()
        {
            List<Autonomy> l = new List<Autonomy>();
            foreach (Sim s in LotManager.Actors)
            {
                if (l.Count == 3) break;
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.Autonomy == null || IsPlayerSim(s) || s.Autonomy.IsRunningLocalAutonomy) continue;
                if (SafeUfWhyCut(s) != 0 || UnseenParkHook.ParkExempt(s.Autonomy, s) || s.Autonomy.TimeSinceInteractionQueueBecameEmpty < 3f) continue;
                l.Add(s.Autonomy);
            }
            return l;
        }

        static object FsqCheck(string sw, int w, string what)
        {
            bool on = ShortcutOn(sw);
            string line = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += FsqCounts(w);
                else
                {
                    const BindingFlags f = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
                    object mgr = typeof(AutonomyManager).GetField("sInstance", f).GetValue(null);
                    List<Autonomy> who = FsqTownies();
                    if (mgr == null || who.Count < 3 || !sAqHooked) line += "no manager, hook or three idle townspeople (" + who.Count + "); verdict: SETUP";
                    else line += FsqForce(mgr, who, sw == "emptyrest", w, c);
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string FsqForce(object mgr, List<Autonomy> who, bool rest, int w, int[] c)
        {
            LinkedList<Autonomy> high = (LinkedList<Autonomy>)sAqHigh.GetValue(mgr), low = (LinkedList<Autonomy>)sAqLow.GetValue(mgr);
            List<Autonomy> high0 = new List<Autonomy>(high), low0 = new List<Autonomy>(low);
            Dictionary<ulong, long> stamp0 = new Dictionary<ulong, long>(sAqStamp);
            Dictionary<ulong, bool> rep0 = new Dictionary<ulong, bool>(sFsqRepeat);
            int hh0 = sAqHhStamped, run0 = sAqRun, ffRun0 = sFsqRun;
            object[] last = new object[3];
            bool[] inQ = new bool[3];
            for (int i = 0; i < 3; i++) { last[i] = sAutonomyLastTime.GetValue(who[i]); inQ[i] = who[i].InAutonomyManagerQueue; }
            try
            {
                float now = SimClock.ElapsedTime(TimeUnit.Minutes);
                // 0 and 1 were searched a minute ago and got nothing, 2 has finished something since its last search
                sAutonomyLastTime.SetValue(who[0], now - 1f);
                sAutonomyLastTime.SetValue(who[1], now - 1f);
                sAutonomyLastTime.SetValue(who[2], now - who[2].TimeSinceInteractionQueueBecameEmpty - 10f);
                high.Clear(); low.Clear(); sAqStamp.Clear(); sFsqRepeat.Clear(); sAqHhStamped = 0; sAqRun = 0; sFsqRun = 0;
                c[w] = c[w + 1] = 0;
                if (rest)
                {
                    AutonomyManager.Add(who[0]);
                    AutonomyManager.Add(who[2]);
                    bool again = low.Contains(who[0]), other = low.Contains(who[2]);
                    return "the one who just found nothing is queued again at once " + again + ", the one who finished something is queued " + other
                        + "; verdict: " + (!other ? "WRONG" : again ? "BROKEN" : "FIXED");
                }
                FsqNextFn next = (FsqNextFn)Bind(typeof(FsqNextFn), mgr, typeof(AutonomyManager).GetMethod("GetNextAutonomyQueue", BindingFlags.Instance | BindingFlags.NonPublic));
                low.AddLast(who[0]); low.AddLast(who[1]); low.AddLast(who[2]);
                LinkedList<Autonomy> l = next();
                bool fresh = l == low && l.First.Value == who[2], kept = low.Count == 3;
                // after the longest run it is a repeat's turn
                high.Clear(); low.Clear(); sAqStamp.Clear(); sFsqRepeat.Clear();
                low.AddLast(who[2]); low.AddLast(who[0]);
                sFsqRun = AutQueueCore.kFreshRun;
                l = next();
                bool turn = l == low && l.First.Value == who[0];
                return "the one who finished something is next " + fresh + ", one who found nothing gets a turn after a long run " + turn + ", all still queued " + kept
                    + "; verdict: " + (!kept || fresh != turn ? "WRONG" : fresh ? "FIXED" : "BROKEN");
            }
            finally
            {
                for (int i = 0; i < 3; i++) { sAutonomyLastTime.SetValue(who[i], last[i]); who[i].InAutonomyManagerQueue = inQ[i]; }
                high.Clear(); low.Clear(); sAqStamp.Clear(); sFsqRepeat.Clear();
                foreach (Autonomy a in high0) high.AddLast(a);
                foreach (Autonomy a in low0) low.AddLast(a);
                foreach (KeyValuePair<ulong, long> k in stamp0) sAqStamp[k.Key] = k.Value;
                foreach (KeyValuePair<ulong, bool> k in rep0) sFsqRepeat[k.Key] = k.Value;
                sAqHhStamped = hh0; sAqRun = run0; sFsqRun = ffRun0;
            }
        }

        public static object FreshFirstCheck(string what)
        {
            if (what == "waits")
            {
                int[] c = PatchCounters();
                return "freshfirst waits: picks with something new " + c[kFsqWould + 3] + " (mean " + AqMean(c[kFsqWould + 4], c[kFsqWould + 3]) + "), repeats " + c[kFsqWould + 5] + " (mean "
                    + AqMean(c[kFsqWould + 6], c[kFsqWould + 5]) + "), moved ahead " + c[kFsqWould + 1] + ", rests asked " + c[kErqWould + 1] + ", errors " + (c[kFsqWould + 2] + c[kErqWould + 2]);
            }
            return FsqCheck("freshfirst", kFsqWould, what);
        }
        public static object EmptyRestCheck(string what) { return FsqCheck("emptyrest", kErqWould, what); }
    }
}
