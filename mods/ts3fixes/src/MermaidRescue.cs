using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Mermaids in trouble in and out of the water (docs/7003). Four switches, all ON by default. No tuning value changes, no player order is
    // blocked or redirected. [verified, decompiled] each.
    //   mermaidnodrown    [59060-59062] an exhausted or fatigued mermaid gets Drowning in a pool and dies of it. EA lets swimming not tire her,
    //     and not drown her when she starves. She now gets no Drowning, and the Fatigued moodlet's timer does not kill her.
    //   rehydrateflag     [59063-59065] a helper marks a dehydrated mermaid as being helped before the water comes. If the helper is reset or
    //     deleted in between, the mark stays: nobody else may help her, and she cannot die or get up. The same with a frozen Sim who is being
    //     thawed. The mark is taken off when nobody is helping.
    //   skiswimstate      [59066-59068] waterskiing stops the swimming updates and turns the mermaid's tail off for that posture. When boarding
    //     the boat afterwards fails, the Sim stays in the sea like that: no swim style, no fatigue or skill, and a mermaid swims on legs.
    //   signalmermaidhome [59069-59071] Signal Mermaid brings her into the world first and only then looks for a spot and a route. When that
    //     fails, or she refuses the call, she stays at a random place. She goes home.
    // 59072-59079 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kMrsDrown = 59060, kMrsFlag = 59063, kMrsSki = 59066, kMrsSignal = 59069;
        const BindingFlags kMrsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sMrsDry = typeof(OccultMermaid).GetNestedType("Dehydrate", kMrsAll), sMrsWater = typeof(OccultMermaid).GetNestedType("Rehydrate", kMrsAll),
            sMrsIce = typeof(SimTemperature).GetNestedType("FreezeSolid", kMrsAll), sMrsThaw = typeof(SimTemperature).GetNestedType("ThawOut", kMrsAll);
        static readonly FieldInfo sMrsDryFlag = sMrsDry != null ? sMrsDry.GetField("IsBeingRehydrated", kMrsAll) : null;
        static readonly FieldInfo sMrsIceFlag = sMrsIce != null ? sMrsIce.GetField("IsBeingThawedOut", kMrsAll) : null;
        static readonly FieldInfo sMrsSwims = typeof(SwimmingInPool).GetField("mSwimUpdatesActive", kMrsAll);

        static bool MrsAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: a Sim marked as being helped with nobody helping.
        internal static bool MrsStuck(bool marked, bool helped) { return marked && !helped; }

        // Pure: a Sim left in the sea after a failed boarding with the swimming updates off.
        internal static bool MrsAdrift(bool swimsInSea, bool updates, bool skis) { return swimsInSea && !updates && !skis; }

        static bool MrsMermaid(BuffManager bm) { return bm != null && bm.Actor != null && bm.Actor.SimDescription != null && bm.Actor.SimDescription.IsMermaid; }

        static void ApplyMermaidRescue()
        {
            if (ShortcutOn("mermaidnodrown"))
            {
                Patch(typeof(BuffDrowning), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(MrsDrownHook), "ShouldHook", "ShouldOrig");
                Patch(typeof(BuffFatigued), "OnTimeout", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(Buff.OnTimeoutReasons) }, typeof(MrsTiredHook), "OutHook", "OutOrig");
            }
            if (ShortcutOn("rehydrateflag"))
            {
                Type[] loop = { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
                if (sMrsDryFlag == null || sMrsWater == null) AppliedLog().Add("rehydrateflag: not found: OccultMermaid.Dehydrate.IsBeingRehydrated / Rehydrate");
                else Patch(sMrsDry, "LoopDel", loop, typeof(MrsDryHook), "LoopHook", "LoopOrig");
                if (sMrsIceFlag == null || sMrsThaw == null) AppliedLog().Add("rehydrateflag: not found: SimTemperature.FreezeSolid.IsBeingThawedOut / ThawOut");
                else Patch(sMrsIce, "LoopDel", loop, typeof(MrsIceHook), "LoopHook", "LoopOrig");
            }
            if (ShortcutOn("skiswimstate"))
            {
                if (sMrsSwims == null) AppliedLog().Add("skiswimstate: not found: SwimmingInPool.mSwimUpdatesActive");
                else Patch(typeof(Boat.BoardBoat), "Run", Type.EmptyTypes, typeof(MrsBoardHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("signalmermaidhome"))
                Patch(typeof(OccultMermaid.SignalMermaid), "Run", Type.EmptyTypes, typeof(MrsSignalHook), "RunHook", "RunOrig");
        }

        public class MrsDrownHook
        {
            public bool ShouldHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                return ShouldOrig(bm, axisEffected, moodValue) && !(MrsMermaid(bm) && MrsAct("mermaidnodrown", kMrsDrown));
            }
            public bool ShouldOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; }
        }

        public class MrsTiredHook
        {
            // EA's body only kills a Sim that is swimming.
            public void OutHook(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason)
            {
                if (MrsMermaid(bm) && bm.Actor.Posture is SwimmingInPool && MrsAct("mermaidnodrown", kMrsDrown)) return;
                OutOrig(bm, bi, reason);
            }
            public void OutOrig(BuffManager bm, BuffInstance bi, Buff.OnTimeoutReasons reason) { }
        }

        // One pass of the lying or frozen Sim's own loop: a mark without a helper is taken off, whatever ended the helper.
        static void MrsUnmark(InteractionInstance i, FieldInfo mark, Type help)
        {
            try
            {
                if (!(bool)mark.GetValue(i)) return;
                Sim a = i.InstanceActor;
                bool helped = false;
                foreach (Sim s in a.LotCurrent.GetSims())
                    if (s != null && s.CurrentInteraction != null && s.CurrentInteraction.Target == a && help.IsInstanceOfType(s.CurrentInteraction)) { helped = true; break; }
                if (MrsStuck(true, helped) && MrsAct("rehydrateflag", kMrsFlag)) mark.SetValue(i, false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMrsFlag + 2]++; }
        }

        public class MrsDryHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                LoopOrig(smc, data);
                InteractionInstance i = (InteractionInstance)(object)this;
                if (!i.InstanceActor.HasExitReason(ExitReason.Finished)) MrsUnmark(i, sMrsDryFlag, sMrsWater);  // Finished: the water came
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        public class MrsIceHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                LoopOrig(smc, data);
                InteractionInstance i = (InteractionInstance)(object)this;
                if (!i.InstanceActor.HasExitReason(ExitReason.Finished)) MrsUnmark(i, sMrsIceFlag, sMrsThaw);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        // After Board Boat has ended, or from the forced repro.
        public static void MrsAfterBoarding(Sim a, bool skis)
        {
            try
            {
                SwimmingInPool p = a != null ? a.Posture as SwimmingInPool : null;
                if (p == null || !MrsAdrift(p.ContainerIsOcean, (bool)sMrsSwims.GetValue(p), skis) || !MrsAct("skiswimstate", kMrsSki)) return;
                p.mMermaidTailDisabled = false;
                if (p.CurrentStateMachine != null) p.CurrentStateMachine.SetParameter("IsWaterSkiing", false);
                p.StartSwimmingUpdates(true);  // EA's own start: swim style, skill, moodlets, tail
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMrsSki + 2]++; }
        }

        public class MrsBoardHook
        {
            public bool RunHook()
            {
                bool ok = RunOrig();
                Boat.BoardBoat i = (Boat.BoardBoat)(object)this;
                BoatSpeedBoat b = i.Target as BoatSpeedBoat;
                MrsAfterBoarding(i.Actor, b != null && b.WaterSkier == i.Actor);
                return ok;
            }
            public bool RunOrig() { return false; }
        }

        // After Signal Mermaid has ended, or from the forced repro: she was brought in for it and has nothing to do.
        public static void MrsAfterSignal(SimDescription d, bool wasHere, bool called)
        {
            try
            {
                Sim s = d != null && !wasHere ? d.CreatedSim : null;
                if (s == null || s.HasBeenDestroyed || IsPlayerSim(s) || (called && s.InteractionQueue.Count > 0) || !MrsAct("signalmermaidhome", kMrsSignal)) return;
                Sim.MakeSimGoHome(s, false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMrsSignal + 2]++; }
        }

        public class MrsSignalHook
        {
            public bool RunHook()
            {
                OccultMermaid.SignalMermaid i = (OccultMermaid.SignalMermaid)(object)this;
                OccultMermaid.SignalMermaid.Definition def = i.InteractionDefinition as OccultMermaid.SignalMermaid.Definition;
                SimDescription d = def != null ? def.mTargetSimDesc : i.GetSelectedObject() as SimDescription;
                bool here = d == null || d.CreatedSim != null;
                bool ok = RunOrig();
                MrsAfterSignal(d, here, ok);
                return ok;
            }
            public bool RunOrig() { return false; }
        }
    }
}
