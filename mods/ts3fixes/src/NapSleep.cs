using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Naps on a lounge chair and in a rocking chair (docs/12314). Two switches: loungenapsleep ON, rocknapdone OFF by default. No tuning value changes.
    // [verified, decompiled]
    //
    //   loungenapsleep  [116733-116738] the napping Sim counts as asleep, as on a sofa, bed, beach towel and pool lounger:
    //                   would / marked / errors / taken back at the end of the nap / taken back in Cleanup / kept out of a save
    //   rocknapdone     [116739-116741] a broken-off rocking chair nap gives no moodlet and fulfils no wish: would / fixed / errors
    //
    // The mark has no owner in EA's code, so every end has to take it back: the nap's own body after its loop, and Cleanup, which
    // the queue calls for each order that ends (done, cancelled, reset, Sim taken out of the world). Both do it with the switch
    // off too. A save never holds the mark: with ts3fixes removed nothing would take it back. After a load NapLoop sets it again.
    public static partial class Fixes
    {
        const int kNpsMark = 116733, kNpsDone = 116739;
        const BindingFlags kNpsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sNpsLounge = typeof(ChairLounge).GetNestedType("Nap", kNpsAll), sNpsRock = typeof(RockingChair).GetNestedType("Nap", kNpsAll);
        static readonly MethodInfo sNpsLoungeLoop = sNpsLounge == null ? null : sNpsLounge.GetMethod("NapLoop", kNpsAll);
        static readonly MethodInfo sNpsRockLoop = sNpsRock == null ? null : sNpsRock.GetMethod("NapLoop", kNpsAll);
        static readonly FieldInfo sNpsFlag = typeof(Sim).GetField("mIsSleeping", kNpsAll);
        static readonly List<InteractionInstance> sNpsSaved = new List<InteractionInstance>();  // only filled while a save is written
        static bool sNpsEnds;  // the hook on Cleanup is in: without it no nap is marked

        // After ApplyCleanupVfx, whose hook on InteractionInstance.Cleanup calls NpsEnd.
        static void ApplyNapSleep()
        {
            if (sNpsLoungeLoop == null || sNpsRockLoop == null || sNpsFlag == null) { AppliedLog().Add("loungenapsleep: not found: a Nap class, NapLoop or Sim.mIsSleeping"); return; }
            Patch(sNpsLounge, "Run", Type.EmptyTypes, typeof(NpsLoungeHook), "RunHook", "RunOrig");
            Patch(sNpsLounge, "NapLoop", typeof(NpsLoungeLoopHook), "LoopHook", "LoopOrig");
            Patch(sNpsRock, "Run", Type.EmptyTypes, typeof(NpsRockHook), "RunHook", "RunOrig");
            Patch(sNpsRock, "NapLoop", typeof(NpsRockLoopHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal static bool NpsShouldMark(bool on, bool started, bool asleep) { return on && started && !asleep; }
        internal static bool NpsShouldClear(bool ourNap, bool started, bool asleep) { return ourNap && started && asleep; }
        internal static bool NpsReward(bool on, bool finished) { return finished || !on; }

        // ---- loungenapsleep ----------------------------------------------------------------------------------------------------

        static bool NpsIsNap(InteractionInstance i)
        {
            if (i == null) return false;
            Type t = i.GetType();
            return t == sNpsLounge || t == sNpsRock;
        }

        static bool NpsOn() { return sNpsEnds && ShortcutOn("loungenapsleep"); }

        // The sofa's two lines before the loop
        static void NpsAsleep(Sim a)
        {
            a.SetIsSleeping(true);
            LightGameObject.AutoLightsOff(a);
            PatchCounters()[kNpsMark + 1]++;
        }

        // The sofa's two lines after the loop. Asks the Sim, not the switch: it may have been turned off during the nap.
        static void NpsAwake(Sim a)
        {
            if (!a.IsSleeping) return;
            a.SetIsSleeping(false);
            LightGameObject.AutoLightsOn(a);
            PatchCounters()[kNpsMark + 3]++;
        }

        // From the hook on InteractionInstance.Cleanup, before EA's body, as in the Cleanup of the sofa nap and the pool lounger nap.
        static void NpsEnd(InteractionInstance i)
        {
            if (!NpsIsNap(i)) return;
            try
            {
                Sim a = i.InstanceActor;
                if (a == null || !NpsShouldClear(true, i.StandardEntryCalled, a.IsSleeping)) return;
                try { a.SetIsSleeping(false); }
                finally { sNpsFlag.SetValue(a, false); }  // whatever a listener of the wake-up event does
                PatchCounters()[kNpsMark + 4]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNpsMark + 2]++; }
        }

        // In the loop: marks a nap that began before the switch was on, or whose mark was kept out of the save.
        static void NpsLoop(InteractionInstance i)
        {
            try
            {
                Sim a = i.InstanceActor;
                if (a != null && NpsShouldMark(NpsOn(), i.StandardEntryCalled, a.IsSleeping)) NpsAsleep(a);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNpsMark + 2]++; }
        }

        // Around EA's save calls (CloudedBorn.cs). The field is set directly: the Sim does not wake up, no event, no speed change.
        static void NpsBeforeSave()
        {
            sNpsSaved.Clear();
            if (sNpsFlag == null) return;
            try
            {
                foreach (Sim s in new List<Sim>(LotManager.Actors))
                {
                    InteractionInstance i = s == null || s.HasBeenDestroyed || !s.IsSleeping ? null : s.CurrentInteraction;
                    if (!NpsIsNap(i)) continue;
                    sNpsFlag.SetValue(s, false);
                    sNpsSaved.Add(i);
                    PatchCounters()[kNpsMark + 5]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNpsMark + 2]++; }
        }

        // A nap that ended meanwhile stays unmarked. One that is still the current order has its Cleanup ahead of it.
        static void NpsAfterSave()
        {
            try
            {
                foreach (InteractionInstance i in sNpsSaved)
                {
                    Sim a = i.InstanceActor;
                    if (a != null && !a.HasBeenDestroyed && a.CurrentInteraction == i) sNpsFlag.SetValue(a, true);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNpsMark + 2]++; }
            finally { sNpsSaved.Clear(); }
        }

        static void NpsWould(InteractionInstance i)
        {
            if (i.StandardEntryCalled) PatchCounters()[kNpsMark]++;
        }

        public abstract class NpsLoungeHook : Interaction<Sim, ChairLounge>
        {
            // EA's body with the sofa's lines around the loop
            public bool RunHook()
            {
                if (!NpsOn())
                {
                    bool r = RunOrig();
                    NpsWould(this);
                    return r;
                }
                StandardEntry(false);
                LotManager.TurnOffDisturbingElectronics(Actor.LotCurrent, Actor.RoomId);
                Actor.Posture.CurrentStateMachine.RequestState("x", "Loop Nap");
                BeginCommodityUpdates();
                Actor.LookAtManager.DisableLookAts();
                NpsAsleep(Actor);
                StartStages();
                bool done = DoLoop(ExitReason.Default, (InsideLoopFunction)Bind(typeof(InsideLoopFunction), this, sNpsLoungeLoop), null);
                NpsAwake(Actor);
                Actor.LookAtManager.EnableLookAts();
                EndCommodityUpdates(done);
                if (done) Actor.BuffManager.AddElement(BuffNames.HadANiceNap, Origin.FromNapping);
                Actor.Posture.CurrentStateMachine.RequestState("x", "Loop Relax");
                StandardExit(false, false);
                return done;
            }
            public bool RunOrig() { return false; }
        }

        // ---- both switches: the rocking chair ----------------------------------------------------------------------------------

        public abstract class NpsRockHook : Interaction<Sim, RockingChair>
        {
            // EA's body with the sofa's lines around the loop, and the moodlet and the event only for a finished nap
            public bool RunHook()
            {
                bool sleep = NpsOn(), only = ShortcutOn("rocknapdone");
                if (!sleep && !only)
                {
                    bool r = RunOrig();
                    NpsWould(this);
                    if (!r && StandardEntryCalled) PatchCounters()[kNpsDone]++;
                    return r;
                }
                StandardEntry(false);
                LotManager.TurnOffDisturbingElectronics(Actor.LotCurrent, Actor.RoomId);
                Actor.Posture.CurrentStateMachine.RequestState("x", "Nap Loop");
                BeginCommodityUpdates();
                Actor.LookAtManager.DisableLookAts();
                if (sleep) NpsAsleep(Actor);
                else NpsWould(this);
                StartStages();
                bool done = DoLoop(ExitReason.Default, (InsideLoopFunction)Bind(typeof(InsideLoopFunction), this, sNpsRockLoop), null);
                NpsAwake(Actor);
                Actor.LookAtManager.EnableLookAts();
                EndCommodityUpdates(done);
                Actor.Posture.CurrentStateMachine.RequestState("x", "Rock Loop");
                StandardExit(false, false);
                if (!done) PatchCounters()[only ? kNpsDone + 1 : kNpsDone]++;
                if (NpsReward(only, done))
                {
                    Actor.BuffManager.AddElement(BuffNames.RockedAsleep, Origin.FromNappingInARockingChair);
                    EventTracker.SendEvent(EventTypeId.kNapInRockingChair, Actor, Target);
                }
                return done;
            }
            public bool RunOrig() { return false; }
        }

        public class NpsLoungeLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data) { NpsLoop((InteractionInstance)(object)this); LoopOrig(smc, data); }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        public class NpsRockLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data) { NpsLoop((InteractionInstance)(object)this); LoopOrig(smc, data); }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }
    }
}
