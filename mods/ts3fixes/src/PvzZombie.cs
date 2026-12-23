using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // The store's Peashooter, Sunflower and voodoo doll with zombies (docs/6704). Three switches, all ON by default. No tuning value
    // changes. Counters: would / fixed / errors. [verified, decompiled] each.
    //   pvzrepair          [56080-56082] a broken Peashooter that is repaired (not replaced) keeps the dirt pile model and has no idle
    //     and no zombie broadcaster: its component has no OnRepaired. A repaired Sunflower lacks only its broadcaster. Both get what
    //     their own DoReset sets up.
    //   peashooterperma    [56083-56085] four places in PeaShooter ask for the Zombie moodlet only, so a permanent zombie is treated as
    //     a normal Sim. Its other two places, and every other object, know both kinds.
    //   voodoopermazombie  [56086-56088] the doll's Curse gives a permanent zombie the six-hour Zombie moodlet, which takes the
    //     permanent one away: the curse cures it. The Baby Dragon's same curse has a check for this.
    public static partial class Fixes
    {
        const int kPzRepair = 56080, kPzPerma = 56083, kPzDoll = 56086;
        const ulong kPzVersusPlants = 11132721365296021541uL, kPzCursed = 11132721365296055996uL;  // EA's store moodlets, as in PeaShooter / VoodooDoll
        const BindingFlags kPzAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kPzNested = BindingFlags.Public | BindingFlags.NonPublic;
        static readonly MethodInfo sPzPeaIdle = typeof(PeaShooter).GetMethod("AcquirePlantStateMachine", kPzAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sPzPeaCast = typeof(PeaShooter).GetMethod("SetBroadcaster", kPzAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sPzSunCast = typeof(PvZSunFlower).GetMethod("SetBroadcaster", kPzAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sPzBoost = typeof(PeaShooter).GetField("kAttackMultiplier", kPzAll);

        // One would / fixed count; true when the switch is on.
        static bool PzOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static void ApplyPvzZombie()
        {
            if (ShortcutOn("pvzrepair"))
            {
                if (sPzPeaIdle == null || sPzPeaCast == null || sPzSunCast == null) AppliedLog().Add("pvzrepair: not found: PeaShooter / PvZSunFlower AcquirePlantStateMachine / SetBroadcaster");
                else Patch(typeof(RepairableComponent), "OnRepaired", new Type[] { typeof(IActor) }, typeof(PzRepairHook), "RepairedHook", "RepairedOrig");
            }
            if (ShortcutOn("peashooterperma"))
            {
                Type attack = PzInner(typeof(PeaShooter), "Attack"), play = PzInner(typeof(PeaShooter), "PlayCatch");
                if (attack == null || play == null || sPzBoost == null) AppliedLog().Add("peashooterperma: not found: PeaShooter.Attack / PlayCatch definition or kAttackMultiplier");
                else
                {
                    Patch(attack, "GetInteractionName", new Type[] { typeof(Sim), typeof(PeaShooter), typeof(InteractionObjectPair) }, typeof(PzNameHook), "PeaNameHook", "PeaNameOrig");
                    Patch(attack, "CalculateScore", new Type[] { typeof(InteractionObjectPair), typeof(Autonomy) }, typeof(PzScoreHook), "PeaScoreHook", "PeaScoreOrig");
                    Patch(play, "Test", new Type[] { typeof(Sim), typeof(PeaShooter), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PzCatchHook), "PeaTestHook", "PeaTestOrig");
                    Patch(typeof(PeaShooter), "ZombieNearCB", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(PzNearHook), "PeaNearHook", "PeaNearOrig");
                }
            }
            if (ShortcutOn("voodoopermazombie"))
            {
                Type curse = typeof(VoodooDoll).GetNestedType("Curse", kPzNested);
                if (curse == null) AppliedLog().Add("voodoopermazombie: not found: VoodooDoll.Curse");
                else Patch(curse, "ApplyVoodooEffect", Type.EmptyTypes, typeof(PzCurseHook), "CurseHook", "CurseOrig");
            }
        }

        static Type PzInner(Type owner, string interaction)
        {
            Type t = owner.GetNestedType(interaction, kPzNested);
            return t == null ? null : t.GetNestedType("Definition", kPzNested);
        }

        // Pure: a permanent zombie that EA's "has the Zombie moodlet" test misses.
        internal static bool PzMissed(bool zombie, bool perma) { return perma && !zombie; }

        static bool PzPerma(Sim s) { return s != null && s.BuffManager != null && PzMissed(s.BuffManager.HasElement(BuffNames.Zombie), s.BuffManager.HasElement(BuffNames.PermaZombie)); }

        public class PzRepairHook
        {
            public void RepairedHook(IActor actor)
            {
                RepairedOrig(actor);
                try
                {
                    RepairableComponent c = (RepairableComponent)(object)this;
                    PeaShooter pea = c is PeaShooter.PeaShooterRepairable ? c.Owner as PeaShooter : null;
                    PvZSunFlower sun = c is PvZSunFlower.PvZSunFlowerRepairable ? c.Owner as PvZSunFlower : null;
                    if ((pea == null && sun == null) || !PzOn("pvzrepair", kPzRepair)) return;
                    if (pea != null)
                    {
                        pea.Cleanup();
                        pea.ShowPea(false);
                        sPzPeaIdle.Invoke(pea, null);
                        ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), pea, sPzPeaCast))();
                    }
                    else ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), sun, sPzSunCast))();  // its own OnRepaired has done the rest
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPzRepair + 2]++; }
            }
            public void RepairedOrig(IActor actor) { }
        }

        public class PzNameHook
        {
            public string PeaNameHook(Sim actor, PeaShooter target, InteractionObjectPair iop)
            {
                if (PzPerma(actor) && PzOn("peashooterperma", kPzPerma)) return Localization.LocalizeString("Store/Objects/PeaShooter:Graaiins");
                return PeaNameOrig(actor, target, iop);
            }
            public string PeaNameOrig(Sim actor, PeaShooter target, InteractionObjectPair iop) { return null; }
        }

        public class PzScoreHook
        {
            public float PeaScoreHook(InteractionObjectPair iop, Autonomy autonomy)
            {
                float score = PeaScoreOrig(iop, autonomy);
                Sim s = autonomy.Actor;
                // EA has already used the multiplier for these three
                if (score == 0f || !PzPerma(s) || s.HasTrait(TraitNames.HatesOutdoors) || RolePaparazzi.IsSimPaparazzi(s) || (s.Service != null && s.Service.ServiceType == ServiceType.Burglar)) return score;
                return PzOn("peashooterperma", kPzPerma) ? score * (float)sPzBoost.GetValue(null) : score;
            }
            public float PeaScoreOrig(InteractionObjectPair iop, Autonomy autonomy) { return 0f; }
        }

        public class PzCatchHook
        {
            public bool PeaTestHook(Sim actor, PeaShooter target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return PeaTestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback) && !(PzPerma(actor) && PzOn("peashooterperma", kPzPerma));
            }
            public bool PeaTestOrig(Sim actor, PeaShooter target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PzNearHook
        {
            public void PeaNearHook(Sim s, ReactionBroadcaster rb)
            {
                GameObject plant = rb.BroadcastingObject as PeaShooter;
                if (plant != null && s.LotCurrent == plant.LotCurrent && PzPerma(s) && PzOn("peashooterperma", kPzPerma)) s.BuffManager.AddElement(kPzVersusPlants, Origin.None);
                else PeaNearOrig(s, rb);
            }
            public void PeaNearOrig(Sim s, ReactionBroadcaster rb) { }
        }

        public class PzCurseHook
        {
            public void CurseHook()
            {
                Sim s = ((VoodooDoll.VoodooDollInteraction)(object)this).TargetSim;
                if (PzPerma(s) && PzOn("voodoopermazombie", kPzDoll)) s.BuffManager.AddElement(kPzCursed, Origin.None);  // EA's second line
                else CurseOrig();
            }
            public void CurseOrig() { }
        }
    }
}
