using System;
using System.Collections;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // farsimoneinst (FS-5 of docs/340 §6.3, 2026-12-04, default off): the one-instance guard of docs/324 §5.5, line 1 of the
    // go-live contract (docs/355 §4). Rule and table: FarInstCore.cs. [verified, decompiled] Every SimDescription build ends in
    // SimDescription.Instantiate(Vector3, ResourceKey, bool, bool): the other Instantiate overloads, InstantiateOffScreen and
    // Sim.Placeholder.Rematerialize call it, and so do NRaas's instantiation helpers [verified, docs/324 §4]. Its body returns
    // CreatedSim when set, then may sleep in AgingState.PreInstantiateSim for a deferred age-up before it creates the Sim; a
    // second call in that window waits on the same builder and throws when the first nulls it (#553: EA's
    // NullReferenceException, docs/512; ageupdupinst answers that one exception after the fact) [verified, decompiled
    // 12-04]: two EA calls never build two Sims. A caller that clears SimBuilderTaskDeferred and builds without the wait
    // does (EA has no CreatedSim recheck after the sleep); it is seen here only through Instantiate. On: the hook marks a build in progress per SimDescriptionId; a second call from another task
    // waits for the first and gets its Sim, never a second build; a failed build drops the mark, logs, and the next caller
    // builds. FarSimBuild is the far queue's build call (FS-11): never beside a build in progress (a deferred age-up's own
    // instantiate goes first, the queue's op becomes a no-op promotion) and never for a household Sim.
    // Household, selected and unknown-scope descriptions (IsPlayerDesc): EA's path at the choke point, refused by the queue;
    // [Experimental] HouseholdToo is not read. Off: EA's path; only the table is kept, so the off arm counts the case.
    // Not covered: Sim objects built without SimDescription.Instantiate (docs/612 §1 census); the dispose side is
    // simdisposelink (docs/612 §3). Leaks: one row per build in progress, dropped by its builder's finally, at a capped wait
    // and on world quit; [5157] is the row count.
    // Counters [5150-5157]: second build calls answered with the first call's Sim / second builds that entered EA's body beside
    // another (switch off) / queue calls answered without a build / queue calls refused (household, selected, unknown scope) /
    // choke-point calls of household, selected or unknown-scope descriptions left to EA / builds that failed (no Sim or an
    // exception) / calls that took EA's path beside a build in progress (same task, cannot yield, wait cap) / builds in
    // progress now.
    public static partial class Fixes
    {
        const int kFiC = 5150, kFiWaitCap = 1500;  // wait cap in ticks; an age-up's outfit build ends well inside it [inferred]
        static readonly FarInstCore sFi = new FarInstCore();
        static int sFiLines;

        static void ApplyFarInst()
        {
            Patch(typeof(SimDescription), "Instantiate", new Type[] { typeof(Vector3), typeof(ResourceKey), typeof(bool), typeof(bool) }, typeof(FiInstHook), "InstHook", "InstOrig");
            World.OnWorldQuitEventHandler += delegate { sFi.Clear(); PatchCounters()[kFiC + 7] = 0; };
        }

        public class FiInstHook
        {
            public Sim InstHook(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate)
            {
                SimDescription sd = (SimDescription)(object)this;
                long task = 0;
                int d = FiEnter(sd, false, ref task);
                if (d == FarInstCore.kLive) return sd.CreatedSim;
                if (d != FarInstCore.kBuild) return InstOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate);
                Sim made = null;
                try { made = InstOrig(position, outfitKey, addInitialObjects, forceAlwaysAnimate); }
                finally { FiExit(sd, task, made); }
                return made;
            }
            public Sim InstOrig(Vector3 position, ResourceKey outfitKey, bool addInitialObjects, bool forceAlwaysAnimate) { return null; } // receives SimDescription.Instantiate(Vector3, ResourceKey, bool, bool)'s body (with ageupdupinst and unseenoutfitdefer inside)
        }

        // The far queue's build call (FS-11 promotes through it; repro farsim-ageup-build calls it now). null: refused
        // (household, selected or unknown scope), or EA built no Sim.
        internal static Sim FarSimBuild(SimDescription sd, Lot lot)
        {
            long task = 0;
            int d = FiEnter(sd, true, ref task);
            if (d == FarInstCore.kRefuse) return null;
            if (d == FarInstCore.kLive) return sd.CreatedSim;
            return sd.InstantiateOffScreen(lot);  // through the choke point, which marks its own build
        }

        static int FiEnter(SimDescription sd, bool queue, ref long task)
        {
            int[] c = PatchCounters();
            ulong id = sd.SimDescriptionId;
            task = (long)Simulator.CurrentTask.Value;
            int d = sFi.Decide(id, task, ShortcutOn("farsimoneinst"), IsPlayerDesc(sd), sd.CreatedSim != null, Simulator.CheckYieldingContext(false), queue);
            if (d == FarInstCore.kWait)
            {
                for (int i = 0; i < kFiWaitCap && sFi.Building(id) && sd.CreatedSim == null; i++) Simulator.Sleep(1);
                d = sFi.AfterWait(id, sd.CreatedSim != null);
                if (d == FarInstCore.kLive) c[queue ? kFiC + 2 : kFiC]++;
            }
            else if (d == FarInstCore.kLive) c[kFiC + 2]++;  // queue only: the Sim exists
            else if (d == FarInstCore.kRefuse) c[kFiC + 3]++;
            else if (d == FarInstCore.kExempt) c[kFiC + 4]++;
            else if (d == FarInstCore.kBeside && !queue) c[kFiC + 1]++;  // the queue's call is counted at the choke point
            if (d == FarInstCore.kNoWait && !queue) c[kFiC + 6]++;
            if (d == FarInstCore.kBuild && !queue) { sFi.Begin(id, task); c[kFiC + 7] = sFi.Count; }
            return d;
        }

        static void FiExit(SimDescription sd, long task, Sim made)
        {
            sFi.End(sd.SimDescriptionId, task);
            int[] c = PatchCounters();
            c[kFiC + 7] = sFi.Count;
            if (made != null) return;
            c[kFiC + 5]++;
            if (sFiLines++ < 5) ShortcutLog("farsimoneinst: " + sd.FullName + ": build ended without a Sim; the next call builds");
        }

        // Harness checks (repros farsim-dup-build / farsim-ageup-build: reflect_call_async Ts3Fixes.Fixes.FarSimDupBuildCheck or
        // FarSimAgeUpBuildCheck "expect broken"|"expect fixed", then reflect_call Ts3Fixes.Fixes.FarSimBuildResult). A townie
        // that is not instantiated gets a deferred age-up (AgeUpDupCheck's setup); while the first build sleeps in the age-up a
        // second build path runs: dup-build InstantiateOffScreen + Instantiate(Vector3) (two EA paths), ageup-build the age-up's
        // own InstantiateOffScreen + the far queue's FarSimBuild. ageupdupinst stays off, so the on arm shows this guard
        // alone. On: both calls get the one Sim, one Sim object carries the description, the townie aged once. The repros
        // run the on arm only (12-04): EA's off arm ends in #553, not a second Sim, and a b35 core answers even that. ageup-build also sends the active Sim's description to the queue: refused in both arms, no
        // build. Test saves only (the townie stays aged and instantiated).
        public static string sFiResult = "not run";

        public static object FarSimBuildResult()
        {
            if (!sFiResult.StartsWith("as expected")) throw new InvalidOperationException("farsimoneinst check: " + sFiResult);
            return sFiResult;
        }

        public static void FarSimDupBuildCheck(string what) { sFiResult = "running"; Simulator.AddObject(new LoopTask(delegate { FiCheckRun(what, false); })); }
        public static void FarSimAgeUpBuildCheck(string what) { sFiResult = "running"; Simulator.AddObject(new LoopTask(delegate { FiCheckRun(what, true); })); }

        static void FiCheckRun(string what, bool queue)
        {
            try
            {
                SimDescription sd = AuTownie();
                Sim active = Sim.ActiveActor;
                if (sd == null || active == null || active.LotCurrent == null) { sFiResult = "no townie to age (or no active Sim on a lot)"; return; }
                AgingState st = (AgingState)sAuState.GetValue(sd);
                CASAgeGenderFlags age0 = sd.Age;
                int[] c = PatchCounters();
                int c0 = c[kFiC], c1 = c[kFiC + 1], c2 = c[kFiC + 2], c3 = c[kFiC + 3], a0 = c[3988];  // 3988: ageupdupinst answered (must stay off)
                Lot lot = active.LotCurrent;
                ulong id = sd.SimDescriptionId;
                Sim r1 = null, r2 = null; string e1 = "none", e2 = "none"; bool d1 = false, d2 = false, bypassed = false;
                sAuDeferred.SetValue(st, true);
                Simulator.AddObject(new LoopTask(delegate { try { r1 = sd.InstantiateOffScreen(lot); } catch (Exception e) { e1 = e.GetType().Name; } d1 = true; }));
                Simulator.AddObject(new LoopTask(delegate
                {
                    for (int i = 0; i < 300 && !sFi.Building(id); i++) Simulator.Sleep(0);  // the first call is inside EA's body
                    // core b35 (Sims3Mods) makes the second call wait for the first: drop its mark once, as AgeUpDupCheck does
                    IDictionary b35 = sAdB35 == null ? null : sAdB35.GetValue(null) as IDictionary;
                    for (int i = 0; b35 != null && i < 300 && !b35.Contains(id); i++) { Simulator.Sleep(0); b35 = sAdB35.GetValue(null) as IDictionary; }
                    if (b35 != null && b35.Contains(id)) { b35.Remove(id); bypassed = true; }
                    try { r2 = queue ? FarSimBuild(sd, lot) : sd.Instantiate(Sims3.Gameplay.Services.Service.GetPositionInRandomLot(lot)); }
                    catch (Exception e) { e2 = e.GetType().Name; }
                    d2 = true;
                }));
                for (int i = 0; i < 3000 && !(d1 && d2); i++) Simulator.Sleep(1);
                bool on = ShortcutOn("farsimoneinst");
                Sim made = sd.CreatedSim;
                int objs = 0;
                foreach (Sim s in LotManager.Actors) if (s != null && s.SimDescription == sd) objs++;
                bool hhOk = true;
                if (queue) { Sim hh = FarSimBuild(active.SimDescription, lot); hhOk = hh == null && active.SimDescription.CreatedSim == active && c[kFiC + 3] - c3 == 1; }
                int dAnswered = c[kFiC] - c0, dBeside = c[kFiC + 1] - c1, dQueue = c[kFiC + 2] - c2, dAud = c[3988] - a0;
                bool aged = sd.Age != age0, oneThrew = (e1 == "NullReferenceException") != (e2 == "NullReferenceException");
                bool ok = d1 && d2 && made != null && aged && objs == 1 && hhOk && dAud == 0 && (sAdB35 == null || bypassed) && (what == "expect broken"
                    ? !on && oneThrew && (r1 == made || r2 == made) && dBeside == 1 && dAnswered == 0 && dQueue == 0
                    : on && e1 == "none" && e2 == "none" && r1 == made && r2 == made && dBeside == 0 && (queue ? dQueue == 1 && dAnswered == 0 : dAnswered == 1 && dQueue == 0));
                sFiResult = (ok ? "as expected (" : "WRONG (") + what + "); " + (queue ? "ageup-build" : "dup-build") + ", switch " + on
                    + ", done " + d1 + "/" + d2 + ", thrown " + e1 + "/" + e2 + ", same Sim " + (r1 == made) + "/" + (r2 == made)
                    + ", Sim objects " + objs + ", aged " + age0 + " -> " + sd.Age + ", answered " + dAnswered + ", beside (off) " + dBeside
                    + ", queue answered " + dQueue + ", household refused " + (queue ? hhOk.ToString() : "n/a") + ", ageupdupinst answered " + dAud
                    + ", core b35 " + (sAdB35 == null ? "absent" : bypassed ? "bypassed" : "NOT bypassed") + ", townie " + sd.FullName;
            }
            catch (ResetException) { sFiResult = "check task reset"; throw; }
            catch (Exception e) { sFiResult = "error " + e.GetType().Name + ": " + e.Message; }
        }
    }
}
