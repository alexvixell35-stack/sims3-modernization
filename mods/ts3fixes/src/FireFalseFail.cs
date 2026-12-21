using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // firefalsefail (tuning kFireFalseFail, off by default; docs/985). EA bug fix in the fire department's visit
    // (FirefighterSituation, service NPCs only; no household Sim is steered).
    //
    // [verified, decompiled] The states ExtinguishFire and ExtinguishSim send every failed interaction to
    // HangAroundThenExtinguish with the fail flag: the firefighter walks to the target, plays Embarrassed, shows "can't
    // reach" and adds 1 to mFailedAttemptsToReachBurningObject. At kNumAttemptsBeforeFirefighterLeaves (6) the lot is marked
    // "unreachable fires left", every firefighter leaves and the lot's fires are removed. The count is never reset.
    // Two kinds of failure are not reach failures:
    //  - the target is gone: the fire tile was put out by someone else, a sprinkler, rain or its own lifetime; the Sim was
    //    put out (shower, pool, another helper), or deleted. EA still routes to it; for a destroyed tile
    //    RouteCloseToFire.Run reads Target.LotCurrent.LotId (null).
    //  - the callback is stale: Fire.Extinguish found a burning Sim (ExtinguishBase.CheckForBurningSims), which already
    //    moved the situation to ExtinguishSim, and then returns false. The old state's failure callback replaces the new
    //    state, so the firefighter does the fail walk first and only then goes to the burning Sim.
    // Fix: a failure callback of a state that is no longer the situation's state changes no state (the Sim lists are kept
    // as EA keeps them). A failure whose target is gone goes on as a success does (EA's next-target state). Every other
    // failure runs EA's body, so real reach failures still count to 6.
    //
    // Counters: [7170] stale callbacks, [7171] fire gone, [7172] Sim gone, [7173] EA's body, [7174] would act (off), [7175] errors.
    // FireFalseFailCheck("result") logs "firefalsefail result (switch on|off): would 7174=n, fixed 7172=n, errors 7175=n, ..." (repro firefalsefail-force).
    public static partial class Fixes
    {
        const int kFff = 7170;
        const BindingFlags kFffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type[] kFffArgs = { typeof(Sim), typeof(float) };
        static readonly FieldInfo sFffFire = typeof(FirefighterSituation.ExtinguishFire).GetField("mFireToExtinguish", kFffAll);
        static readonly FieldInfo sFffSim = typeof(FirefighterSituation.ExtinguishSim).GetField("mSimToExtinguish", kFffAll);

        static void ApplyFireFalseFail()
        {
            if (!Instantiator.kFireFalseFail) return;  // default off: no hook; called from ApplyTuned, where the package tuning is set
            if (sFffFire == null || sFffSim == null) { AppliedLog().Add("firefalsefail: FirefighterSituation state fields not found, not patched"); return; }
            Patch(typeof(FirefighterSituation.ExtinguishFire), "FailedToExtinguish", kFffArgs, typeof(FffFireHook), "FailHook", "FailOrig");
            Patch(typeof(FirefighterSituation.ExtinguishSim), "FailedToExtinguish", kFffArgs, typeof(FffSimHook), "FailHook", "FailOrig");
            TunedLog("kFireFalseFail", EpSwapCount(typeof(FffFireHook)) > 0 && EpSwapCount(typeof(FffSimHook)) > 0, "firefalsefail hooks");
        }

        // What to do with a failure callback of state `me` whose target is gone or not. kEa on any doubt.
        static int FffDecide(ChildSituation<FirefighterSituation> me, bool targetGone)
        {
            FirefighterSituation parent = me.Parent;
            if (parent == null || parent.Worker == null || parent.Worker.HasBeenDestroyed) return FireFalseFailCore.kEa;
            bool on = ShortcutOn("firefalsefail");
            int d = FireFalseFailCore.Decide(true, Simulator.CheckYieldingContext(false), parent.Child == me, targetGone);
            int[] c = PatchCounters();
            if (d == FireFalseFailCore.kEa) { c[kFff + 3]++; return d; }
            if (!on) { c[kFff + 4]++; return FireFalseFailCore.kEa; }
            return d;
        }

        public class FffFireHook
        {
            public void FailHook(Sim actor, float x)
            {
                int d = FireFalseFailCore.kEa;
                Sim worker = null;
                try
                {
                    FirefighterSituation.ExtinguishFire me = (FirefighterSituation.ExtinguishFire)(object)this;
                    Fire f = sFffFire.GetValue(me) as Fire;
                    d = FffDecide(me, FireFalseFailCore.FireGone(f != null, f != null && f.HasBeenDestroyed));
                    worker = me.Parent != null ? me.Parent.Worker : null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFff + 5]++; d = FireFalseFailCore.kEa; }
                if (d == FireFalseFailCore.kEa) { FailOrig(actor, x); return; }
                if (d == FireFalseFailCore.kStale) { PatchCounters()[kFff]++; return; }
                PatchCounters()[kFff + 1]++;
                FirefighterSituation.SetSituationToExtinguishSim(worker, null);  // EA's next-target state (burning Sims, then fires)
            }
            public void FailOrig(Sim actor, float x) { } // receives FirefighterSituation.ExtinguishFire.FailedToExtinguish's original body
        }

        public class FffSimHook
        {
            public void FailHook(Sim actor, float x)
            {
                int d = FireFalseFailCore.kEa;
                Sim worker = null, sim = null;
                FirefighterSituation.ExtinguishSim me = null;
                bool burns = false;
                try
                {
                    me = (FirefighterSituation.ExtinguishSim)(object)this;
                    sim = sFffSim.GetValue(me) as Sim;
                    bool dead = sim != null && sim.HasBeenDestroyed;
                    burns = sim != null && !dead && FirefighterSituation.IsSimOnFire(sim);
                    d = FffDecide(me, FireFalseFailCore.SimGone(sim != null, dead, burns));
                    worker = me.Parent != null ? me.Parent.Worker : null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFff + 5]++; d = FireFalseFailCore.kEa; }
                if (d == FireFalseFailCore.kEa) { FailOrig(actor, x); return; }
                // EA's list step, without its state change: the Sim leaves "being extinguished"; it goes back to "burning"
                // only while it still burns.
                try
                {
                    Firefighter.FirefighterInformation info;
                    if (sim != null && me.Lot != null && Firefighter.sFirefighterDictionary != null
                        && Firefighter.sFirefighterDictionary.TryGetValue(me.Lot.LotId, out info) && info != null)
                    {
                        info.SimsThatAreBeingExtinguished.Remove(sim);
                        if (FireFalseFailCore.BackToBurning(true, sim.HasBeenDestroyed, burns) && !info.SimsThatAreBurning.Contains(sim))
                            info.SimsThatAreBurning.Add(sim);
                    }
                }
                catch (Exception) { PatchCounters()[kFff + 5]++; }
                if (d == FireFalseFailCore.kStale) { PatchCounters()[kFff]++; return; }
                PatchCounters()[kFff + 2]++;
                FirefighterSituation.SetSituationToExtinguishSim(worker, null);
            }
            public void FailOrig(Sim actor, float x) { } // receives FirefighterSituation.ExtinguishSim.FailedToExtinguish's original body
        }

        public static object FireFalseFailCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FireFalseFailCore.Decide(true, true, true, true) == FireFalseFailCore.kAdvance
                    && FireFalseFailCore.Decide(true, true, false, false) == FireFalseFailCore.kStale
                    && FireFalseFailCore.Decide(true, true, true, false) == FireFalseFailCore.kEa    // control: a real failure counts
                    && FireFalseFailCore.Decide(true, false, false, true) == FireFalseFailCore.kEa   // control: EA's yield test first
                    && FireFalseFailCore.Decide(false, true, false, true) == FireFalseFailCore.kEa   // control: switch off
                    && FireFalseFailCore.FireGone(true, true) && !FireFalseFailCore.FireGone(true, false)
                    && FireFalseFailCore.SimGone(true, false, false) && !FireFalseFailCore.SimGone(true, false, true);
                return "FireFalseFailCheck run: rules " + (ok ? "ok" : "WRONG") + ", handles " + (sFffFire != null && sFffSim != null ? "ok" : "MISSING")
                    + ", live " + CkLive("firefalsefail");
            }
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): would = a false failure seen with the switch off (EA's
                // fail walk ran), fixed = Sim gone (next target) / fire gone (next target) / stale callback (no state change)
                string line = "firefalsefail result (switch " + (ShortcutOn("firefalsefail") ? "on" : "off") + "): would " + (kFff + 4) + "=" + c[kFff + 4]
                    + ", fixed " + (kFff + 2) + "=" + c[kFff + 2] + ", errors " + (kFff + 5) + "=" + c[kFff + 5] + ", fire-gone " + (kFff + 1) + "=" + c[kFff + 1]
                    + ", stale " + kFff + "=" + c[kFff] + ", ea-body " + (kFff + 3) + "=" + c[kFff + 3];
                DiagLine(line);
                return line;
            }
            return "FireFalseFailCheck <run|result>";
        }
    }
}
