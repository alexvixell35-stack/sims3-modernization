using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // npcloopexit (tuning kNpcLoopExit, default off; docs/719). EA bug fix, no tuning change (EA's 3 h stays).
    // [verified, decompiled InteractionInstance.UpdateLoop] every DoLoop pass ends an NPC fun / stress loop with
    // ExitReason.Finished once it ran Autonomy.TimeoutForFunOrStressInteractions (3 sim-h) if (a) it is autonomous or its
    // priority level is at most Autonomous, (b) its tuning tradeoff has FunExit or StressExit and (c)
    // !InstanceActor.Autonomy.IsRunningLocalAutonomy. That field is written only by the Autonomy.ShouldRunLocalAutonomy getter,
    // which runs when the Sim chooses its next action (Sim.CanRunAutonomyImmediately with an empty queue, RunAutonomy's
    // scoring); RunAutonomy returns before it while a head interaction runs. A townie that chose its loop on screen (on the
    // active lot, or the active Sim's lot) keeps the flag true for the whole loop, after the player has left: EA's exit for
    // off-screen loops never fires and the object is held until npcstallend's cut (10 cuts at 3.0-3.2 sim-h in the
    // 2026-12-09 player log: Computer.ChatRandom, Stereo.DanceSolo / DanceTogetherA, BoardBreaker.Practice).
    // Fix: when EA's exit is otherwise due (a, b, 3 h) and the flag says local, UpdateLoop's run reads EA's own getter now
    // (the flag is put back after UpdateLoop, so no other reader sees a change). On screen now: EA keeps the loop as before.
    // Priority rule (a) kept as EA wrote it: the same Autonomous-level test gates EA's fun-exit branch just above, and EA
    // drops a UserDirected loop's priority there instead of ending it; higher priorities (NonCriticalNPCBehavior from
    // situations, UserDirected) are left to their pusher on purpose. The npcstallend diagnostic below counts how many cuts
    // are that case.
    // Household rule: household, selected and unknown-scope Sims keep EA's flag (EA's getter calls a household member on
    // screen anyway, so the refresh could not change them).
    // Counters [8600] EA's exit let through (flag stale, Sim off screen now), [8601] re-read, still local (EA keeps it), once
    // per instance, [8602] exempt (household), once per instance, [8603] errors.
    // npcstallend diagnostic (always, with npcstallend's cut): [8604 + NpcLoopExitCore.Why] at each cut: no tuning / priority
    // above Autonomous / no FunExit or StressExit / under 3 h since InteractionStartedAt / on screen now / stale flag (this
    // fix's case) / flag already off (the loop never reaches UpdateLoop's exit); [8611] diagnostic errors. The cut's log line
    // gets the same facts.
    public static partial class Fixes
    {
        const int kNle = 8600;
        // instances counted for [8601] / [8602], bounded; cleared when full (a recount is harmless)
        static readonly Dictionary<InteractionInstance, bool> sNleSeen = new Dictionary<InteractionInstance, bool>();

        static void ApplyNpcLoopExit()
        {
            if (!Instantiator.kNpcLoopExit && !Instantiator.kLoopPace) return;  // UpdateLoop runs on every loop pass of every Sim: swapped only when on
            bool ok = Patch(typeof(InteractionInstance), "UpdateLoop", Type.EmptyTypes, typeof(NleLoopHook), "LoopHook", "LoopOrig");
            TunedLog("kNpcLoopExit", ok, "npcloopexit InteractionInstance.UpdateLoop hook");
        }

        // EA's getter, without leaving its write behind
        static bool NleLocalNow(Autonomy a)
        {
            bool was = a.IsRunningLocalAutonomy;
            try { return a.ShouldRunLocalAutonomy; }
            finally { a.IsRunningLocalAutonomy = was; }
        }

        static bool NleDue(InteractionInstance ii)
        {
            InteractionTuning t = ii.InteractionObjectPair != null ? ii.InteractionObjectPair.Tuning : null;
            if (t == null || t.mTradeoff == null) return false;
            return NpcLoopExitCore.EaTimeoutDue(ii.Autonomous, (int)ii.GetPriority().Level, (int)InteractionPriorityLevel.Autonomous,
                t.mTradeoff.FunExit, t.mTradeoff.StressExit, SimClock.ElapsedTime(TimeUnit.Hours, ii.InteractionStartedAt),
                Autonomy.TimeoutForFunOrStressInteractions);
        }

        static void NleOnce(InteractionInstance ii, int slot)
        {
            if (sNleSeen.ContainsKey(ii)) return;
            if (sNleSeen.Count >= 256) sNleSeen.Clear();
            sNleSeen[ii] = true;
            PatchCounters()[slot]++;
        }

        // True when the flag was set to the current state for this UpdateLoop run (the hook puts `was` back).
        static bool NleBefore(InteractionInstance ii, out Autonomy a, out bool was)
        {
            a = null; was = false;
            Sim s = ii.InstanceActor;
            if (s == null || s.Autonomy == null || !s.Autonomy.IsRunningLocalAutonomy) return false;
            if (!NleDue(ii)) return false;
            int v = NpcLoopExitCore.Decide(true, true, HouseholdExempt(s) || IsPlayerSim(s), ShortcutOn("npcloopexit"));
            if (v == NpcLoopExitCore.kExempt) { NleOnce(ii, kNle + 2); return false; }
            if (v != NpcLoopExitCore.kRefresh) return false;
            a = s.Autonomy;
            was = a.IsRunningLocalAutonomy;
            bool now = a.ShouldRunLocalAutonomy;  // EA's getter writes the current state
            if (now) { NleOnce(ii, kNle + 1); return true; }
            PatchCounters()[kNle]++;
            return true;
        }

        public abstract class NleLoopHook : InteractionInstance
        {
            public void LoopHook()
            {
                Autonomy a = null;
                bool was = false, set = false;
                try { set = NleBefore(this, out a, out was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNle + 3]++; }
                if (!set) LoopOrig();
                else try { LoopOrig(); }
                finally { a.IsRunningLocalAutonomy = was; }
                LoopPace(InstanceActor);  // SimPace.cs
            }
            public void LoopHook_v036()  // the released body, for a Sim asleep in it (docs/1021)
            {
                Autonomy a = null;
                bool was = false, set = false;
                try { set = NleBefore(this, out a, out was); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kNle + 3]++; }
                if (!set) { LoopOrig(); return; }
                try { LoopOrig(); }
                finally { a.IsRunningLocalAutonomy = was; }
            }
            public void LoopOrig() { }  // receives InteractionInstance.UpdateLoop
        }

        // npcstallend's cut (NpcStallEnd.cs): why EA's own 3 h exit did not end this loop. Counts and returns the log suffix.
        static string NleWhy(Sim s, InteractionInstance head)
        {
            try
            {
                InteractionTuning t = head.InteractionObjectPair != null ? head.InteractionObjectPair.Tuning : null;
                bool has = t != null && t.mTradeoff != null;
                bool fun = has && t.mTradeoff.FunExit, stress = has && t.mTradeoff.StressExit;
                InteractionPriorityLevel prio = head.GetPriority().Level;
                double h = SimClock.ElapsedTime(TimeUnit.Hours, head.InteractionStartedAt);
                Autonomy a = s.Autonomy;
                bool flag = a != null && a.IsRunningLocalAutonomy, now = a != null && NleLocalNow(a);
                int why = NpcLoopExitCore.Why(has, head.Autonomous, (int)prio, (int)InteractionPriorityLevel.Autonomous, fun, stress,
                    h, Autonomy.TimeoutForFunOrStressInteractions, flag, now);
                PatchCounters()[kNle + 4 + why]++;
                return "; ea3h: prio " + prio + (head.Autonomous ? " autonomous" : "") + ", funexit " + (fun ? 1 : 0) + " stressexit " + (stress ? 1 : 0)
                    + ", " + h.ToString("0.0") + " h, localflag " + (flag ? 1 : 0) + " localnow " + (now ? 1 : 0) + " -> " + NpcLoopExitCore.WhyName(why);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNle + 11]++; return "; ea3h: ?"; }
        }
    }
}
