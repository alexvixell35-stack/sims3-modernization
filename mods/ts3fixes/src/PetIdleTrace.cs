using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petidletrace (docs/891 §7, diagnostic, default off). One line per standing idle a pet picks, to tie the Sim-shaped stretch to
    // its idle: Sim.ChooseStandingIdle (the standing machine's event handler: IdleManager picks a name and its ProductVersion from
    // the idle tuning and writes both to the machine) is wrapped, and after EA's body the trace reads IdleManager.LastIdle, the
    // machine's AnimationName / ProductVersion / highLOD and the pet's posture and interaction. "BAD" marks the state petidlerearm
    // looks for (default name, or a version other than EP5). Lines carry real time (UTC) and Sim time, to match a screen recording.
    // Per (species/age, idle, version) counts are kept for PetIdleCheck("picks"), at most 2000 keys.
    // The swap sits inside the deep LoopIdle -> posture Idle -> SACS event chain (64-frame limit, issue #92), so it is installed
    // only when kPetIdleTrace is True at load; the petidletrace switch then turns the lines off and on. Read-only: nothing written.
    public static partial class Fixes
    {
        static bool sPtSwapped;
        static int sPtPicks, sPtBad, sPtLines;
        static readonly LineCapCore sPtCap = new LineCapCore(120, 60000, 20000);
        static readonly Dictionary<string, int> sPtCounts = new Dictionary<string, int>();
        static uint sPtYes, sPtNo;

        static void ApplyPetIdleTrace()
        {
            if (!Instantiator.kPetIdleTrace) return;
            sPtSwapped = Patch(typeof(Sim), "ChooseStandingIdle", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(PtHook), "ChooseHook", "ChooseOrig");
            if (!sPtSwapped) AppliedLog().Add("petidletrace: not found: Sim.ChooseStandingIdle");
        }

        public class PtHook
        {
            public void ChooseHook(StateMachineClient smc, IEvent evt)
            {
                ChooseOrig(smc, evt);
                PtAfter((Sim)(object)this, smc);
            }
            public void ChooseOrig(StateMachineClient smc, IEvent evt) { }  // receives Sim.ChooseStandingIdle's original body
        }

        // "t=hh:mm:ss.fffZ sim=<day> <hours>": real time for a recording, Sim time for the game's own logs
        static string PiStamp()
        {
            return "t=" + DateTime.UtcNow.ToString("HH:mm:ss.fff") + "Z sim=" + SimClock.CurrentDayOfWeek + " " + SimClock.Hours24.ToString("0.000");
        }

        static string PiContext(Sim s)
        {
            return "posture=" + (s.Posture == null ? "-" : s.Posture.GetType().Name) + " int=" + (s.CurrentInteraction == null ? "-" : s.CurrentInteraction.GetType().Name);
        }

        static void PtAfter(Sim s, StateMachineClient smc)
        {
            try
            {
                if (s == null || !s.IsPet || smc == null || !ShortcutOn("petidletrace")) return;
                if (sPiDefault == 0) { sPiDefault = ResourceUtils.HashString32("a_idle_neutral_loop_1"); sPiEp5 = ResourceUtils.HashString32("EP5"); }
                if (sPtYes == 0) { sPtYes = ResourceUtils.HashString32("yes"); sPtNo = ResourceUtils.HashString32("no"); }
                uint name = smc.GetParameter("AnimationName"), pv = smc.GetParameter("ProductVersion"), lod = smc.GetParameter("highLOD");
                string idle = s.IdleManager != null ? s.IdleManager.LastIdle : null;
                bool bad = name == sPiDefault || (pv != sPiEp5 && pv != (uint)ProductVersion.EP5);
                sPtPicks++;
                if (bad) sPtBad++;
                string key = s.SimDescription.Species + "/" + s.SimDescription.Age + " " + (idle ?? name.ToString("X8")) + " pv=" + pv;
                int n;
                if (sPtCounts.TryGetValue(key, out n)) sPtCounts[key] = n + 1; else if (sPtCounts.Count < 2000) sPtCounts[key] = 1;
                if (!sPtCap.Take(System.Environment.TickCount)) return;
                sPtLines++;
                DiagLine("petidle pick: " + PiStamp() + " " + s.FullName + " " + key + " hash=" + name.ToString("X8")
                    + (idle != null && ResourceUtils.HashString32(idle) != name ? " (LastIdle differs)" : "")
                    + " lod=" + (lod == sPtYes ? "high" : lod == sPtNo ? "low" : lod.ToString("X8"))
                    + " jazz=" + (s.IdleManager != null && s.IdleManager.LastCustomJazzGraph != null ? s.IdleManager.LastCustomJazzGraph : "-")
                    + " " + PiContext(s) + (bad ? " BAD" : ""));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PiError(e); }
        }

        // PetIdleCheck("picks"): the trace's state and its most frequent (species/age, idle, version) picks, BAD ones first
        static string PtPicks()
        {
            List<KeyValuePair<string, int>> all = new List<KeyValuePair<string, int>>(sPtCounts);
            all.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b)
            {
                bool ab = PtBadKey(a.Key), bb = PtBadKey(b.Key);
                return ab != bb ? (ab ? -1 : 1) : b.Value.CompareTo(a.Value);
            });
            string r = "trace " + (sPtSwapped ? "installed" : "not installed (kPetIdleTrace False at load)") + ", switch " + ShortcutOn("petidletrace")
                + ", picks " + sPtPicks + ", bad " + sPtBad + ", lines " + sPtLines + ", keys " + sPtCounts.Count + ":";
            for (int i = 0; i < all.Count && i < 60; i++) r += " " + all[i].Key + " x" + all[i].Value + ";";
            return r;
        }

        static bool PtBadKey(string key)
        {
            int i = key.LastIndexOf(" pv=");
            uint pv;
            return key.Contains(" a_idle_neutral_loop_1 ") || (i >= 0 && uint.TryParse(key.Substring(i + 4), out pv) && pv != (uint)ProductVersion.EP5 && pv != sPiEp5);
        }
    }
}
