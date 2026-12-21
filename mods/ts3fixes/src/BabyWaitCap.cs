using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // babywaitcap (kBabyWaitCap, default off; docs/958 §7). [verified, decompiled] Hospital.CreateBabyWith.AfterExitingRabbitHole
    // starts with `while (SimDescription.Find(mTargetDescription).CreatedSim.SimInRabbitHolePosture) Simulator.Sleep(0u);`:
    // no cancel test, no cap, no null test. RabbitHoleInteraction.Run calls it after every InRabbitHole, also after the early
    // `return false` exits, so the Sim waits as long as the partner stays in any rabbit-hole posture (in EA's normal flow the
    // partner's BeForcedToMakeBabyWith ends with its 41-minute stage), and throws when the partner Sim is gone.
    // Fix: the same wait runs first with three more exits: the partner no longer exists (EA throws), a cancel of the Sim
    // (ExitReason.CancelExternal, as InRabbitHole reads it) or kBabyWaitCapMinutes sim minutes (a hard ceiling far above
    // the partner's stage; household Sims included, since it only trips in a stuck state). When the partner is out, EA's
    // body runs unchanged (its wait ends at once). Otherwise the rest of EA's body runs here as EA wrote it: liking update
    // when the baby was made (skipped when the partner is gone), GoHome with the rabbit-hole followers greeted on the home
    // lot, GoInsideLot, and true. Rule: LoopExitCore.PartnerWait (self-check tools/selftest/loophunt).
    // Saved stacks: the hook yields, so it keeps a stub (AfterOrig) and a swap-stack-audit row.
    // Counters: [5790] waits ended by the cap, [5791] waits ended by a cancel, [5792] waits ended by a missing partner,
    // [5793] waits that ended as in EA (partner out), [5794] errors. Check: BabyWaitCapCheck force|run|result.
    public static partial class Fixes
    {
        static bool sBwcReady;
        static FieldInfo sBwcTarget, sBwcMade, sBwcGain;

        static void ApplyBabyWaitCap()
        {
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            sBwcTarget = typeof(Hospital.CreateBabyWith).GetField("mTargetDescription", inst);
            sBwcMade = typeof(Hospital.CreateBabyWith).GetField("mBabyIsMade", inst);
            sBwcGain = typeof(Hospital.CreateBabyWith).GetField("kLTRGain", st);
            if (sBwcTarget == null || sBwcMade == null || sBwcGain == null) { AppliedLog().Add("babywaitcap: CreateBabyWith fields not found, not patched"); return; }
            Patch(typeof(Hospital.CreateBabyWith), "AfterExitingRabbitHole", Type.EmptyTypes, typeof(BwcHook), "AfterHook", "AfterOrig");
            sBwcReady = EpLive(typeof(BwcHook), 1).Length == 0;
        }

        public delegate Sim BwcPartnerFn();

        static long BwcCapTicks(float minutes) { return SimClock.ConvertToTicks(Math.Max(0.1f, minutes), TimeUnit.Minutes); }

        // the wait, with the three exits; partner() = SimDescription.Find(mTargetDescription).CreatedSim, null when gone
        static int BwcWait(Sim actor, BwcPartnerFn partner, long capTicks)
        {
            long start = SimClock.CurrentTicks;
            int v;
            bool would = false;
            for (;;)
            {
                Sim p = partner();
                v = LoopExitCore.PartnerWait(p == null, p != null && p.SimInRabbitHolePosture, actor != null && actor.HasExitReason(ExitReason.CancelExternal), Math.Max(0L, SimClock.CurrentTicks - start), capTicks);
                if (v != LoopExitCore.kWait && !(v == LoopExitCore.kCap && CapWouldOff("babywaitcap", 25961, ref would))) return v;
                Simulator.Sleep(0u);
            }
        }

        static Sim BwcPartner(Hospital.CreateBabyWith cb)
        {
            SimDescription d = SimDescription.Find((ulong)sBwcTarget.GetValue(cb));
            return d != null ? d.CreatedSim : null;
        }

        // the rest of EA's AfterExitingRabbitHole after its wait (partner null = gone: no liking update)
        static bool BwcTail(Hospital.CreateBabyWith cb, Sim partner)
        {
            Sim actor = cb.Actor;
            if ((bool)sBwcMade.GetValue(cb) && partner != null)
            {
                Relationship relationship = Relationship.Get(actor, partner, true);
                relationship.LTR.UpdateLikingAndShowLikingVFX((float)sBwcGain.GetValue(null), actor, partner);
            }
            GoHome goHome = GoHome.Singleton.CreateInstance(actor.LotHome, actor, cb.GetPriority(), false, false) as GoHome;
            if (cb.SimFollowers != null)
            {
                goHome.SimFollowers = new List<Sim>();
                foreach (Sim follower in cb.SimFollowers)
                {
                    if (follower.LotHome != actor.LotHome) follower.GreetSimOnLot(actor.LotHome);
                    goHome.SimFollowers.Add(follower);
                }
            }
            actor.InteractionQueue.PushAsContinuation(goHome, true);
            GoInsideLot instance = GoInsideLot.Singleton.CreateInstance(actor.LotHome, actor, cb.GetPriority(), false, false) as GoInsideLot;
            actor.InteractionQueue.PushAsContinuation(instance, true);
            return true;  // base.AfterExitingRabbitHole()
        }

        public class BwcHook
        {
            public bool AfterHook()
            {
                if (!ShortcutOn("babywaitcap") || sBwcTarget == null) return AfterOrig();
                Hospital.CreateBabyWith cb = (object)this as Hospital.CreateBabyWith;
                int[] c = PatchCounters();
                int v;
                try { v = BwcWait(cb.Actor, delegate { return BwcPartner(cb); }, BwcCapTicks(Instantiator.kBabyWaitCapMinutes)); }
                catch (ResetException) { throw; }
                catch (Exception) { c[5794]++; return AfterOrig(); }
                if (v == LoopExitCore.kDone) { c[5793]++; return AfterOrig(); }
                c[v == LoopExitCore.kCap ? 5790 : v == LoopExitCore.kCancel ? 5791 : 5792]++;
                return BwcTail(cb, v == LoopExitCore.kGone ? null : BwcPartner(cb));
            }
            public bool AfterOrig() { return false; } // receives Hospital+CreateBabyWith.AfterExitingRabbitHole's original body
        }

        // ---- forced repro (test only; never runs unless the harness calls it)
        // force: a task runs the wait on a partner that never leaves the rabbit hole (the stuck state; the partner is the
        //   first Sim of the active household, held by a flag instead of a real posture): switch on through BwcWait with a
        //   5 sim-minute cap (or the tunable if lower), switch off through EA's loop shape `while (inRabbitHole) Sleep(0u);`.
        // run: BROKEN when the task is still waiting (EA: forever), FIXED when it ended by the cap.
        static volatile bool sBwcTaskDone, sBwcTaskStop;
        static int sBwcTaskVerdict = -1;

        public static object BabyWaitCapCheck(string what)
        {
            string missing = sBwcReady ? "" : "Hospital.CreateBabyWith.AfterExitingRabbitHole hook";
            string counters = B582Counters("babywaitcap", 5790, new[] { "waits ended by the cap", "waits ended by a cancel", "waits ended by a missing partner", "waits ended as in EA", "errors" }, missing);
            bool on = ShortcutOn("babywaitcap");
            if (what == "result")
            {
                int[] c = PatchCounters();
                string res = "babywaitcap result (switch " + (on ? "on" : "off") + "): would 25961=" + c[25961] + ", fixed 5790=" + c[5790] + ", errors 5794=" + c[5794];
                DiagLine(res);
                return res + " | " + counters;
            }
            if (what == "force")
            {
                Household hh = Household.ActiveHousehold;
                Sim actor = hh != null && hh.Sims.Count > 0 ? hh.Sims[0] : null;
                sBwcTaskDone = false; sBwcTaskStop = false; sBwcTaskVerdict = -1;
                long cap = Math.Min(BwcCapTicks(5f), BwcCapTicks(Instantiator.kBabyWaitCapMinutes));
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    // a partner held in the rabbit hole: LoopExitCore sees inRabbitHole=true through the rule's input; BwcWait's
                    // loop and would rule (off: waits on past the cap as EA, would 25961)
                    long start = SimClock.CurrentTicks;
                    int v;
                    bool would = false;
                    while ((v = LoopExitCore.PartnerWait(false, !sBwcTaskStop, actor != null && actor.HasExitReason(ExitReason.CancelExternal), Math.Max(0L, SimClock.CurrentTicks - start), cap)) == LoopExitCore.kWait
                        || (v == LoopExitCore.kCap && CapWouldOff("babywaitcap", 25961, ref would)))
                        Simulator.Sleep(0u);
                    sBwcTaskVerdict = v;
                    sBwcTaskDone = true;
                }));
                return "babywaitcap force: stuck partner wait started (switch " + (on ? "on" : "off") + ", Sim " + (actor != null ? "set" : "none") + ")";
            }
            if (what != "run") return "babywaitcap <force|run|result>";
            bool ended = sBwcTaskDone && sBwcTaskVerdict == LoopExitCore.kCap;
            string ctl = "wait ended=" + sBwcTaskDone + ", verdict=" + sBwcTaskVerdict;
            string line = B582Line("babywaitcap", on, "a stuck partner wait ends by the cap", ended && sBwcReady, ctl, true, missing, counters);
            sBwcTaskStop = true;  // release a wait still running
            return line;
        }
    }
}
