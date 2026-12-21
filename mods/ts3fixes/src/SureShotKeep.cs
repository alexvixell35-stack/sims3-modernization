using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // sureshotkeep (kSureShotKeep, default off; docs/963). [verified, decompiled] EA bug fix, state only; no Sim is moved.
    // CareerEventManager.SureShotEvent ([Persistable(false)]) is the career's once-a-day certain event (the career event
    // rows with SureShotEvent=1; Business's office prank result runs on it). It is set in the constructor and in
    // OnLoadFixup from Career.SureShotEvent. CancelAllActiveEvents, which Sim.NullSelectableSimManagers calls each time the
    // Sim stops being selectable (the player switches household and back, a temporary loss of control), removes the two
    // event alarms and then sets `SureShotEvent = null`. Nothing sets it again before the next load, so for the rest of
    // the session RollForEvent never schedules the sure-shot event for that career. (The daily event it also clears is
    // re-rolled next work day; only the sure-shot reference is lost.)
    // Fix: after EA's CancelAllActiveEvents the reference is put back from Career.SureShotEvent (what OnLoadFixup does). The
    // alarms stay removed, as EA intends; the next work day's RollForEvent schedules it again.
    // The hook is installed only when the package has kSureShotKeep True. CancelAllActiveEvents does not yield.
    // Counters: [6930] references restored, [6931] would (switch off), [6932] errors. Check: SureShotKeepCheck run|census|result
    // (result also writes "sureshotkeep result (switch on|off): would 6931=n, fixed 6930=n, errors 6932=n" to the log). Forced repro
    // sureshotkeep-force (agent step sureshotkeep_force).
    public static partial class Fixes
    {
        const int kSskRestored = 6930, kSskWould = 6931, kSskErrors = 6932;
        static FieldInfo sSskField;

        static string SskMissing()
        {
            sSskField = typeof(CareerEventManager).GetField("SureShotEvent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return sSskField == null ? "CareerEventManager.SureShotEvent" : "";
        }

        static void ApplySureShotKeep()
        {
            if (!Instantiator.kSureShotKeep) return;  // installed only when the package turns it on (called from ApplyTuned)
            if (SskMissing().Length != 0) { AppliedLog().Add("sureshotkeep: CareerEventManager.SureShotEvent not found, not patched"); return; }
            Patch(typeof(CareerEventManager), "CancelAllActiveEvents", Type.EmptyTypes, typeof(SskHook), "Hook", "Orig");
            TunedLog("kSureShotKeep", EpSwapCount(typeof(SskHook)) > 0, "sureshotkeep hook");
        }

        public class SskHook
        {
            public void Hook()
            {
                Orig();
                try { SskAfter((CareerEventManager)(object)this); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSskErrors]++; }
            }
            public void Orig() { }  // receives CareerEventManager.CancelAllActiveEvents's original body
        }

        static void SskAfter(CareerEventManager m)
        {
            if (sSskField == null) return;
            Career career = m.Career;
            int what = SureShotKeepCore.After(ShortcutOn("sureshotkeep"), career != null, sSskField.GetValue(m) == null, career != null && career.SureShotEvent != null);
            if (what == SureShotKeepCore.kWould) PatchCounters()[kSskWould]++;
            else if (what == SureShotKeepCore.kRestore) { sSskField.SetValue(m, career.SureShotEvent); PatchCounters()[kSskRestored]++; }
        }

        // SureShotKeepCheck run: the rule on stand-in values. census: read-only count of careers in the world whose manager
        // has lost its sure-shot reference (the broken state EA leaves until the next load).
        public static object SureShotKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string missing = SskMissing();
            string live = Instantiator.kSureShotKeep ? EpLive(typeof(SskHook), 1) : "hook not installed (package has kSureShotKeep False)";
            string counters = "sureshotkeep: restored 6930=" + c[kSskRestored] + ", would 6931=" + c[kSskWould] + ", errors 6932=" + c[kSskErrors]
                + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): "would" = a reference lost with the switch off, "fixed" = restored
                string line = "sureshotkeep result (switch " + (ShortcutOn("sureshotkeep") ? "on" : "off") + "): would " + kSskWould + "=" + c[kSskWould]
                    + ", fixed " + kSskRestored + "=" + c[kSskRestored] + ", errors " + kSskErrors + "=" + c[kSskErrors]
                    + (missing.Length != 0 ? "; MISSING " + missing : "") + (live.Length != 0 ? "; " + live : "");
                DiagLine(line);
                return line;
            }
            if (what == "census")
            {
                if (missing.Length != 0) return counters;
                int careers = 0, withSure = 0, lost = 0;
                string first = "";
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        Career career = d == null ? null : d.Occupation as Career;
                        if (career == null || career.CareerEventManager == null) continue;
                        careers++;
                        if (career.SureShotEvent == null) continue;
                        withSure++;
                        if (sSskField.GetValue(career.CareerEventManager) == null) { lost++; if (first.Length == 0) first = d.FullName; }
                    }
                }
                return "sureshotkeep census: careers " + careers + ", with a sure-shot event " + withSure + ", reference lost " + lost + (first.Length != 0 ? " (first: " + first + ")" : "") + "; " + counters;
            }
            if (what != "run") return "sureshotkeep <run|census|result>";
            bool on = ShortcutOn("sureshotkeep");
            bool ok = SureShotKeepCore.After(on, true, true, true) == SureShotKeepCore.kRestore;
            bool ctl = SureShotKeepCore.After(on, true, false, true) == SureShotKeepCore.kNone && SureShotKeepCore.After(on, true, true, false) == SureShotKeepCore.kNone
                && SureShotKeepCore.After(on, false, true, false) == SureShotKeepCore.kNone;
            return "sureshotkeep check (switch " + (on ? "on" : "off") + "): reference restored after the cancel=" + ok + "; controls ok=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, missing.Length == 0) + "; " + counters;
        }
    }
}
