using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.ShelvesStorage;
using Sims3.Gameplay.Objects.Toys;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Things an interrupted interaction leaves behind (docs/6502), all ON by default (EA bug fixes). [verified, decompiled] each.
    //
    // trueformbind (kTrueFormBind): a fairy's true form is a glowing prop and an effect on her OccultFairy. AttachTrueFairyFormToAnimation
    //   returns early while both still exist, before SetActor / SetEffectActor on the new state machine, so the action plays without
    //   the fairy. The prop is left behind when FairyHouse.GetIn, Sim.FairyWerewolfPlayTag or TrainSet.FairyRideTrain is reset
    //   mid-way (their Cleanup never calls CleanupFairyTrueFormFx; Frolic, Bite Strength and the Claw Machine do), and
    //   RepairableComponent.FairyRepair holds its own prop only in a local. Fix: those Cleanups remove the prop, and a prop met by
    //   another state machine is removed so EA makes and binds a new one. The one real reuse stays EA's: leaving the fairy house
    //   on the posture's own machine. Counters [54030] would, [54031] fixed, [54032] errors.
    // uniformhelper (kUniformHelper): PutOnUniform.StaticRun of the Dresser (also used by WearSpecialUniform) and of the fairy house
    //   takes its SwitchOutfitHelper parameter by value, so the interaction's field stays null and Cleanup has nothing to dispose. A
    //   Sim that cannot reach the dresser, or is cancelled on the way, keeps the uniform as its pending outfit
    //   (Sim.IsOutfitPending), which blocks transformation moodlets until the next change. Fix: after StaticRun the helper it started
    //   and did not use is disposed, as EA's Cleanup means to. Counters [54033] would, [54034] fixed, [54035] errors. 54036-54049 spare.
    public static partial class Fixes
    {
        const int kTfbWould = 54030, kTfbFixed = 54031, kTfbErrors = 54032;
        const int kUnhWould = 54033, kUnhFixed = 54034, kUnhErrors = 54035;
        static readonly FieldInfo sTfbFx = typeof(OccultFairy).GetField("mVfxTrueFairyForm", kInstAll);
        static readonly FieldInfo sTfbSim = typeof(OccultFairy).GetField("mOwningSim", kInstAll);
        // mActorFairy of each interaction: set right before it attaches the true form
        static readonly FieldInfo sTfbGetIn = typeof(FairyHouse).GetNestedType("GetIn", BindingFlags.Public | BindingFlags.NonPublic).GetField("mActorFairy", kInstAll);
        static readonly FieldInfo sTfbTag = typeof(Sim.FairyWerewolfPlayTag).GetField("mActorFairy", kInstAll);
        static readonly FieldInfo sTfbTrain = typeof(TrainSet.FairyRideTrain).GetField("mActorFairy", kInstAll);

        static void ApplyFairyForms()
        {
            const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
            if (ShortcutOn("trueformbind"))
            {
                if (sTfbFx == null || sTfbSim == null || sTfbGetIn == null || sTfbTag == null || sTfbTrain == null) AppliedLog().Add("trueformbind: not found: OccultFairy or mActorFairy fields");
                else
                {
                    Patch(typeof(OccultFairy), "AttachTrueFairyFormToAnimation", new Type[] { typeof(StateMachineClient), typeof(string), typeof(string) }, typeof(TfbAttachHook), "AttachHook", "AttachOrig");
                    Patch(typeof(FairyHouse).GetNestedType("GetIn", nb), "Cleanup", Type.EmptyTypes, typeof(TfbGetInHook), "CleanupHook", "CleanupOrig");
                    Patch(typeof(Sim.FairyWerewolfPlayTag), "Cleanup", Type.EmptyTypes, typeof(TfbTagHook), "CleanupHook", "CleanupOrig");
                    Patch(typeof(TrainSet.FairyRideTrain), "Cleanup", Type.EmptyTypes, typeof(TfbTrainHook), "CleanupHook", "CleanupOrig");
                    Patch(typeof(RepairableComponent).GetNestedType("FairyRepair", nb), "Cleanup", Type.EmptyTypes, typeof(TfbRepairHook), "CleanupHook", "CleanupOrig");
                }
            }
            if (ShortcutOn("uniformhelper"))
            {
                Patch(typeof(Dresser).GetNestedType("PutOnUniform", nb), "StaticRun", new Type[] { typeof(Sim), typeof(ResourceKey), typeof(InteractionInstance), typeof(Sim.SwitchOutfitHelper), typeof(Dresser) },
                    typeof(UnhDresserHook), "RunHook", "RunOrig");
                Patch(typeof(FairyHouse).GetNestedType("PutOnUniform", nb), "StaticRun", new Type[] { typeof(Sim), typeof(ResourceKey), typeof(InteractionInstance), typeof(Sim.SwitchOutfitHelper), typeof(FairyHouse) },
                    typeof(UnhHouseHook), "RunHook", "RunOrig");
            }
        }

        // Pure (also used by the check): is the existing prop left over from another action?
        internal static bool TfbStale(bool prop, bool inHouse, bool ownMachine) { return prop && !(inHouse && ownMachine); }

        // Pure: did StaticRun leave a change it started and never made?
        internal static bool UnhLeft(bool active, bool same, bool willChange) { return active && !same && willChange; }

        // After the Cleanup of an interaction that attached the true form (mActorFairy set: one that never got that far must not touch
        // the form of the action the fairy is in now): nothing may be left unless she is in the house.
        static void TfbAfterCleanup(object interaction, FieldInfo actorFairy)
        {
            int[] c = PatchCounters();
            try
            {
                OccultFairy f = actorFairy.GetValue(interaction) as OccultFairy;
                Sim s = ((InteractionInstance)interaction).InstanceActor;
                if (s != null && s.Posture is IFairyHousePosture) return;
                if (f == null || (f.FairyTrueForm == null && sTfbFx.GetValue(f) == null)) return;
                bool on = ShortcutOn("trueformbind");
                c[on ? kTfbFixed : kTfbWould]++;
                if (on) f.CleanupFairyTrueFormFx();
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTfbErrors]++; }
        }

        static void UnhAfter(Sim actor, Sim.SwitchOutfitHelper before)
        {
            int[] c = PatchCounters();
            try
            {
                Sim.SwitchOutfitHelper h = actor != null && !actor.HasBeenDestroyed ? actor.ActiveSwitchOutfitHelper : null;
                if (h == null || !UnhLeft(true, object.ReferenceEquals(h, before), h.WillChange)) return;
                bool on = ShortcutOn("uniformhelper");
                c[on ? kUnhFixed : kUnhWould]++;
                if (on) h.Dispose();
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kUnhErrors]++; }
        }

        public class TfbAttachHook
        {
            public void AttachHook(StateMachineClient smc, string jazzPropActor, string jazzEffectActor)
            {
                int[] c = PatchCounters();
                try
                {
                    OccultFairy f = (OccultFairy)(object)this;
                    if (f.FairyTrueForm != null && sTfbFx.GetValue(f) != null)
                    {
                        Sim s = sTfbSim.GetValue(f) as Sim;
                        bool house = s != null && s.Posture is IFairyHousePosture;
                        if (TfbStale(true, house, house && object.ReferenceEquals(s.Posture.CurrentStateMachine, smc)))
                        {
                            bool on = ShortcutOn("trueformbind");
                            c[on ? kTfbFixed : kTfbWould]++;
                            if (on) f.CleanupFairyTrueFormFx();
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTfbErrors]++; }
                AttachOrig(smc, jazzPropActor, jazzEffectActor);
            }
            public void AttachOrig(StateMachineClient smc, string jazzPropActor, string jazzEffectActor) { }
        }

        public class TfbGetInHook
        {
            public void CleanupHook() { CleanupOrig(); TfbAfterCleanup(this, sTfbGetIn); }
            public void CleanupOrig() { }
        }

        public class TfbTagHook
        {
            public void CleanupHook() { CleanupOrig(); TfbAfterCleanup(this, sTfbTag); }
            public void CleanupOrig() { }
        }

        public class TfbTrainHook
        {
            public void CleanupHook() { CleanupOrig(); TfbAfterCleanup(this, sTfbTrain); }
            public void CleanupOrig() { }
        }

        public class TfbRepairHook
        {
            public void CleanupHook()
            {
                int[] c = PatchCounters();
                IGameObject prop = null;
                try
                {
                    StateMachineClient smc = ((InteractionInstance)(object)this).mCurrentStateMachine;  // EA's Cleanup disposes it
                    prop = smc != null ? smc.GetActor("fairytrueform") as IGameObject : null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTfbErrors]++; }
                CleanupOrig();
                if (prop == null) return;
                try
                {
                    if (prop.HasBeenDestroyed) return;  // EA's Run got to its own Destroy
                    bool on = ShortcutOn("trueformbind");
                    c[on ? kTfbFixed : kTfbWould]++;
                    if (on) prop.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTfbErrors]++; }
            }
            public void CleanupOrig() { }
        }

        public class UnhDresserHook
        {
            public static bool RunHook(Sim actor, ResourceKey uniformKey, InteractionInstance instance, Sim.SwitchOutfitHelper switchOutfitHelper, Dresser target)
            {
                Sim.SwitchOutfitHelper before = actor.ActiveSwitchOutfitHelper;
                bool r = RunOrig(actor, uniformKey, instance, switchOutfitHelper, target);
                UnhAfter(actor, before);
                return r;
            }
            public static bool RunOrig(Sim actor, ResourceKey uniformKey, InteractionInstance instance, Sim.SwitchOutfitHelper switchOutfitHelper, Dresser target) { return false; }
        }

        public class UnhHouseHook
        {
            public static bool RunHook(Sim actor, ResourceKey uniformKey, InteractionInstance instance, Sim.SwitchOutfitHelper switchOutfitHelper, FairyHouse target)
            {
                Sim.SwitchOutfitHelper before = actor.ActiveSwitchOutfitHelper;
                bool r = RunOrig(actor, uniformKey, instance, switchOutfitHelper, target);
                UnhAfter(actor, before);
                return r;
            }
            public static bool RunOrig(Sim actor, ResourceKey uniformKey, InteractionInstance instance, Sim.SwitchOutfitHelper switchOutfitHelper, FairyHouse target) { return false; }
        }
    }
}
