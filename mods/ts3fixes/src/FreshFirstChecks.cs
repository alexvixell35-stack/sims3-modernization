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
                else if (what == "unseen") line += ErqSeenCheck();
                else if (what == "forget") { ErqWorldLoad(); line += "kept answers dropped"; }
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

        // The old ask keeps part of its work for the rest of the tick (is the lot in view, the native table). All asks here fall in one tick, so
        // the plain old time is a lower bound of what the game pays. newTick: the lot is worked out anew each time, as for the first Sim of a lot
        // in a tick; Sims who share a lot pay less than that.
        static uint ErqTime(Sim s, bool old, bool newTick)
        {
            uint t = SrcNowUs();
            for (int i = 0; i < 2000; i++)
                if (!old) ErqOutOfView(s);
                else
                {
                    if (newTick) sUfLotTick = -1;
                    SafeUfWhyCut(s);
                }
            return SrcNowUs() - t;
        }

        // The kept "not seen". The gain is judged by the town's own asks since "forget" and the lower bound of the old time. SIMULATED: the age of the mark and when the townsperson was searched last. Real: who can be seen.
        static string ErqSeenCheck()
        {
            int asks = sErqAsks, hits = sErqKept;
            string town = "in the town so far " + asks + " asks, " + hits + " answered from memory; ";
            List<Autonomy> who = FsqTownies();
            Sim me = Sim.ActiveActor;
            if (who.Count == 0) return town + "no idle townsperson out of view; verdict: SETUP";
            if (me == null || SafeUfWhyCut(me) == 0) return town + "no selected Sim in view; verdict: SETUP";
            Autonomy a = who[0];
            Sim s = a.Actor;
            ulong id = s.ObjectId.Value, mine = me.ObjectId.Value;
            object last = sAutonomyLastTime.GetValue(a);
            long now = SimClock.CurrentTicks;
            bool held, heldAgain, askedAgain, lateSeen, seen;
            int first, second;
            try
            {
                sAutonomyLastTime.SetValue(a, SimClock.ElapsedTime(TimeUnit.Minutes) - 1f);
                sErqUnseen.Remove(id);
                int k = sErqKept;
                held = ErqHold(a); first = sErqKept - k;
                heldAgain = ErqHold(a); second = sErqKept - k - first;
                sErqUnseen[id] = now - kErqKeepTicks;
                k = sErqKept;
                askedAgain = ErqHold(a) && sErqKept == k;
                // the selected Sim is in view: with a mark of 11 ticks ago it still counts as not seen, with one of 12 ticks ago no more
                sErqUnseen[mine] = now - kErqKeepTicks + 1;
                lateSeen = !ErqOutOfView(me);
                sErqUnseen[mine] = now - kErqKeepTicks;
                seen = !ErqOutOfView(me);
            }
            finally { sAutonomyLastTime.SetValue(a, last); sErqUnseen.Remove(mine); }
            uint o1 = ErqTime(s, true, false), n1 = ErqTime(s, false, false), n2 = ErqTime(s, false, false), o2 = ErqTime(s, true, false), top = ErqTime(s, true, true);
            long saved = (hits * (long)(o1 + o2) - asks * (long)(n1 + n2)) / 4000;  // less the look into the table that every ask pays
            sErqAsks = asks;
            sErqKept = hits;
            bool right = held && heldAgain && first == 0 && second == 1 && askedAgain && seen;
            return town + "held " + held + " and again " + heldAgain + ", from memory " + first + " then " + second + ", looked at anew after " + kErqKeepTicks + " ticks " + askedAgain
                + ", a Sim in view is noticed at once " + lateSeen + ", after " + kErqKeepTicks + " ticks " + seen + ", 2000 asks within one tick (the old time is a lower bound) old/new " + o1 + "/" + n1 + " us, new/old " + n2 + "/" + o2
                + " us, old with the lot worked out each time " + top + " us, saved in the town at least " + saved + " us; verdict: "
                + (!right ? "WRONG" : hits == 0 || hits < asks / 10 ? "NO GAIN IN TOWN" : n1 >= o1 || n2 >= o2 || saved <= 0 ? "GAIN NOT SHOWN" : "FIXED");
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
                    + AqMean(c[kFsqWould + 6], c[kFsqWould + 5]) + "), moved ahead " + c[kFsqWould + 1] + ", rests asked " + c[kErqWould + 1] + ", looks at the view asked " + sErqAsks + " from memory " + sErqKept + ", errors " + (c[kFsqWould + 2] + c[kErqWould + 2]);
            }
            return FsqCheck("freshfirst", kFsqWould, what);
        }
        public static object EmptyRestCheck(string what) { return FsqCheck("emptyrest", kErqWould, what); }
    }
}
