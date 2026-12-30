using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // FS-14 of docs/340 §6.3 (2026-12-04, farsimnraas, default off): NRaas StoryProgression precedence, decisions docs/355 §8.6.
    // Rule (docs/324 §4 decision 4, docs/345 §5.3 and §14, docs/347 §3.1): our model wins and the Sim wakes first. A story
    // action never waits and never owns a row; its body then runs on a live EA-owned Sim (stage 2a keeps the object).
    // Already covered by FS-7 / FS-8 / FS-9, no new hook: interaction pushes (SP's ManagerSituation push helpers end in EA's
    // queue, OnAddedToQueue = eaPush), alarms of the Sim or its description (ageing, go-to-work: Hook A), career level changes,
    // ManagerSim.Instantiate / PushVisit (the parked Sim has its body, so they build nothing), a destroy (T24: the park loop's
    // finally, FsGonePoll). Additive writers (relationships, skills, funds, JobPerformanceScenario): no hook (docs/347 §3.3).
    // Added: EA entry points that EA's and NRaas's story progression both reach, never an NRaas method. Household.Add (move-in,
    // marriage, adoption: DoorGen's swap), Household.Remove(SimDescription,bool) (move-out, split, death: doorlockowner's swap),
    // CareerManager.AcquireOccupation (job join: sppensionprompt's swap), Career.LeaveJob (quit, fired, retire: leavejobdispose's
    // swap), AgeUp.Execute (every age-up of a Sim with a body: EA's alarm path, cakes, story mods; the one new swap). Each calls
    // FsnTouch before EA's body: a held or parked Sim leaves the park (FS-7's restore, T15 eaPush, outside the budget).
    // farsimnraas off: no wake, the touch is counted. NRaas StoryProgression loaded (by name) with farsimnraas off: the machine
    // stands down at its start (docs/345 §14 compat rule; logged once, not farsimStoodDown).
    // ownerConflict: a touch that finds the Sim still parked after the wake. It adds to the machine's COwnerConflict
    // (FarSimOwn.cs), so the next audit stands the machine down.
    // Counters [4909-4919]: StoryProgression loaded (gauge) / its manager types found (0-3) / wakes before a household add /
    // remove / job join / job leave / age-up / touches with farsimnraas off (read) / must be 0: ownerConflict, errors /
    // compat stand-downs (read).
    public static partial class Fixes
    {
        const int kFsn = 4909, kFsnLogCap = 20;
        static int sFsnSp = -2, sFsnLines, sFsnWoke, sFsnConflict;  // sFsnSp -2: not looked up yet
        static readonly FsnPark sFsnPark = new FsnPark();

        static void ApplyFarSimNraas()
        {
            Patch(typeof(AgeUp), "Execute", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(VoidEventHandler) }, typeof(FsnAgeHook), "ExecHook", "ExecOrig");
        }

        // Looked up at the first machine start: by then every script assembly is loaded.
        static int FsnSp()
        {
            if (sFsnSp != -2) return sFsnSp;
            try { sFsnSp = FarSimNraasCore.Detect(AppDomain.CurrentDomain.GetAssemblies()); }
            catch (Exception) { sFsnSp = -1; PatchCounters()[kFsn + 9]++; }
            int[] c = PatchCounters();
            c[kFsn] = sFsnSp >= 0 ? 1 : 0;
            c[kFsn + 1] = Math.Max(0, sFsnSp);
            if (sFsnSp >= 0) DiagLine("farsimnraas: NRaas StoryProgression loaded, manager types found " + sFsnSp + " of " + FarSimNraasCore.Types.Length
                + (sFsnSp < FarSimNraasCore.Types.Length ? " (names changed; the EA entry points still wake)" : ""));
            return sFsnSp;
        }

        // FarSimShadow.FsStart, after FS-6's clamp; the same moment FarSimOwn takes its ownerConflict baseline.
        static void FsnStart()
        {
            sFsnConflict = 0;
            if (!FarSimNraasCore.CompatStandDown(FsnSp(), ShortcutOn("farsimnraas"))) return;
            sFs.StoodDown = true;  // nothing is far yet; no go-far until the next world load (docs/345 §14)
            PatchCounters()[kFsn + 10]++;
            sFs.M.DownReason = "nraas";
            FsStoodLine("nraas", Sims3.Gameplay.Utilities.SimClock.CurrentTicks);
            DiagLine("farsimnraas: NRaas StoryProgression is loaded and farsimnraas is off: the far machine stands down (docs/345 §14)");
        }

        sealed class FsnPark : FarSimNraasCore.IPark
        {
            public bool Asleep(object sim) { return FhsAsleep(sim as Sim); }
            public void Wake(object sim, int kind) { FhsWake((Sim)sim, kFsn + 2 + kind); }
        }

        // Before EA's body of a story entry point.
        static void FsnTouch(SimDescription d, int kind)
        {
            if (!FhsAny()) return;
            try
            {
                Ft4Wake(d, FarSimT4Core.KStory);  // FS-16: a placeholder is rebuilt first (FarSimT4.cs)
                Sim s = d == null ? null : d.CreatedSim;
                int a = FarSimNraasCore.Touch(sFsnPark, s, kind, ShortcutOn("farsimnraas"));
                if (a == FarSimNraasCore.ANone) return;
                int[] c = PatchCounters();
                if (a == FarSimNraasCore.AOff) c[kFsn + 7]++;
                else if (a == FarSimNraasCore.AConflict) { c[kFsn + 8]++; sFsnConflict++; if (sFs != null && d != null) FsHit(FarSimModel.COwnerConflict, d.SimDescriptionId, FarSimModel.XNone, "nraasTouch", "stillParkedAfterWake"); }
                if (sFsnLines++ < kFsnLogCap || a == FarSimNraasCore.AConflict)
                {
                    string l = "farsimnraas: " + FarSimNraasCore.kKindName[kind] + " on " + s.FullName + (a == FarSimNraasCore.AWake ? ": leaves the park first"
                        : a == FarSimNraasCore.AOff ? ": still parked (farsimnraas off, no wake)" : ": still parked after the wake (ownerConflict)");
                    ShortcutLog(l);
                    if (a == FarSimNraasCore.AWake && sFsnWoke++ < kFsnLogCap) DiagLine(l + " (farsimnraas n=" + sFsnWoke + ")");
                }
            }
            catch (Exception) { PatchCounters()[kFsn + 9]++; }
        }

        public class FsnAgeHook
        {
            public static void ExecHook(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion)
            {
                FsnTouch(simDescription, FarSimNraasCore.KAge);
                ExecOrig(simDescription, triggeredByCake, allowNpcToAgeViaInteraction, callbackOnCompletion);
            }
            public static void ExecOrig(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion) { }  // receives AgeUp.Execute
        }
    }
}
