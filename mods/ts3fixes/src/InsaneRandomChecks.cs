using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // insanepick / insanelocallot / insanefallback harness check (docs/3203). Must run on the sim thread (reflect_call does).
    //   run       pure rows: InLotRule and InLocate.
    //   prep      cancels the queues of the household's instantiated Sims (test save only), so one can meet EA's entry
    //             conditions (empty queue, no conversation, no debuff) at the next step.
    //   pick      Autonomy.TestInsaneAutonomy(None, addToQueue false) x20, timed, for a Sim with an empty queue and no conversation
    //             (the one of the last call first, then the household). It is set up before each call: negative moodlets off, and
    //             EA's own mForceRunLocalAutonomy stands in for "on screen". A Sim for whom no random action passes in 20 calls
    //             is no test: up to eight Sims are asked (NOPASS when none works). Every queue busy: the household's are cancelled
    //             and the answer is NOSIM; poll again.  Line "insanepick check (switch off|on): Sim <name>, calls 20, us <t>, passed
    //             <k>; rewrite +a, would +b, errors +e; verdict: BROKEN|FIXED|NOSIM|NOPASS|UNEXPECTED".
    //   lot       InPickLot for the active Sim with the world lot as its current lot. Line "insanelocallot check (switch ..):
    //             lot <name|none>; replaced +a, would +b; verdict: ..".
    //   fallback  InFallback on the active Sim's lot (addToQueue false), then EA's ClearScoring. Line "insanefallback check
    //             (switch ..): searches +a, found +b, would +c, errors +e; verdict: ..".
    //   result    one line "insanerandom result (switches a, b, c): passes 32832=, would 32833=, errors 32834=, tries 32835=, null lot
    //             32836=, lot replaced 32837=, lot would 32838=, fallback 32839=, found 32840=, fallback would 32841=, fallback errors 32842="
    public static partial class Fixes
    {
        static Sim sInCheckSim;  // the off arm's Sim, asked again in the on arm

        // TestInsaneAutonomy x20 on one Sim, addToQueue false. A Sim that does not meet EA's entry conditions is set up before each call: EA's
        // own search by commodity (the fallback) switches the force flag off, so one set-up for all 20 left 19 calls without a pass (12-22).
        // passed = the random pass alone (a find of the fallback is not counted).
        static bool InTwenty(Sim s, InTestFn test, out int passed)
        {
            int[] c = PatchCounters();
            passed = 0;
            object force = sInForce.GetValue(s.Autonomy);
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    if (!InPre(s.Autonomy))
                    {
                        s.BuffManager.RemoveNegativeBuffs(true);
                        sInForce.SetValue(s.Autonomy, true);
                        if (!InPre(s.Autonomy)) return false;
                    }
                    int found = c[kIfFound];
                    if (test(CommodityKind.None, false) && c[kIfFound] == found) passed++;
                }
                return true;
            }
            finally { sInForce.SetValue(s.Autonomy, force); }
        }

        static bool InCheckable(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.Autonomy != null && s.LotCurrent != null && s.Inventory != null && s.Conversation == null
                && s.InteractionQueue != null && s.InteractionQueue.IsInteractionQueueEmpty();
        }

        public static object InsaneRandomCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = "(switches " + (ShortcutOn("insanepick") ? "on" : "off") + ", " + (ShortcutOn("insanelocallot") ? "on" : "off") + ", " + (ShortcutOn("insanefallback") ? "on" : "off") + ")";
            string counts = "passes 32832=" + c[kInPass] + ", would 32833=" + c[kInWould] + ", errors 32834=" + c[kInErrors] + ", tries 32835=" + c[kInTries]
                + ", null lot 32836=" + c[kInNullLot] + ", lot replaced 32837=" + c[kIlReplaced] + ", lot would 32838=" + c[kIlWould]
                + ", fallback 32839=" + c[kIfRuns] + ", found 32840=" + c[kIfFound] + ", fallback would 32841=" + c[kIfWould] + ", fallback errors 32842=" + c[kIfErrors];
            string line;
            if (what == "result") { line = "insanerandom result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                int off0, off1, off2;
                bool rows = InLotRule(false, true, true) == 1 && InLotRule(true, true, true) == 0 && InLotRule(false, false, true) == 0 && InLotRule(false, true, false) == 0
                    && InLocate(new int[] { 2, 0, 3 }, 0, out off0) == 0 && off0 == 0 && InLocate(new int[] { 2, 0, 3 }, 2, out off1) == 2 && off1 == 0
                    && InLocate(new int[] { 2, 0, 3 }, 5, out off2) == -1;
                return "insanerandom check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (sInOverride == null) return "insanerandom check: not installed (all three switches off at load)";
            Sim active = Sim.ActiveActor;
            if (what == "prep")
            {
                int n = 0;
                if (active != null && active.Household != null)
                    foreach (Sim s in active.Household.Sims) if (s != null && s.InteractionQueue != null) { s.InteractionQueue.CancelAllInteractions(); n++; }
                return "insanerandom prep: queues cancelled " + n;
            }
            if (what == "pick")
            {
                bool on = ShortcutOn("insanepick");
                List<Sim> pool = new List<Sim>();
                if (sInCheckSim != null) pool.Add(sInCheckSim);
                if (active != null && active.Household != null) pool.AddRange(active.Household.Sims);
                pool.AddRange(Sims3.Gameplay.Queries.GetObjects<Sim>());
                MethodInfo m = typeof(AutonomyT).GetMethod("TestInsaneAutonomy", kInAll, null, new Type[] { typeof(CommodityKind), typeof(bool) }, null);
                MethodInfo clear = typeof(AutonomyT).GetMethod("ClearScoring", kInAll, null, Type.EmptyTypes, null);
                int asked = 0;
                line = null;
                foreach (Sim s in pool)
                {
                    if (!InCheckable(s)) continue;
                    InTestFn test = (InTestFn)Bind(typeof(InTestFn), s.Autonomy, m);  // our own hook sits on it: MethodInfo.Invoke throws TargetException
                    int p0 = c[kInPass], w0 = c[kInWould], e0 = c[kInErrors], passed;
                    StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                    t.Restart();
                    bool full = InTwenty(s, test, out passed);
                    t.Stop();
                    if (clear != null) clear.Invoke(s.Autonomy, null);
                    if (!full) continue;
                    int p = c[kInPass] - p0, w = c[kInWould] - w0, e = c[kInErrors] - e0;
                    // a random action has to pass at least once in both arms: a lot where nothing can be done says nothing about the pick
                    string v = e > 0 ? "UNEXPECTED" : passed == 0 ? "NOPASS" : !on && w == 20 && p == 0 ? "BROKEN" : on && p == 20 && w == 0 ? "FIXED" : "UNEXPECTED";
                    line = "insanepick check (switch " + (on ? "on" : "off") + "): Sim " + s.FullName + ", calls 20, us " + t.GetElapsedTimeFloat().ToString("F0") + ", passed " + passed
                        + "; rewrite +" + p + ", would +" + w + ", errors +" + e + "; verdict: " + v;
                    if (v != "NOPASS") { sInCheckSim = s; break; }
                    if (++asked == 8) break;
                }
                if (line == null)
                {
                    if (active != null && active.Household != null)
                        foreach (Sim s in active.Household.Sims) if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                    line = "insanepick check (switch " + (on ? "on" : "off") + "): no Sim meets the entry conditions; verdict: NOSIM";
                }
                DiagLine(line);
                return line;
            }
            if (active == null || active.Autonomy == null) return "insanerandom check: no active Sim";
            if (what == "lot")
            {
                bool on = ShortcutOn("insanelocallot");
                int r0 = c[kIlReplaced], w0 = c[kIlWould];
                Lot got = InPickLot(active.Autonomy, LotManager.GetWorldLot());
                int r = c[kIlReplaced] - r0, w = c[kIlWould] - w0;
                string v = !on && w == 1 && r == 0 && got != null && got.IsWorldLot ? "BROKEN" : on && r == 1 && w == 0 && (got == null || !got.IsWorldLot) ? "FIXED" : "UNEXPECTED";
                line = "insanelocallot check (switch " + (on ? "on" : "off") + "): lot " + (got == null ? "none" : got.IsWorldLot ? "world" : "local") + "; replaced +" + r + ", would +" + w + "; verdict: " + v;
                DiagLine(line);
                return line;
            }
            if (what == "fallback")
            {
                bool on = ShortcutOn("insanefallback");
                int s0 = c[kIfRuns], f0 = c[kIfFound], w0 = c[kIfWould], e0 = c[kIfErrors];
                bool got = InFallback(active.Autonomy, active.LotCurrent, false);
                MethodInfo clear = typeof(AutonomyT).GetMethod("ClearScoring", kInAll, null, Type.EmptyTypes, null);
                if (clear != null) clear.Invoke(active.Autonomy, null);
                int s = c[kIfRuns] - s0, f = c[kIfFound] - f0, w = c[kIfWould] - w0, e = c[kIfErrors] - e0;
                string v = e > 0 ? "UNEXPECTED" : !on && w == 1 && s == 0 ? "BROKEN" : on && s == 1 && w == 0 ? "FIXED" : "UNEXPECTED";
                line = "insanefallback check (switch " + (on ? "on" : "off") + "): result " + got + "; searches +" + s + ", found +" + f + ", would +" + w + ", errors +" + e + "; verdict: " + v;
                DiagLine(line);
                return line;
            }
            return "insanerandom <run|prep|pick|lot|fallback|result>";
        }
    }
}
