using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // fireputout (NPC helper and NPC burning Sim) / fireputouthh (either one in the household), tuning kFirePutOut /
    // kFirePutOutHh, both off by default; docs/985. EA bug fixes in one Sim putting out another (Sim.ExtinguishSim with the
    // burning Sim's Sim.BeExtinguished). Used by the fire department, the firefighter career and brave household Sims.
    //
    // (1) [verified, decompiled] ExtinguishSim.Run pauses the timeout of the burning Sim's OnFire and Torched buffs before
    // its timed loop. No code in the game unpauses them (of the 9 buffs the game pauses, 6 have an UnpauseBuff call;
    // OnFire, Torched and MalePregnancy have none; tools/static/semgrep-fire2/pause-buff-no-unpause.yml).
    // A put-out that completes removes the buffs. One that stops after the pause (the helper catches fire, is pushed, gets
    // a higher order, is reset) leaves the burning Sim on fire with a frozen timer: flames and panic for good, in saves too.
    // Fix: when the put-out is over and nobody is putting that Sim out, the timers run again (EA's burn time and its
    // outcome are EA's). The same test runs once per Sim at world load for saves that already hold a frozen buff.
    //
    // (2) [verified, decompiled] After the timed loop the helper sleeps until BeExtinguished.OutfitReady, with no exit
    // test. Only the burning Sim's outfit task sets the flag. The two sides read "may this Sim change clothes" 15
    // sim-minutes apart, and the outfit task can die; then the helper sleeps for good and the burning Sim waits for the
    // helper's Finished. Neither can be cancelled by the player. Fix: a sim-minute alarm, alive only while a put-out runs,
    // sets the flag when the burning Sim is gone, its BeExtinguished is over, or the flag is overdue (EA's extinguish time
    // + 10 sim-minutes after BeingPutOut). EA's own loop then leaves and finishes as written.
    //
    // Counters: [7160] put-outs seen, [7161] frozen buffs released after a put-out, [7162] waits released, [7163] frozen
    // buffs released at world load, [7164] would release a buff (switch off for that pair), [7165] would release a wait
    // (off), [7166] errors. FirePutOutCheck("result") / FireBraveCheck("result") log "fireputout|firebrave result (switch on|off):
    // would <slot>=n, fixed <slot>=n, errors <slot>=n, ..." (forced repros fireputout-force, firebrave-force).
    public static partial class Fixes
    {
        const int kFpoBase = 7160;
        const BindingFlags kFpoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFpoTime = typeof(Sim.ExtinguishSim).GetField("kTimeToExtinguishSim", kFpoAll);
        static readonly List<FpoRow> sFpoRows = new List<FpoRow>();
        static AlarmHandle sFpoAlarm = AlarmHandle.kInvalidHandle;
        static bool sFpoInstalled;  // set by ApplyFirePutOut (ApplyTuned) once the swap is made

        sealed class FpoRow
        {
            public Sim.ExtinguishSim Helper;
            public Sim Burning;
            public Sim.BeExtinguished Partner;  // the burning Sim's side, once seen
            public long PutOutAt = -1;          // sim ticks when BeingPutOut was first seen
            public bool Ended;                  // the helper's Run has returned or thrown
            public int EndedTicks;              // sim-minutes since then
            public bool Household;
            public bool WouldWait;              // switch off: the dead wait was counted once (the row stays for the buff test)
        }

        static void ApplyFirePutOut()
        {
            if (!Instantiator.kFirePutOut && !Instantiator.kFirePutOutHh && !Instantiator.kFireBrave && !Instantiator.kFireBraveHh) return;  // default off: no hook, no alarm; called from ApplyTuned, where the package tuning is set
            Patch(typeof(Sim.ExtinguishSim), "Run", Type.EmptyTypes, typeof(FpoRunHook), "RunHook", "RunOrig");
            sFpoInstalled = EpSwapCount(typeof(FpoRunHook)) > 0;
            TunedLog("kFirePutOut", sFpoInstalled, "fireputout / firebrave hook");
            World.OnWorldQuitEventHandler += delegate { sFpoRows.Clear(); sFpoAlarm = AlarmHandle.kInvalidHandle; };
        }

        // Instantiator's world-load list, after ApplyTuned: a handler added from ApplyTuned at the first world load would
        // not run for that load (the event's handler list is taken before it runs), so the load pass is called from there.
        internal static void FirePutOutWorldLoad()
        {
            if (!sFpoInstalled) return;
            try { FpoWorldLoad(); } catch (Exception) { PatchCounters()[kFpoBase + 6]++; }
        }

        // ---- firebrave / firebravehh (tuning kFireBrave / kFireBraveHh, off by default; docs/985 §3a) ----
        // [verified, decompiled] ExtinguishSim.Run copies kTimeToExtinguishSim into a local, multiplies the local by
        // kBraveSimExtinguishMultiplier ("If set to 0.5f, a Brave Sim extinguishes twice as fast") for a Brave or
        // OddlyPowerful helper, and then calls DoTimedLoop with the tunable, not the local. The multiplier has no effect.
        // Fix: for such a helper the run is done by FbrRun, the same steps in the same order with the time EA computed.
        // Every other helper runs EA's body. Counters: [7176] runs with the Brave time, [7177] would (off), [7178] errors.
        const int kFbr = 7176;
        static readonly FieldInfo sFbrMult = typeof(Sim.ExtinguishSim).GetField("kBraveSimExtinguishMultiplier", kFpoAll);

        static float FbrEaTime() { return sFpoTime != null ? (float)sFpoTime.GetValue(null) : 0f; }
        static float FbrMult() { return sFbrMult != null ? (float)sFbrMult.GetValue(null) : 0f; }

        static bool FbrTake(InteractionInstance ii)
        {
            Sim.ExtinguishSim helper = ii as Sim.ExtinguishSim;
            Sim actor = helper != null ? helper.InstanceActor : null;
            Sim burning = helper != null ? helper.Target as Sim : null;
            if (actor == null || burning == null || actor.BuffManager == null) return false;
            bool fast = actor.IsBrave || actor.BuffManager.HasElement(BuffNames.OddlyPowerful);
            if (!FirePutOutCore.BraveTake(true, fast, FbrEaTime(), FbrMult())) return false;
            bool household = FirePutOutCore.Household(IsPlayerSim(actor), IsPlayerSim(burning));
            if (!ShortcutOn(household ? "firebravehh" : "firebrave")) { PatchCounters()[kFbr + 1]++; return false; }
            return true;
        }

        // Sim.ExtinguishSim.Run's steps for a Brave / OddlyPowerful helper; the timed loop takes EA's computed time.
        static bool FbrRun(Sim.ExtinguishSim es)
        {
            Sim actor = es.Actor;
            Sim sim = es.Target as Sim;
            if (sim == null) return false;
            if (!actor.RouteToDynamicObjectRadius(es.Target, 2f, null, Route.RouteOption.UseMostDirectPath)) return false;
            if (sim.HasBeenDestroyed || !FirefighterSituation.IsSimOnFire(sim)) return false;
            if (sim.CurrentInteraction is Sim.BeExtinguished) return false;
            es.CancellableByPlayer = false;
            Sim.BeExtinguished be = Sim.BeExtinguished.Singleton.CreateInstance(actor, sim, new InteractionPriority(InteractionPriorityLevel.Fire, 10f), false, false) as Sim.BeExtinguished;
            be.ExtinguishInst = es;
            be.LinkedInteractionInstance = es;
            sim.InteractionQueue.AddNext(be);
            actor.LoopIdle();
            while (!actor.WaitForExitReason(Sim.kWaitForExitReasonDefaultTime, ExitReason.Default) && !sim.HasBeenDestroyed && !es.PutOut) { }
            if (!es.PutOut || sim.HasBeenDestroyed) return false;
            sim.BuffManager.PauseBuff(BuffNames.OnFire);
            sim.BuffManager.PauseBuff(BuffNames.Torched);
            be.BeingPutOut = true;
            es.mCurrentStateMachine = StateMachineClient.Acquire(actor, "Extinguish");
            es.mCurrentStateMachine.SetActor("x", actor);
            es.mCurrentStateMachine.SetParameter("isFireman", true);
            es.mCurrentStateMachine.EnterState("x", "Enter");
            es.BeginCommodityUpdates();
            es.AnimateSim("Extinguish");
            PatchCounters()[kFbr]++;
            bool done = es.DoTimedLoop(FirePutOutCore.BraveTime(FbrEaTime(), FbrMult()));
            bool keepsClothes = sim.OccultManager.DisallowClothesChange() || sim.BuffManager.DisallowClothesChange(OutfitCategories.Singed);
            if (done)
            {
                if (!keepsClothes)
                    while (!be.OutfitReady && !sim.HasBeenDestroyed) Simulator.Sleep(5u);  // the fireputout alarm sets a flag nobody else can
                sim.AddExitReason(ExitReason.Finished);
            }
            else sim.AddExitReason(ExitReason.CanceledByScript);
            es.EndCommodityUpdates(done);
            EventTracker.SendEvent(EventTypeId.kExtinguisehdSim, actor, sim);
            es.AnimateSim("Exit");
            ActiveTopic.AddToSim(actor, "General Thank");
            return done;
        }

        static bool FpoOn(bool household) { return ShortcutOn(household ? "fireputouthh" : "fireputout"); }

        public class FpoRunHook
        {
            public bool RunHook()
            {
                FpoRow row = null;
                try { row = FpoEnter((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFpoBase + 6]++; }
                bool brave = false;
                try { brave = FbrTake((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbr + 2]++; brave = false; }
                try { return brave ? FbrRun((Sim.ExtinguishSim)(object)this) : RunOrig(); }
                finally { if (row != null) row.Ended = true; }  // the alarm does the rest; nothing here yields
            }
            public bool RunOrig() { return false; } // receives Sim.ExtinguishSim.Run()'s original body
        }

        static FpoRow FpoEnter(InteractionInstance ii)
        {
            Sim.ExtinguishSim helper = ii as Sim.ExtinguishSim;
            Sim burning = helper != null ? helper.Target as Sim : null;
            Sim actor = helper != null ? helper.InstanceActor : null;
            if (burning == null || actor == null || AlarmManager.Global == null) return null;
            FpoRow row = new FpoRow();
            row.Helper = helper;
            row.Burning = burning;
            row.Household = FirePutOutCore.Household(IsPlayerSim(actor), IsPlayerSim(burning));
            if (sFpoRows.Count >= 64) sFpoRows.RemoveAt(0);
            sFpoRows.Add(row);
            PatchCounters()[kFpoBase]++;
            if (sFpoAlarm == AlarmHandle.kInvalidHandle)
                sFpoAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { FpoTick(); }, 1f, TimeUnit.Minutes, "Ts3Fixes.FirePutOut", AlarmType.NeverPersisted, null);
            return row;
        }

        static void FpoTick()
        {
            try
            {
                for (int i = sFpoRows.Count - 1; i >= 0; i--)
                {
                    bool keep = false;
                    try { keep = FpoRowTick(sFpoRows[i]); }
                    catch (Exception) { PatchCounters()[kFpoBase + 6]++; }
                    if (!keep) sFpoRows.RemoveAt(i);
                }
                if (sFpoRows.Count == 0 && sFpoAlarm != AlarmHandle.kInvalidHandle)
                {
                    AlarmHandle h = sFpoAlarm;
                    sFpoAlarm = AlarmHandle.kInvalidHandle;
                    if (AlarmManager.Global != null) AlarmManager.Global.RemoveAlarm(h);
                }
            }
            catch (Exception) { PatchCounters()[kFpoBase + 6]++; }
        }

        // The burning Sim's BeExtinguished that belongs to this helper, running or queued.
        static Sim.BeExtinguished FpoPartner(Sim burning, Sim.ExtinguishSim helper)
        {
            if (burning == null || burning.HasBeenDestroyed || burning.InteractionQueue == null) return null;
            foreach (InteractionInstance q in burning.InteractionQueue.InteractionList)
            {
                Sim.BeExtinguished be = q as Sim.BeExtinguished;
                if (be != null && be.ExtinguishInst == helper) return be;
            }
            return null;
        }

        // One row, once a sim-minute. False = done with the row.
        static bool FpoRowTick(FpoRow row)
        {
            int[] c = PatchCounters();
            Sim burning = row.Burning;
            bool gone = burning == null || burning.HasBeenDestroyed;
            bool on = FpoOn(row.Household);
            Sim.BeExtinguished live = gone ? null : FpoPartner(burning, row.Helper);
            if (row.Partner == null) row.Partner = live;
            Sim.BeExtinguished be = row.Partner;
            if (!row.Ended)
            {
                if (be == null) return !gone;  // not pushed yet; a helper whose target is gone leaves EA's first loop itself
                long now = SimClock.CurrentTicks;
                if (be.BeingPutOut && row.PutOutAt < 0) row.PutOutAt = now;
                float since = row.PutOutAt < 0 ? 0f : SimClock.ConvertFromTicks(now - row.PutOutAt, TimeUnit.Minutes);
                float limit = FirePutOutCore.WaitLimitMin(sFpoTime != null ? (float)sFpoTime.GetValue(null) : 0f);
                if (FirePutOutCore.ReleaseWait(true, true, be.OutfitReady, be.BeingPutOut, gone, live == null, since, limit))
                {
                    if (on) { be.OutfitReady = true; c[kFpoBase + 2]++; }
                    else if (!row.WouldWait) { row.WouldWait = true; c[kFpoBase + 5]++; }  // keep the row: its frozen buff is counted after the helper ends
                }
                return true;
            }
            if (gone) return false;
            if (live != null && ++row.EndedTicks <= 60) return true;  // the burning Sim's side is still ending (EA cancels it through the link)
            FpoUnpause(burning, on, kFpoBase + 1);
            return false;
        }

        // Timers of a Sim's OnFire / Torched buffs run again unless that Sim is being put out right now.
        static void FpoUnpause(Sim burning, bool on, int slot)
        {
            int[] c = PatchCounters();
            Sim.BeExtinguished cur = burning.CurrentInteraction as Sim.BeExtinguished;
            bool busy = cur != null && cur.BeingPutOut;
            BuffManager bm = burning.BuffManager;
            if (bm == null) return;
            BuffNames[] names = { BuffNames.OnFire, BuffNames.Torched };
            foreach (BuffNames n in names)
            {
                BuffInstance bi = bm.GetElement(n);
                if (!FirePutOutCore.Unpause(true, true, bi != null && bi.mTimeoutPaused, busy)) continue;
                if (on) { bm.UnpauseBuff(n); c[slot]++; }
                else c[kFpoBase + 4]++;
            }
        }

        // Saves made with a frozen buff (or made mid put-out: the rows are not saved).
        static void FpoWorldLoad()
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                if (!s.BuffManager.HasAnyElement(BuffNames.OnFire, BuffNames.Torched)) continue;
                FpoUnpause(s, FpoOn(IsPlayerSim(s)), kFpoBase + 3);
            }
        }

        public static object FireBraveCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FirePutOutCore.BraveTime(15f, 0.5f) == 7.5f && FirePutOutCore.BraveTime(15f, 0f) == 15f
                    && FirePutOutCore.BraveTake(true, true, 15f, 0.5f)
                    && !FirePutOutCore.BraveTake(true, false, 15f, 0.5f)   // control: not Brave, EA's body
                    && !FirePutOutCore.BraveTake(true, true, 15f, 1f)      // control: multiplier 1 changes nothing, EA's body
                    && !FirePutOutCore.BraveTake(false, true, 15f, 0.5f);  // control: switch off
                return "FireBraveCheck run: rules " + (ok ? "ok" : "WRONG") + ", tunables " + (sFpoTime != null && sFbrMult != null ? "ok" : "MISSING")
                    + ", EA time " + FbrEaTime() + " x " + FbrMult() + ", live " + CkLive("firebrave");
            }
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): would = a Brave / OddlyPowerful helper ran EA's
                // unscaled loop with the switch off, fixed = runs with EA's computed (Brave) time
                string line = "firebrave result (switch " + (ShortcutOn("firebrave") ? "on" : "off") + "): would " + (kFbr + 1) + "=" + c[kFbr + 1]
                    + ", fixed " + kFbr + "=" + c[kFbr] + ", errors " + (kFbr + 2) + "=" + c[kFbr + 2] + "; hh " + (ShortcutOn("firebravehh") ? "on" : "off");
                DiagLine(line);
                return line;
            }
            return "FireBraveCheck <run|result>";
        }

        public static object FirePutOutCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "run")
            {
                bool ok = FirePutOutCore.Unpause(true, true, true, false)
                    && !FirePutOutCore.Unpause(true, true, true, true)     // control: being put out now keeps EA's pause
                    && !FirePutOutCore.Unpause(true, true, false, false)   // control: nothing frozen
                    && !FirePutOutCore.Unpause(false, true, true, false)   // control: switch off
                    && FirePutOutCore.ReleaseWait(true, true, false, true, false, true, 0f, 25f)
                    && FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 25f, 25f)
                    && !FirePutOutCore.ReleaseWait(true, true, false, true, false, false, 24f, 25f)  // control: EA's own wait
                    && !FirePutOutCore.ReleaseWait(true, true, true, true, true, true, 99f, 25f)     // control: flag already set
                    && FirePutOutCore.Household(false, true) && !FirePutOutCore.Household(false, false);
                return "FirePutOutCheck run: rules " + (ok ? "ok" : "WRONG") + ", extinguish time " + (sFpoTime != null ? "ok" : "MISSING (15 used)")
                    + ", live " + CkLive("fireputout");
            }
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): would = a frozen OnFire / Torched timer left after a
                // put-out with the switch off (would-wait: a dead outfit wait, off), fixed = timers released after a put-out
                // (waits = dead waits released, at-load = frozen timers released at world load), seen = put-outs hooked
                string line = "fireputout result (switch " + (ShortcutOn("fireputout") ? "on" : "off") + "): would " + (kFpoBase + 4) + "=" + c[kFpoBase + 4]
                    + ", fixed " + (kFpoBase + 1) + "=" + c[kFpoBase + 1] + ", errors " + (kFpoBase + 6) + "=" + c[kFpoBase + 6] + ", would-wait " + (kFpoBase + 5) + "=" + c[kFpoBase + 5]
                    + ", waits " + (kFpoBase + 2) + "=" + c[kFpoBase + 2] + ", at-load " + (kFpoBase + 3) + "=" + c[kFpoBase + 3] + ", seen " + kFpoBase + "=" + c[kFpoBase]
                    + ", rows " + sFpoRows.Count + "; hh " + (ShortcutOn("fireputouthh") ? "on" : "off");
                DiagLine(line);
                return line;
            }
            return "FirePutOutCheck <run|result>";
        }
    }
}
