using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Moodlets that EA cures in most places and forgets in some, and a bolt that strikes under a roof (docs/12251). No tuning value
    // changes and no number of ours. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   fleawash    [115220-115222] ON  the sonic shower and the Routine Machine wash fleas off, as every other shower does
    //   singedtwin  [115223-115225] ON  a makeover and the change to a werewolf also end the Singed that comes from electricity
    //   magnetroof  [115226-115228] ON  the bolt of Lightning Magnet is not queued, and does not strike, while the Sim is indoors
    public static partial class Fixes
    {
        const int kM4dFlea = 115220, kM4dSinged = 115223, kM4dRoof = 115226;
        const BindingFlags kM4dAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). M4dDone counts fixed, or an error when the wanted state is not there.
        static bool M4dTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void M4dDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static readonly Type sM4dTele = typeof(RoutineMachine).GetNestedType("TeleportBase", kM4dAll);
        static readonly Type sM4dMirror = typeof(MagicMirror).GetNestedType("MagicalMakeover", kM4dAll);
        static readonly Type sM4dSwag = typeof(UniversityWelcomeKit).GetNestedType("GetUniversitySwag", kM4dAll);
        static readonly FieldInfo sM4dSwagSoh = sM4dSwag == null ? null : sM4dSwag.GetField("mSwitchOutfitHelper", kM4dAll);
        static readonly Type sM4dBolt = typeof(BuffLightningMagnet.Lightning).GetNestedType("Definition", kM4dAll);

        static bool M4dHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplyMoodlets4()
        {
            if (ShortcutOn("fleawash"))
            {
                Patch(typeof(SonicShower), "GrantCleansingBuffs", new Type[] { typeof(Sim) }, typeof(M4dSonicHook), "GrantHook", "GrantOrig");
                if (M4dHave("fleawash", sM4dTele, "RoutineMachine.TeleportBase"))
                    Patch(sM4dTele, "SatisfyHygieneDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(M4dRoutineHook), "WashHook", "WashOrig");
            }
            if (ShortcutOn("singedtwin"))
            {
                if (M4dHave("singedtwin", sM4dMirror, "MagicMirror.MagicalMakeover"))
                    Patch(sM4dMirror, "ChangeOutfitCB", Type.EmptyTypes, typeof(M4dMirrorHook), "ChangeHook", "ChangeOrig");
                if (M4dHave("singedtwin", sM4dSwagSoh, "GetUniversitySwag.mSwitchOutfitHelper"))
                    Patch(sM4dSwag, "GenerateMakeoverUniform", Type.EmptyTypes, typeof(M4dSwagHook), "UniformHook", "UniformOrig");
                Patch(typeof(OccultWerewolf.TransformationBase), "ApplyWerewolfFormEffects", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(M4dWolfHook), "FormHook", "FormOrig");
                Patch(typeof(OccultWerewolf.PracticeFight), "ApplyWerewolfFormEffects", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(M4dFightHook), "FormHook", "FormOrig");
            }
            if (ShortcutOn("magnetroof") && M4dHave("magnetroof", sM4dBolt, "Lightning.Definition"))
                Patch(sM4dBolt, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(M4dBoltHook), "TestHook", "TestOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA switches back to the earlier outfit after every cure; here only when the Sim wears the singed one.
        internal static bool M4dBack(bool werewolf, OutfitCategories now) { return werewolf && now == OutfitCategories.Singed; }

        // EA's test for "outside" is room 0. A Sim in a rabbit hole stands at the building's own position, which is room 0 too.
        internal static bool M4dRoofed(int room, bool inRabbitHole) { return room != 0 || inRabbitHole; }

        // ---- fleawash ----------------------------------------------------------------------------------------------------

        // Only GotFleasHuman: EA never gives it to a pet or a robot, and a pet's own fleas are another moodlet, which stays.
        static void M4dFleas(Sim sim)
        {
            try
            {
                if (sim == null || sim.BuffManager == null || !sim.BuffManager.HasElement(BuffNames.GotFleasHuman) || !M4dTry("fleawash", kM4dFlea)) return;
                sim.BuffManager.RemoveElement(BuffNames.GotFleasHuman);
                M4dDone(!sim.BuffManager.HasElement(BuffNames.GotFleasHuman), kM4dFlea);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kM4dFlea + 2]++; }
        }

        public class M4dSonicHook
        {
            // Both kinds of cleanse call this after their loop, also when it was stopped. As in EA's shower, fleas go only after a full one.
            public bool GrantHook(Sim Actor)
            {
                bool r = GrantOrig(Actor);
                if (Actor != null && !Actor.HasExitReason(ExitReason.Default)) M4dFleas(Actor);
                return r;
            }
            public bool GrantOrig(Sim Actor) { return false; }
        }

        public class M4dRoutineHook
        {
            // The loop of the machine's shower ends when Hygiene is full; that is the full wash.
            public void WashHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Sim sim = ((InteractionInstance)(object)this).InstanceActor;
                if (sim != null && sim.Motives != null && sim.Motives.IsMax(CommodityKind.Hygiene)) M4dFleas(sim);
                WashOrig(smc, loopData);
            }
            public void WashOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- singedtwin --------------------------------------------------------------------------------------------------

        // Runs where EA removes Singed. The two never stand together: each removes the other when it is added.
        static void M4dCure(Sim sim, bool werewolf)
        {
            try
            {
                if (sim == null || sim.BuffManager == null || !sim.BuffManager.HasElement(BuffNames.SingedElectricity) || !M4dTry("singedtwin", kM4dSinged)) return;
                bool back = M4dBack(werewolf, sim.CurrentOutfitCategory);
                sim.BuffManager.RemoveElement(BuffNames.SingedElectricity);
                if (back) sim.SwitchToPreviousOutfitWithoutSpin();
                M4dDone(!sim.BuffManager.HasElement(BuffNames.SingedElectricity), kM4dSinged);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kM4dSinged + 2]++; }
        }

        public class M4dMirrorHook
        {
            public void ChangeHook()
            {
                M4dCure(((InteractionInstance)(object)this).InstanceActor, false);
                ChangeOrig();
            }
            public void ChangeOrig() { }
        }

        public class M4dSwagHook
        {
            // EA removes Singed inside Run, after the Sim took the shirt. This is the step before it: the new clothes are ready.
            public void UniformHook()
            {
                UniformOrig();
                Sim sim = ((InteractionInstance)(object)this).InstanceActor;
                if (sim != null && sim.SimDescription != null && !sim.SimDescription.IsEP11Bot && !sim.DoesSimHaveTransformationBuff() && sM4dSwagSoh.GetValue(this) != null) M4dCure(sim, false);
            }
            public void UniformOrig() { }
        }

        public class M4dWolfHook
        {
            public void FormHook(StateMachineClient smc, IEvent evt)
            {
                M4dCure(((InteractionInstance)(object)this).InstanceActor, true);
                FormOrig(smc, evt);
            }
            public void FormOrig(StateMachineClient smc, IEvent evt) { }
        }

        public class M4dFightHook
        {
            public void FormHook(StateMachineClient smc, IEvent evt)
            {
                M4dCure(((InteractionInstance)(object)this).InstanceActor, true);
                FormOrig(smc, evt);
            }
            public void FormOrig(StateMachineClient smc, IEvent evt) { }
        }

        // ---- magnetroof --------------------------------------------------------------------------------------------------

        public class M4dBoltHook
        {
            // EA's queue asks this when the bolt is added and again right before it runs. Refused, it is dropped without a sign.
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                if (a == null || !M4dRoofed(a.RoomId, a.RabbitHoleCurrent != null)) return true;
                if (!M4dTry("magnetroof", kM4dRoof)) return true;
                M4dDone(true, kM4dRoof);
                return false;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }
    }
}
