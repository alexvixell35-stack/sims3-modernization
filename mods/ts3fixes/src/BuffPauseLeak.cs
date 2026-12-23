using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Shells;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // buffpauseleak (tuning kBuffPauseLeak, ON by default, restores EA intent; docs/2135).
    //
    // [verified, decompiled MartialArts.Meditate, Sphinx.Plead, BuffManager] Two interactions pause a buff's timer for
    // the time they run and unpause it in Run, after the loop:
    //   MartialArts.Meditate: PauseBuff(MeditativeFocus) ... DoLoop ... UnpauseBuff(MeditativeFocus)
    //   Sphinx.Plead:         PauseBuff(MummysCurse)     ... DoLoop ... UnpauseBuff(MummysCurse)
    // Neither Cleanup unpauses, and nothing else ever unpauses these two buffs. When Run does not reach the unpause (the
    // Sim is reset, an exception, or the game is saved mid-interaction and loaded: the paused flag is saved, the
    // interaction is not), the timer stays frozen for good: Meditative Focus never runs out, and the Mummy's Curse
    // countdown never moves again.
    // Fix: both Cleanups (they run on every exit of the interaction) unpause the buff when it is still paused, with EA's
    // UnpauseBuff. Only for an order that had started: EA also cleans up a second order that is cancelled while it waits in
    // the queue, and the running one still needs its pause. When a world has loaded, a Sim that holds one of the two buffs paused and is not running that
    // interaction gets it unpaused.
    // Not here: OnFire / Torched (ExtinguishSim) has the same shape and is covered by `fireputout` (another change).
    //
    // Counters: [28860] would (switch off), [28861] unpaused in Cleanup, [28862] unpaused at world load, [28863] errors.
    public static partial class Fixes
    {
        const int kBplWould = 28860, kBplCleanup = 28861, kBplLoad = 28862, kBplErrors = 28863;
        static readonly Type sBplMeditate = typeof(MartialArts).GetNestedType("Meditate", BindingFlags.NonPublic);
        static readonly Type sBplPlead = typeof(Sphinx).GetNestedType("Plead", BindingFlags.NonPublic);
        static bool sBplHooked;
        static int[] sBplC0;
        static int sBplStage;
        static bool sBplAdded;
        static Sim sBplActor;

        static void ApplyBuffPauseLeak()
        {
            if (!ShortcutOn("buffpauseleak")) return;
            if (sBplMeditate == null || sBplPlead == null)
            {
                AppliedLog().Add("buffpauseleak: not found: MartialArts.Meditate / Sphinx.Plead (EA's code stays)");
                return;
            }
            Patch(sBplMeditate, "Cleanup", Type.EmptyTypes, typeof(BplMeditateHook), "CleanHook", "CleanOrig");
            Patch(sBplPlead, "Cleanup", Type.EmptyTypes, typeof(BplPleadHook), "CleanHook", "CleanOrig");
            if (sBplHooked) return;
            sBplHooked = true;
            World.OnWorldLoadFinishedEventHandler += BplWorldLoaded;
        }

        // Pure (also used by the check): must the buff be unpaused?
        // Pure: may this order's Cleanup unpause? Only when it had started (EA notes the start time before Run).
        internal static bool BplMayClean(long startedTicks) { return startedTicks != 0; }

        internal static bool BplLeaked(bool hasBuff, bool paused, bool ownerRunning) { return hasBuff && paused && !ownerRunning; }

        static bool BplPaused(Sim sim, BuffNames buff)
        {
            if (sim == null || sim.HasBeenDestroyed || sim.BuffManager == null) return false;
            BuffInstance b = sim.BuffManager.GetElement(buff);
            return b != null && b.mTimeoutPaused;
        }

        // Unpauses `buff` on `sim` when it leaked. `slot` is the fixed counter of the caller.
        static bool BplUnpause(Sim sim, BuffNames buff, bool ownerRunning, int slot)
        {
            if (!BplLeaked(true, BplPaused(sim, buff), ownerRunning)) return false;
            if (!ShortcutOn("buffpauseleak")) { PatchCounters()[kBplWould]++; return false; }
            sim.BuffManager.UnpauseBuff(buff);
            PatchCounters()[slot]++;
            return true;
        }

        static void BplCleanup(object interaction, BuffNames buff)
        {
            try
            {
                InteractionInstance ii = interaction as InteractionInstance;
                if (ii != null && BplMayClean(ii.InteractionStartedAt.Ticks)) BplUnpause(ii.InstanceActor, buff, false, kBplCleanup);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBplErrors]++; }
        }

        // The load step for one Sim. Returns the number of buffs it unpaused.
        static int BplSweepSim(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return 0;
            InteractionInstance cur = sim.CurrentInteraction;
            Type t = cur == null ? null : cur.GetType();
            int n = 0;
            if (BplUnpause(sim, BuffNames.MeditativeFocus, t == sBplMeditate, kBplLoad)) n++;
            if (BplUnpause(sim, BuffNames.MummysCurse, t == sBplPlead, kBplLoad)) n++;
            return n;
        }

        static void BplWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) BplSweepSim(s);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBplErrors]++; }
        }

        // MartialArts.Meditate.Cleanup.
        public class BplMeditateHook
        {
            public void CleanHook() { BplCleanup(this, BuffNames.MeditativeFocus); CleanOrig(); }
            public void CleanOrig() { } // receives EA's Cleanup
        }

        // Sphinx.Plead.Cleanup.
        public class BplPleadHook
        {
            public void CleanHook() { BplCleanup(this, BuffNames.MummysCurse); CleanOrig(); }
            public void CleanOrig() { } // receives EA's Cleanup
        }

        // A Meditate order that waits and is cancelled: only its Cleanup runs. Its target is the Sim, Cleanup's hook needs no more.
        static void BplWaitingCancelled()
        {
            InteractionInstance waiting = (InteractionInstance)Activator.CreateInstance(sBplMeditate, true);
            waiting.InstanceActor = sBplActor;
            BplCleanup(waiting, BuffNames.MeditativeFocus);
        }

        static void BplForceEnd()
        {
            if (sBplActor != null && !sBplActor.HasBeenDestroyed && sBplActor.BuffManager != null)
            {
                if (BplPaused(sBplActor, BuffNames.MeditativeFocus)) sBplActor.BuffManager.UnpauseBuff(BuffNames.MeditativeFocus);
                if (sBplAdded) sBplActor.BuffManager.RemoveElement(BuffNames.MeditativeFocus);
            }
            sBplActor = null; sBplAdded = false; sBplStage = 0;
        }

        // BuffPauseLeakCheck run|result|setup|trigger|read|end.
        //   trigger first cleans up a Meditate order that never started (a waiting one that is cancelled): the timer must stay paused.
        //   setup / trigger / read: the forced repro (buffpauseleak-force). setup gives the active Sim Meditative Focus
        //     (EA's AddElementIgnoreDelay, when the Sim has none) and pauses it with EA's PauseBuff while no Meditate runs: the
        //     state after a reset or a load in mid-meditation; trigger runs the load step for that Sim; read: BROKEN =
        //     the timer is still paused, FIXED = running. A buff the step added is removed afterwards.
        public static object BuffPauseLeakCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("buffpauseleak");
            string sw = "switch " + (on ? "on" : "off");
            string counters = "would 28860=" + c[kBplWould] + ", cleanup 28861=" + c[kBplCleanup] + ", fixed 28862=" + c[kBplLoad] + ", errors 28863=" + c[kBplErrors];
            try
            {
                if (what == "result")
                {
                    string line = "buffpauseleak result (" + sw + "): " + counters;
                    DiagLine(line);
                    return line;
                }
                if (what == "run")
                {
                    bool rows = BplLeaked(true, true, false) && !BplLeaked(true, true, true) && !BplLeaked(true, false, false) && !BplLeaked(false, true, false) && !BplMayClean(0) && BplMayClean(1);
                    return "buffpauseleak check (" + sw + "): rows=" + rows + "; hooks=" + (EpSwapCount(typeof(BplMeditateHook)) + EpSwapCount(typeof(BplPleadHook))) + "/2; handlers="
                        + sBplHooked + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
                }
                if (what == "end") { BplForceEnd(); return "buffpauseleak force end: buff state put back"; }
                if (what == "setup")
                {
                    BplForceEnd();
                    // the active Sim first; when EA does not give him the moodlet (another moodlet blocks it, a robot), the next grown Sim
                    List<Sim> sims = new List<Sim>();
                    if (Sim.ActiveActor != null) sims.Add(Sim.ActiveActor);
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != Sim.ActiveActor) sims.Add(s);
                    int asked = 0;
                    foreach (Sim actor in sims)
                    {
                        if (actor == null || actor.HasBeenDestroyed || actor.BuffManager == null || !actor.IsHuman || !actor.SimDescription.YoungAdultOrAbove) continue;
                        if (actor.CurrentInteraction != null && actor.CurrentInteraction.GetType() == sBplMeditate) continue;
                        asked++;
                        sBplActor = actor;
                        if (!actor.BuffManager.HasElement(BuffNames.MeditativeFocus))
                        {
                            actor.BuffManager.AddElementIgnoreDelay(BuffNames.MeditativeFocus, int.MaxValue, Origin.FromMeditation);  // EA's data lets this moodlet begin ten minutes late; int.MaxValue: its own value
                            sBplAdded = true;
                        }
                        actor.BuffManager.PauseBuff(BuffNames.MeditativeFocus);
                        if (BplPaused(actor, BuffNames.MeditativeFocus)) break;
                        BplForceEnd();
                    }
                    if (sBplActor == null) return "buffpauseleak force setup failed: Meditative Focus could not be added and paused on any of " + asked + " Sims (World Adventures installed: " + GameUtils.IsInstalled(ProductVersion.EP1) + ")";
                    sBplC0 = (int[])c.Clone();
                    sBplStage = 1;
                    return "buffpauseleak force setup, " + sw + ": Meditative Focus paused on " + (sBplActor == Sim.ActiveActor ? "the active Sim" : "another Sim") + ", no Meditate running (as after a reset or a load)";
                }
                if (what == "trigger")
                {
                    if (sBplStage != 1) return "buffpauseleak force trigger refused: run setup first";
                    BplWaitingCancelled();
                    if (!BplPaused(sBplActor, BuffNames.MeditativeFocus)) { BplForceEnd(); return "buffpauseleak force trigger failed: a waiting order that was cancelled started the timer"; }
                    int n = BplSweepSim(sBplActor);
                    sBplStage = 2;
                    return "buffpauseleak force trigger, " + sw + ": load step: " + n + " buff timers unpaused";
                }
                if (what == "read")
                {
                    if (sBplStage != 2) return "buffpauseleak force read refused: run setup and trigger first";
                    bool has = sBplActor != null && sBplActor.BuffManager != null && sBplActor.BuffManager.HasElement(BuffNames.MeditativeFocus);
                    bool paused = BplPaused(sBplActor, BuffNames.MeditativeFocus);
                    int would = c[kBplWould] - sBplC0[kBplWould], fixedN = c[kBplLoad] - sBplC0[kBplLoad], err = c[kBplErrors] - sBplC0[kBplErrors];
                    string verdict = has && paused && would > 0 ? "BROKEN" : on && has && !paused && fixedN > 0 ? "FIXED" : "NOBUG";
                    BplForceEnd();
                    return "buffpauseleak force (" + sw + "): Meditative Focus timer " + (!has ? "gone" : paused ? "still paused" : "running") + "; deltas would 28860=" + would
                        + ", fixed 28862=" + fixedN + ", errors 28863=" + err + "; verdict: " + verdict;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kBplErrors]++; return "buffpauseleak " + what + " error " + e.GetType().Name + ": " + e.Message; }
            return "buffpauseleak <run|result|setup|trigger|read|end>";
        }
    }
}
