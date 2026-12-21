using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // medicalstuck harness check (docs/2564, situwatch row 7). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MedicalStuckCheck run: rows of the watch decision for the medical row (queued or running emergency, or mRunning ->
        //   wait; neither for two ticks -> act; household victim -> stop) and a live count of medical emergencies that look stuck
        //   right now (in StartPanic, not running, nothing queued). result: counters 14400, 13540, 6388, 6385 (also written to the log).
        public static object MedicalStuckCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "medicalstuck: exited 13540=" + c[13540] + "; situwatch armed 6385=" + c[6385] + ", idle ticks 6387=" + c[6387] + ", errors 6388=" + c[6388];
            if (what == "result")
            {
                string line = "medicalstuck result (switch " + (ShortcutOn("medicalstuck") ? "on" : "off") + "): would 14400=" + c[14400]
                    + ", fixed 13540=" + c[13540] + ", errors 6388=" + c[6388] + " (situwatch shared), armed 6385=" + c[6385];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "medicalstuck <run|result>";
            bool on = ShortcutOn("medicalstuck");
            bool rows = SituWatchCore.Decide(false, true, false, SwMedPending(false, true), 0) == SituWatchCore.kWait
                && SituWatchCore.Decide(false, true, false, SwMedPending(true, false), 5) == SituWatchCore.kWait
                && SituWatchCore.Decide(false, true, false, SwMedPending(false, false), 0) == SituWatchCore.kIdle
                && SituWatchCore.Decide(false, true, false, SwMedPending(false, false), 1) == SituWatchCore.kAct
                && SituWatchCore.Guard(SituWatchCore.kAct, true) == SituWatchCore.kStop
                && SituWatchCore.Decide(true, true, false, 0, 1) == SituWatchCore.kStop;
            int live = 0, stuck = 0;
            foreach (Situation s in new System.Collections.Generic.List<Situation>(Situation.sAllSituations))
            {
                MedicalEmergencySituation m = s as MedicalEmergencySituation;
                if (m == null || m.SituationExited) continue;
                live++;
                if (sSwMedDef != null && m.Child != null && m.Child.GetType() == sSwMedPanic && !m.Running && m.Victim != null && m.Victim.InteractionQueue != null
                    && !m.Victim.InteractionQueue.HasInteractionOfType(sSwMedDef)) stuck++;
            }
            bool found = sSwMedPanic != null;
            string verdict = !rows || !found ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "medicalstuck check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", StartPanic found=" + found + ", MedicalEmergency def=" + (sSwMedDef != null)
                + "; live: " + live + " medical emergencies, " + stuck + " stuck-looking; verdict: " + verdict + "; " + counters;
        }
    }
}
