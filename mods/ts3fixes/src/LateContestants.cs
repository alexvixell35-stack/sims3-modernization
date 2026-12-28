using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two contests that reset a Sim because a contestant is late or gone (docs/2977).
    // eatlate (tuning kEatLate): an eating contest gives its Sims their table animation in its "get ready" moment. A Sim that is still on its way or
    // changing clothes in that moment comes to a contest that has begun, and its first step asks for the eating animation of a table it never
    // entered: a null reference, and the Sim is reset. It gets ready first now; if the contest is over, it leaves.
    // showstagegone (tuning kShowStageGone): the SimFest host picks the next contestant, walks to the stage and introduces that Sim. One that left the
    // world meanwhile has no queue any more, StartAutonomousShow throws and the host is reset. No show is started for such a Sim; EA's own
    // SimFestMonitorPerformance, already running, disqualifies a contestant without a queue and calls the next one.
    public static partial class Fixes
    {
        static FieldInfo sLcState, sLcPie, sLcPile, sLcSlot, sLcEntered, sLcLast;
        static int sLcLate, sLcOver, sLcGone;
        const int kLcActive = 3, kLcEnded = 4;  // EatingContestStand.ContestState

        static void ApplyLateContestants()
        {
            Patch(typeof(ShowStage), "StartAutonomousShow", typeof(ShowStageGoneHook), "StartHook", "StartOrig");
            Type stand = typeof(ShowStage).Assembly.GetType("Sims3.Gameplay.Objects.Miscellaneous.EatingContestStand");
            Type t = stand == null ? null : stand.GetNestedType("ParticipateInContest", BindingFlags.NonPublic | BindingFlags.Public);
            if (t != null)
            {
                sLcState = stand.GetField("CurrentContestState", kInstAll); sLcPie = stand.GetField("mIsPie", kInstAll);
                sLcPile = t.GetField("mFoodPile", kInstAll); sLcSlot = t.GetField("mFoodSlot", kInstAll);
                sLcEntered = t.GetField("mEnteredStateMachine", kInstAll); sLcLast = t.GetField("mLastContestState", kInstAll);
            }
            if (sLcState == null || sLcPie == null || sLcPile == null || sLcSlot == null || sLcEntered == null || sLcLast == null) { AppliedLog().Add("eatlate: ParticipateInContest's fields not found, off"); return; }
            Patch(t, "Loop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(EatLateHook), "LoopHook", "LoopOrig");
        }

        // EatingContestStand's SetIKSuffix
        static string LcSuffix(Slot s)
        {
            switch (s)
            {
                case Slot.ContainmentSlot_4: case Slot.ContainmentSlot_0: return "03";
                case Slot.ContainmentSlot_5: case Slot.ContainmentSlot_1: return "02";
                case Slot.ContainmentSlot_6: case Slot.ContainmentSlot_2: return "01";
                default: return "";
            }
        }

        public abstract class EatLateHook : InteractionInstance
        {
            public void LoopHook(StateMachineClient smc, LoopData d)
            {
                if (mCurrentStateMachine == null && ShortcutOn("eatlate"))
                {
                    object now = sLcState.GetValue(Target);
                    int state = Convert.ToInt32(now);
                    if (state == kLcActive)
                    {
                        bool pie = (bool)sLcPie.GetValue(Target);
                        sLcEntered.SetValue(this, true);
                        EnterStateMachine(pie ? "PieEatingContest" : "HotdogEatingContest", "Enter", "x");
                        SetActor("EatContestTable", Target);
                        SetActor(pie ? "piePlate" : "hotdogPlate", (IGameObject)sLcPile.GetValue(this));
                        SetParameter("IKSuffix", LcSuffix((Slot)sLcSlot.GetValue(this)));
                        AnimateSim("ReadyToEat");
                        DiagLine("eatlate: a Sim came to a contest that had begun and got ready, " + ++sLcLate);
                    }
                    else if (state == kLcEnded)
                    {
                        sLcLast.SetValue(this, now);
                        Sim actor = InstanceActor as Sim;
                        if (actor != null) actor.AddExitReason(ExitReason.Finished);
                        DiagLine("eatlate: a Sim came to a contest that was over and leaves, " + ++sLcOver);
                        return;
                    }
                }
                LoopOrig(smc, d);
            }
            public void LoopOrig(StateMachineClient smc, LoopData d) { } // receives EatingContestStand.ParticipateInContest.Loop's original header
        }

        public class ShowStageGoneHook
        {
            public void StartHook(Sim actor)
            {
                if (ShortcutOn("showstagegone") && (actor == null || actor.HasBeenDestroyed || actor.InteractionQueue == null))
                {
                    DiagLine("showstagegone: the next SimFest contestant left the world, no show started, " + ++sLcGone);
                    return;
                }
                StartOrig(actor);
            }
            public void StartOrig(Sim actor) { } // receives ShowStage.StartAutonomousShow's original header
        }
    }
}
