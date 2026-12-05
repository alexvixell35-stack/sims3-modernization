using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // linewake / linewakehh (docs/935 §3, default off). A Sim in an object's line steps up as soon as the Sim before it leaves.
    //
    // [verified, decompiled SimQueue.WaitForTurn, SimQueue.WaitForExitReasonOnSim, Sim.WaitForExitReason,
    // InteractionInstance.Cleanup / RemoveFromLine] A waiter's loop is: LoopIdle(), WaitForExitReasonOnSim(sim,
    // kCheckPeriodInMinutes = 1 sim-min), then its place in line is read again; place 0 = its turn. The wait ends early only on
    // an exit reason. The user of the object leaves the line in its interaction's Cleanup (RemoveFromLine), after its exit
    // animation, so the next Sim stands up to 1 sim-minute (0.5 on average) more at every hand-off: toilet, sink, shower,
    // bath, dresser, computer, bookshelf lines and the rest of the 37 EA SimQueue users.
    // Fix: in that 1-minute wait (LineSwitch.cs's hook, no new swap) EA's own wait runs in 2-tick slices; after each slice
    // the Sim's place is read, and when it moved up (or the Sim left the line or was evicted) the wait returns false, as EA's
    // does at the end of the minute, so EA's loop reads the new place at once (route up, or its turn). Exit reasons end it
    // as before; the minute is never longer. Same line order, same object, same animations; only the hand-off is sooner.
    // Scope: NPCs with linewake, household and selected Sims with linewakehh. Off: EA's wait; with the idlegaplog census on,
    // the slices also run in compare mode (no early end) and count the ticks the fix would save.
    // Counters 6030-6035. Check: LineWakeCheck.
    public static partial class Fixes
    {
        const int kLnwWakes = 6030, kLnwWould = 6031, kLnwTicks = 6032, kLnwWouldTicks = 6033, kLnwErrors = 6034, kLnwWaits = 6035;
        const long kLnwSliceTicks = 2;

        static FieldInfo sLnwQueue, sLnwSim, sLnwEvicted;
        static bool sLnwReflected;
        static string sLnwLast = "", sLnwLastError = "";

        static bool LnwReflect()
        {
            if (sLnwReflected) return sLnwQueue != null;
            sLnwReflected = true;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            sLnwQueue = typeof(SimQueue).GetField("mQueue", inst);
            Type rec = typeof(SimQueue).GetNestedType("QueueRecord", BindingFlags.Public | BindingFlags.NonPublic);
            sLnwSim = rec != null ? rec.GetField("Sim", inst) : null;
            sLnwEvicted = rec != null ? rec.GetField("Evicted", inst) : null;
            if (sLnwSim == null || sLnwEvicted == null) sLnwQueue = null;
            if (sLnwQueue == null) AppliedLog().Add("linewake: not found: SimQueue.mQueue / QueueRecord.Sim / Evicted");
            return sLnwQueue != null;
        }

        // the Sim's place in the line, -1 when not in it, -2 when evicted
        static int LnwPlace(object queue, Sim sim)
        {
            IList l = sLnwQueue.GetValue(queue) as IList;
            if (l == null) return -1;
            for (int i = 0; i < l.Count; i++)
            {
                object r = l[i];
                if (r != null && object.ReferenceEquals(sLnwSim.GetValue(r), sim)) return (bool)sLnwEvicted.GetValue(r) ? -2 : i;
            }
            return -1;
        }

        // 0 = EA's wait, 1 = the fix, 2 = compare mode (census)
        internal static int LnwMode(bool hh, bool npcOn, bool hhOn, bool census)
        {
            if (hh ? hhOn : npcOn) return 1;
            return census ? 2 : 0;
        }

        // LineSwitch.cs's hook, last step (LswExitHook.ExitHook): true = run the wait in slices (LnwSlice / LnwMoved).
        // `queue` is the game's SimQueue.
        static bool LnwBegin(object queue, Sim sim, float minutesToWait, out int mode, out int place0, out long end)
        {
            mode = 0; place0 = -1; end = 0;
            try
            {
                if (sim == null || minutesToWait <= 0f || Simulator.CurrentTask != sim.ObjectId) return false;
                bool npcOn = ShortcutOn("linewake"), hhOn = ShortcutOn("linewakehh"), census = ShortcutOn("idlegaplog");
                if (!npcOn && !hhOn && !census) return false;
                mode = LnwMode(IsPlayerSim(sim), npcOn, hhOn, census);
                if (mode == 0 || !LnwReflect()) return false;
                place0 = LnwPlace(queue, sim);
                if (place0 <= 0) return false;  // not waiting behind anyone: EA's wait
                end = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutesToWait, TimeUnit.Minutes);
                PatchCounters()[kLnwWaits]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LnwError(e); return false; }
        }

        // the next slice in sim-minutes, 0 when the minute is over
        static float LnwSlice(long end)
        {
            long left = end - SimClock.CurrentTicks;
            if (left <= 0) return 0f;
            return SimClock.ConvertFromTicks(left < kLnwSliceTicks ? left : kLnwSliceTicks, TimeUnit.Minutes);
        }

        // after a slice: true = end the wait now (the fix). Compare mode counts once and sets seen.
        static bool LnwMoved(object queue, Sim sim, int mode, int place0, long end, ref bool seen)
        {
            if (seen) return false;
            try
            {
                int p = LnwPlace(queue, sim);
                if (p >= place0 && p >= 0) return false;
                int saved = (int)Math.Max(0L, end - SimClock.CurrentTicks);
                int[] c = PatchCounters();
                seen = true;
                if (mode == 1)
                {
                    c[kLnwWakes]++; c[kLnwTicks] += saved;
                    sLnwLast = sim.FullName + " stepped up " + saved + " ticks early (place " + place0 + " -> " + p + ")";
                    return true;  // EA's loop reads the new place now
                }
                c[kLnwWould]++; c[kLnwWouldTicks] += saved;
                return false;  // compare mode: EA's minute runs out as before
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LnwError(e); seen = true; return false; }
        }

        static void LnwError(Exception e)
        {
            int n = PatchCounters()[kLnwErrors]++;
            sLnwLastError = "linewake: error: " + e.GetType().Name + ": " + e.Message + NpWhere(e);
            if (n < 3) DiagLine(sLnwLastError);
        }

        static string LnwCounters()
        {
            int[] c = PatchCounters();
            return "linewake: line waits sliced " + c[kLnwWaits] + "; stepped up early " + c[kLnwWakes] + " (" + c[kLnwTicks] + " ticks saved"
                + (c[kLnwWakes] > 0 ? ", mean " + (c[kLnwTicks] / (float)c[kLnwWakes]).ToString("0.0") : "") + "); compare mode: would " + c[kLnwWould] + " (" + c[kLnwWouldTicks] + " ticks"
                + (c[kLnwWould] > 0 ? ", mean " + (c[kLnwWouldTicks] / (float)c[kLnwWould]).ToString("0.0") : "") + "); errors " + c[kLnwErrors]
                + (sLnwLastError.Length > 0 ? " (last: " + sLnwLastError + ")" : "") + (sLnwLast.Length > 0 ? "; last: " + sLnwLast : "");
        }

        // LineWakeCheck run: the scope rule with controls; result: the counters
        public static object LineWakeCheck(string what)
        {
            if (what == "result") return LnwCounters();
            if (what != "run") return "linewake <run|result>";
            bool on = ShortcutOn("linewakehh");
            bool fixedNow = LnwMode(true, false, true, false) == 1 && LnwMode(false, true, false, false) == 1 && LnwReflect();
            bool controls = LnwMode(true, true, false, false) == 0 && LnwMode(false, false, true, false) == 0 && LnwMode(true, false, false, true) == 2;
            return "linewake check (linewakehh " + (on ? "on" : "off") + ", linewake " + (ShortcutOn("linewake") ? "on" : "off") + "): scope rule=" + fixedNow
                + "; control: household without linewakehh, NPC without linewake, census compare mode=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, LnwReflect()) + "; " + LnwCounters();
        }
    }
}
