using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/993 (night 2026-12-05 soak leads 1 and 2). All switches are off by default.
    //
    // whackwatchnull (EA bug fix; every Sim, it is a crash guard). [verified, decompiled] WhackASupernatural.Watch.Run:
    //     while (Target.OwnerSim != null) {
    //         flag = DoTimedLoop(1f, ExitReason.Default);
    //         if (!flag || Actor.HasExitReason() || Target.OwnerSim.HasExitReason()) break;
    //         ...
    // DoTimedLoop waits one sim second. When the player at the machine stops in that second (ClearOwner), the second
    // OwnerSim read is null and the watcher's Run throws NullReferenceException: script error, the watcher is reset
    // (MF soak 2026-12-05, an NPC watching at a lounge). EA's own answer to "no owner" is the loop condition: leave the
    // loop and return flag, which is true at that point (the throw is only reached with flag true and no exit reason on
    // the watcher). Fix: that one exception, when the machine really has no owner Sim, ends Run with true. Any other
    // exception, and a NullReferenceException while an owner is still there, is rethrown unchanged.
    // No household variant: without the switch a household watcher gets the same script error and reset; with it the
    // interaction ends as EA's loop ends it one check earlier. Nothing else about the interaction changes.
    // Counters: [7320] ended as EA's loop end (on), [7321] the same thrown with the switch off, [7322] errors.
    //
    // horsejumploop / horsejumploophh (EA bug fix: unbounded re-entry, StackOverflowException, rider reset).
    // [verified, decompiled + stack] HorseJump.Jump.Cleanup:
    //     if (Actor.ExitReason == ExitReason.Finished && horseJump.IsCavaletti
    //         && !Actor.InteractionQueue.HasInteractionOfType(InteractionDefinition) && !fatigue buff)
    //         Actor.InteractionQueue.PushAsContinuation(Singleton, <a free cavaletti>, CancellableByPlayer, GetPriority(), MustRun);
    // "A cavaletti jump finished: jump the next one." But Actor.ExitReason is the Sim's exit reason, not this
    // instance's, and Cleanup also runs for an instance that never ran, when the queue removes it. Soak 2026-12-05
    // (Equestrian Regional Training Grounds, ScriptError 52A71621, 64 frames): the rider's Mount pushes a social
    // interaction; InteractionQueue.InsertInteraction > RemoveLowerPriorityInteractions cancels a queued Jump; its Cleanup
    // sees the stale Finished and no Jump in the queue (it was just taken out), so it pushes a new Jump; that insert
    // runs RemoveLowerPriorityInteractions again, which removes the new Jump at once (the social interaction outranks
    // it); its Cleanup pushes the next one, and so on: 14 frames a round, no end but the interpreter's frame limit
    // (so [Interp] Depth128 only doubles the rounds).
    // Fix: an instance whose Run never claimed its jump (mClaimedJump false: Run sets it, a failed Run clears it, a
    // good Run leaves it for Cleanup) and that holds no route callback takes EA's Cleanup without the continuation,
    // which for such an instance is exactly base.Cleanup(). An instance that jumped is untouched, so the chain of
    // cavaletti jumps EA meant still runs.
    // horsejumploophh: the same for a household or selected rider. Split because it changes what a player sees: a queued
    // jump removed from the queue no longer comes back as a new one.
    // Counters: [7330] continuations skipped, [7331] seen but left to EA (switch off, or a household rider without
    // horsejumploophh), [7332] errors.
    //
    // errfirstlog (diagnostics only; changes no game state). ScriptProxy.OnScriptError is where every script error of a
    // task arrives before ErrorTrap (or EA's window) sees it. On a deep stack ErrorTrap's own report runs out of
    // interpreter frames and reports that StackOverflowException instead of the error it was given, so the first error
    // was never logged (docs/130 §11, docs/handoff/v033-gate-fails-1203.md: the laundry one-shot SetLogic error). With the
    // switch on, the hook stores type and message of the exception (and of its InnerException) before the handler runs,
    // and sends the stored lines to ts3native.log after it returned ("errfirst: #n ..."). The note is kept small: it
    // needs 3 frames (GetType, FullName, Message); when even those do not fit, the catch counts it and the handler runs
    // as before. At most kEfMax lines a session.
    // Counters: [7325] errors seen (on), [7326] lines sent, [7327] not stored (cap, or the note threw), [7328] send failed
    // (kept for the next error or the check's result).
    public static partial class Fixes
    {
        static string sWwMissing = "";

        static void ApplyStab1205()
        {
            MethodInfo run = typeof(WhackASupernatural.Watch).GetMethod("Run", kInstAll, null, Type.EmptyTypes, null);
            sWwMissing = run == null ? "WhackASupernatural.Watch.Run" : "";
            if (sWwMissing.Length > 0) AppliedLog().Add("whackwatchnull: not found: " + sWwMissing);
            else Patch(typeof(WhackASupernatural.Watch), "Run", Type.EmptyTypes, typeof(WwWatchHook), "RunHook", "RunOrig");
            ApplyHorseJumpLoop();
        }

        // EA's private OwnerSim: Owner?.CreatedSim (Owner is public and does the SimDescription lookup)
        static bool WwOwnerGone(object watch)
        {
            InteractionInstance ii = watch as InteractionInstance;
            WhackASupernatural m = ii != null ? ii.Target as WhackASupernatural : null;
            if (m == null) return false;
            SimDescription sd = m.Owner;
            return sd == null || sd.CreatedSim == null;
        }

        // True = the owner is gone and the switch is on. A method of its own: a try inside the hook's catch would make its `throw;` raise ExecutionEngineException (docs/8100).
        static bool WwSwallow(object watch)
        {
            try
            {
                if (!WwOwnerGone(watch)) return false;
                bool act = Stab1205Core.WwAbsorb(ShortcutOn("whackwatchnull"), true, true);
                PatchCounters()[act ? 7320 : 7321]++;
                return act;
            }
            catch (Exception) { PatchCounters()[7322]++; return false; }
        }

        public class WwWatchHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    if (!WwSwallow(this)) throw;
                    return true;
                }
            }
            // RunHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool RunHook_v036()
            {
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    bool gone = false;
                    try { gone = WwOwnerGone(this); } catch (Exception) { PatchCounters()[7322]++; }
                    if (!gone) throw;
                    if (!Stab1205Core.WwAbsorb(ShortcutOn("whackwatchnull"), true, gone)) { PatchCounters()[7321]++; throw; }
                    PatchCounters()[7320]++;
                    return true;
                }
            }
            public bool RunOrig() { return false; } // receives WhackASupernatural.Watch.Run's original body
        }

        // ---- horsejumploop ----------------------------------------------------------------------------------------------
        static readonly FieldInfo sHjClaimed = typeof(HorseJump.Jump).GetField("mClaimedJump", kInstAll);
        static readonly FieldInfo sHjRoute = typeof(HorseJump.Jump).GetField("mActiveRoute", kInstAll);
        static string sHjMissing = "";

        static void ApplyHorseJumpLoop()
        {
            sHjMissing = ((sHjClaimed == null || sHjClaimed.FieldType != typeof(bool) ? "HorseJump.Jump.mClaimedJump " : "")
                + (sHjRoute == null ? "HorseJump.Jump.mActiveRoute " : "")
                + (typeof(HorseJump.Jump).GetMethod("Cleanup", kInstAll, null, Type.EmptyTypes, null) == null ? "HorseJump.Jump.Cleanup" : "")).Trim();
            if (sHjMissing.Length > 0) { AppliedLog().Add("horsejumploop: not found: " + sHjMissing); return; }
            Patch(typeof(HorseJump.Jump), "Cleanup", Type.EmptyTypes, typeof(HjJumpHook), "CleanupHook", "CleanupOrig");
        }

        // EA's condition for the continuation (Jump.Cleanup), read-only
        static bool HjWouldPush(InteractionInstance ii)
        {
            Sim a = ii.InstanceActor;
            HorseJump j = ii.Target as HorseJump;
            if (a == null || j == null || a.InteractionQueue == null || a.BuffManager == null) return false;
            return a.ExitReason == ExitReason.Finished && j.IsCavaletti && !a.InteractionQueue.HasInteractionOfType(ii.InteractionDefinition)
                && !a.BuffManager.HasElement(Sims3.Gameplay.ActorSystems.BuffNames.PetSkillFatigue);
        }

        // The class only gives the hook the non-virtual base.Cleanup() call EA's own Cleanup ends with; at run time `this`
        // is a HorseJump.Jump.
        public class HjJumpHook : MountedInteraction
        {
            public void CleanupHook()
            {
                bool skip = false;
                try
                {
                    bool claimed = (bool)sHjClaimed.GetValue(this), route = sHjRoute.GetValue(this) != null;
                    if (Stab1205Core.HjSkip(true, claimed, route, !claimed && !route && HjWouldPush(this)))
                    {
                        bool on = ShortcutOn("horsejumploop");  // docs/1024: crash guard for every Sim
                        if (on) { skip = true; PatchCounters()[7330]++; }
                        else PatchCounters()[7331]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { skip = false; PatchCounters()[7332]++; }
                if (skip) { base.Cleanup(); return; }  // EA's Cleanup of a Jump that claimed nothing, minus the continuation
                CleanupOrig();
            }
            public void CleanupOrig() { } // receives HorseJump.Jump.Cleanup's original body
        }

        // ---- errfirstlog ------------------------------------------------------------------------------------------------
        const int kEfMax = 32;
        static readonly string[] sEfLines = new string[kEfMax];
        static int sEfStored, sEfSent;

        // Called by ErrorTrapLoopHook.ErrHook before the handler. No allocation beyond the strings; every failure is counted.
        static void ErrFirstNote(ScriptCore.ScriptProxy p, Exception e)
        {
            int[] c = PatchCounters();
            c[7325]++;
            if (e == null || sEfStored >= kEfMax) { c[7327]++; return; }
            try
            {
                Exception inner = e.InnerException;
                object t = p != null ? (object)p.Target : null;
                sEfLines[sEfStored] = Stab1205Core.EfLine(sEfStored + 1, e.GetType().FullName, e.Message,
                    inner != null ? inner.GetType().FullName : null, inner != null ? inner.Message : null,
                    t != null ? t.GetType().FullName : null);
                sEfStored++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[7327]++; }
        }

        // Called after the handler returned (and by the check): sends what is stored and not sent yet.
        static void ErrFirstFlush()
        {
            try
            {
                while (sEfSent < sEfStored)
                {
                    if (!DiagLine(sEfLines[sEfSent])) { PatchCounters()[7328]++; return; }
                    sEfSent++;
                    PatchCounters()[7326]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[7328]++; }
        }

        // world quit (Instantiator): the check's forced-case Sim and machine, and the stored first-error lines of the world that ended
        public static void Stab1205WorldQuit() { sWwMachine = null; sWwWatcher = null; Array.Clear(sEfLines, 0, sEfLines.Length); sEfStored = 0; sEfSent = 0; }

        // ---- checks (harness) -------------------------------------------------------------------------------------------
        // WhackWatchNullCheck run: the fix's decision with controls (read-only).
        //   prep: a free machine gets an NPC as its player (owner field only, nobody plays) and another NPC is told to watch.
        //   clear: the owner is cleared while the watcher is in the loop: within one sim second the watcher's Run reads the
        //   null owner (off: [7321] +1 and a script error; on: [7320] +1 and the interaction ends).
        //   result: counters and the forced case's state.
        static WhackASupernatural sWwMachine;
        static Sim sWwWatcher;
        static string sWwForced = "forced case: not run";

        public static object WhackWatchNullCheck(string what)
        {
            string counters = B582Counters("whackwatchnull", 7320, new[] { "ended as EA's loop end", "thrown with switch off", "errors" }, sWwMissing);
            if (what == "result") return counters + "; " + sWwForced + WwState();
            bool on = ShortcutOn("whackwatchnull");
            if (what == "run")
            {
                bool fixedNow = Stab1205Core.WwAbsorb(on, true, true);
                bool ctlOwner = !Stab1205Core.WwAbsorb(on, true, false), ctlOther = !Stab1205Core.WwAbsorb(on, false, true);
                return B582Line("whackwatchnull", on, "owner gone after the wait ends Watch like EA's loop condition", fixedNow,
                    "owner still there rethrown=" + ctlOwner + ", other exception rethrown=" + ctlOther, ctlOwner && ctlOther, sWwMissing, counters);
            }
            FieldInfo id = typeof(WhackASupernatural).GetField("mSimDescId", kInstAll), owner = typeof(WhackASupernatural).GetField("mOwner", kInstAll);
            if (id == null || owner == null) return "whackwatchnull: WhackASupernatural.mSimDescId / mOwner not found (N/A)";
            if (what == "prep")
            {
                sWwMachine = null;
                sWwWatcher = null;
                foreach (WhackASupernatural m in Sims3.Gameplay.Queries.GetObjects<WhackASupernatural>())
                {
                    if (m == null || m.HasBeenDestroyed || m.InUse || m.Owner != null || m.LotCurrent == null) continue;
                    Sim player = null, watcher = null;
                    foreach (Sim s in m.LotCurrent.GetSims())
                    {
                        if (s == null || s.HasBeenDestroyed || IsPlayerSim(s) || !s.SimDescription.TeenOrAbove || !s.SimDescription.IsHuman) continue;
                        if (player == null) player = s; else if (watcher == null) watcher = s;
                    }
                    if (watcher == null) continue;
                    owner.SetValue(m, null);
                    id.SetValue(m, player.SimDescription.SimDescriptionId);
                    InteractionInstance ii = WhackASupernatural.Watch.Singleton.CreateInstance(m, watcher,
                        new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (ii == null || !watcher.InteractionQueue.AddNext(ii)) { owner.SetValue(m, null); id.SetValue(m, 0UL); continue; }
                    sWwMachine = m;
                    sWwWatcher = watcher;
                    return sWwForced = "forced case: prepared, player " + player.FullName + ", watcher " + watcher.FullName + " on " + m.LotCurrent.Name
                        + "; call clear when the watcher watches";
                }
                return sWwForced = "forced case: no free machine with two NPC teens or older on its lot (N/A)";
            }
            if (what != "clear") return "whackwatchnull <run|prep|clear|result>";
            if (sWwMachine == null || sWwWatcher == null) return "prep first";
            bool watching = sWwWatcher.CurrentInteraction is WhackASupernatural.Watch;
            int[] c = PatchCounters();
            owner.SetValue(sWwMachine, null);
            id.SetValue(sWwMachine, 0UL);
            return sWwForced = "forced case: owner cleared, switch " + (on ? "on" : "off") + ", watcher was " + (watching ? "watching" : "not watching yet (N/A)")
                + ", before 7320=" + c[7320] + " 7321=" + c[7321];
        }

        static string WwState()
        {
            if (sWwWatcher == null) return "";
            try
            {
                InteractionInstance cur = sWwWatcher.HasBeenDestroyed ? null : sWwWatcher.CurrentInteraction;
                return "; watcher now: " + (sWwWatcher.HasBeenDestroyed ? "destroyed" : cur == null ? "no interaction" : cur.GetType().FullName);
            }
            catch (Exception) { return "; watcher state not readable"; }
        }

        // HorseJumpLoopCheck run: the fix's decision with controls (read-only). result: counters and members found.
        public static object HorseJumpLoopCheck(string what)
        {
            string counters = B582Counters("horsejumploop", 7330, new[] { "continuations skipped", "left to EA", "errors" }, sHjMissing);
            if (what == "result") return counters;
            if (what != "run") return "horsejumploop <run|result>";
            bool on = ShortcutOn("horsejumploop");
            bool fixedNow = Stab1205Core.HjSkip(on, false, false, true);
            bool ctlJumped = !Stab1205Core.HjSkip(on, true, false, true), ctlRoute = !Stab1205Core.HjSkip(on, false, true, true), ctlNoPush = !Stab1205Core.HjSkip(on, false, false, false);
            return B582Line("horsejumploop", on, "a Jump that never ran is cleaned up without the next-jump continuation", fixedNow,
                "a Jump that jumped keeps EA's Cleanup=" + ctlJumped + ", route callback held keeps EA's=" + ctlRoute + ", nothing to push keeps EA's=" + ctlNoPush,
                ctlJumped && ctlRoute && ctlNoPush, sHjMissing, counters);
        }

        // ErrFirstCheck run: a throwaway exception goes through the note and the send (no task, no handler involved).
        //   on: stored and sent (FIXED); off: the hook calls neither, shown as BROKEN. result: counters and the stored lines.
        public static object ErrFirstCheck(string what)
        {
            string counters = B582Counters("errfirstlog", 7325, new[] { "errors seen", "lines sent", "not stored", "send failed" }, "");
            if (what == "result")
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder(counters + "; stored " + sEfStored + ", sent " + sEfSent);
                for (int i = 0; i < sEfStored; i++) b.Append(" | ").Append(sEfLines[i]);
                return b.ToString();
            }
            if (what != "run") return "errfirstlog <run|result>";
            bool on = ShortcutOn("errfirstlog");
            int stored = sEfStored, sent = sEfSent;
            if (on)
            {
                ErrFirstNote(null, new InvalidOperationException("errfirstlog check", new ArgumentException("inner of the check")));
                ErrFirstFlush();
            }
            bool noted = sEfStored == stored + 1 && sEfLines[stored] != null && sEfLines[stored].Contains("InvalidOperationException: errfirstlog check <- System.ArgumentException");
            bool full = stored >= kEfMax;
            return B582Line("errfirstlog", on, "first error noted before the handler", noted || (on && full),
                "sent to ts3native.log=" + (sEfSent > sent) + " (false without ts3native), ring full=" + full, true, "", counters);
        }
    }
}
