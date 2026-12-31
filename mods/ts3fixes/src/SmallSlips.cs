using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.ChallengeDelegates;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Five small EA slips (docs/12650), each with its own switch, ON by default. No tuning change, nothing new in a save.
    public static partial class Fixes
    {
        const int kRonWould = 121234;  // ropeoccultname: blank names (off) / filled in (on) / errors
        const int kHwdWould = 121237;  // harpwishdone: wishes that cannot come true (off) / thrown away (on) / errors
        const int kHgvWould = 121240;  // holograveturn: ghosts turned by EA's code (off) / turned by the tick count (on)
        const int kChmWould = 121243;  // cheermeasured: repeats offered (off) / greyed out (on) / errors
        const int kGreWould = 121246;  // gaterideend: choices skipped (off) / made at random (on) / errors

        // ---- ropeoccultname ----------------------------------------------------------------------------------------------
        // GetPluralOccultName has no word for werewolves and imaginary friends, so the velvet ropes show "Allow " with nothing after it.
        // EA wrote no plural text for them either: the singular name is used.
        static void ApplyRopeOccultName()
        {
            Patch(typeof(OccultManager), "GetPluralOccultName", new Type[] { typeof(OccultTypes) }, typeof(RonHook), "NameHook", "NameOrig");
        }

        static string RonName(OccultTypes occult)
        {
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("ropeoccultname")) { c[kRonWould]++; return string.Empty; }
                string name = OccultManager.GetSingularOccultName(OccultManager.ConvertOccultTypeToOccultTypesAll(occult));
                c[kRonWould + 1]++;
                return name;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRonWould + 2]++; return string.Empty; }
        }

        public static class RonHook
        {
            public static string NameHook(OccultTypes occult)
            {
                string name = NameOrig(occult);
                return occult == OccultTypes.None || !string.IsNullOrEmpty(name) ? name : RonName(occult);
            }
            public static string NameOrig(OccultTypes occult) { return null; } // receives OccultManager.GetPluralOccultName(OccultTypes)
        }

        // ---- harpwishdone ------------------------------------------------------------------------------------------------
        // The wish and the challenge "learn a new laser harp composition" compare with the number of guitar pieces. The harp has one piece less,
        // so a Sim who knows them all still gets a wish that cannot come true.
        static void ApplyHarpWishDone()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "LearnANewLaserHarpCompositionCheckFunction", typeof(HwdWishHook), "CheckHook", "CheckOrig");
            Patch(typeof(ChallengeDelegateFunctions), "LearnANewLaserHarpCompositionCheckFunction", typeof(HwdChallengeHook), "CheckHook", "CheckOrig");
        }

        // true: the Sim knows every harp piece and the wish has to go.
        static bool HwdDone(Sim s)
        {
            int[] c = PatchCounters();
            try
            {
                LaserHarpSkill skill = s.SkillManager.GetSkill<LaserHarpSkill>(SkillNames.LaserHarp);
                int all = LaserHarpSkill.LaserHarpCompositions.Count;
                if (skill == null || all == 0 || skill.KnownCompositions.Count < all) return false;
                if (!ShortcutOn("harpwishdone")) { c[kHwdWould]++; return false; }
                c[kHwdWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHwdWould + 2]++; return false; }
        }

        public static class HwdWishHook
        {
            public static ActiveNodeBase.CheckResult CheckHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult r = CheckOrig(node);
                return r != ActiveNodeBase.CheckResult.kThrowAway && HwdDone(node.Owner) ? ActiveNodeBase.CheckResult.kThrowAway : r;
            }
            public static ActiveNodeBase.CheckResult CheckOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kThrowAway; } // receives the wish's check
        }

        public static class HwdChallengeHook
        {
            public static ChallengeCheckResult CheckHook(ChallengeNode node, Sim owner)
            {
                ChallengeCheckResult r = CheckOrig(node, owner);
                return r != ChallengeCheckResult.kThrowAway && HwdDone(owner) ? ChallengeCheckResult.kThrowAway : r;
            }
            public static ChallengeCheckResult CheckOrig(ChallengeNode node, Sim owner) { return ChallengeCheckResult.kThrowAway; } // receives the challenge's check
        }

        // ---- holograveturn -----------------------------------------------------------------------------------------------
        // The ghost over a holographic grave turns by the seconds since the save began, held in a float. The older the save, the coarser
        // that number: from about day 195 the ghost turns in visible jerks. Here the ticks since the start are subtracted first.
        static readonly FieldInfo sHgvFactor = typeof(Urnstone).GetField("kHologramSpinFactor", BindingFlags.Static | BindingFlags.NonPublic);

        static void ApplyHoloGraveTurn()
        {
            if (sHgvFactor == null) { AppliedLog().Add("holograveturn: not found: Urnstone.kHologramSpinFactor"); return; }
            Patch(typeof(Urnstone.HolographicGraveSimWait), "Run", Type.EmptyTypes, typeof(HgvHook), "RunHook", "RunOrig");
        }

        static float HgvAngle(long start)
        {
            return SimClock.ConvertFromTicks(start - SimClock.CurrentTicks, TimeUnit.Seconds) * MathUtils.Degree2Radian((float)sHgvFactor.GetValue(null));
        }

        public class HgvHook
        {
            // EA's own loop. It waits, so it may be saved half way: only EA's and plain types as locals.
            public bool RunHook()
            {
                if (!ShortcutOn("holograveturn")) { PatchCounters()[kHgvWould]++; return RunOrig(); }
                Sim ghost = ((Interaction<Sim, Sim>)(object)this).Actor;
                ghost.Autonomy.IncrementAutonomyDisabled();
                ghost.DisableAutonomousInteractions();
                ghost.Motives.FreezeDecayEverythingExcept();
                ghost.DisableSocialsOnSim();
                PatchCounters()[kHgvWould + 1]++;
                long start = SimClock.CurrentTicks;
                while (true)
                {
                    Simulator.Sleep(1u);
                    if (ghost.HasExitReason()) return true;
                    ghost.SetRotation(HgvAngle(start));
                }
            }
            public bool RunOrig() { return false; } // receives Urnstone+HolographicGraveSimWait.Run
        }

        // ---- cheermeasured -----------------------------------------------------------------------------------------------
        // Measure Cheerfulness is blocked by the moodlet Cheer Measured, which EA never gives. The opportunity counts each Sim once, so a
        // second measurement of the same Sim counts for nothing. Here the action asks the opportunity and shows the text of EA's moodlet.
        static void ApplyCheerMeasured()
        {
            Patch(typeof(Sim.MeasureCheerfulness.Definition), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(ChmHook), "TestHook", "TestOrig");
        }

        static bool ChmSeen(Sim a, Sim target, ref GreyedOutTooltipCallback tip)
        {
            int[] c = PatchCounters();
            try
            {
                Opportunity op = a.OpportunityManager.GetOpportunity(OpportunityNames.EP11_Trigger_UtopiaFuture);
                if (op == null || !a.OpportunityManager.HasAlreadySpokenToSim(target, op)) return false;
                if (!ShortcutOn("cheermeasured")) { c[kChmWould]++; return false; }
                tip = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString(target.IsFemale, "Gameplay/Excel/buffs/BuffList:CheerMeasuredDescription", target));
                c[kChmWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kChmWould + 2]++; return false; }
        }

        public class ChmHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                return TestOrig(a, target, isAutonomous, ref tip) && !ChmSeen(a, target, ref tip);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; } // receives MeasureCheerfulness.Definition.Test
        }

        // ---- gaterideend -------------------------------------------------------------------------------------------------
        // A ride through the Dimensional Gate only ends by the three choices the player makes. For a Sim who is not selectable EA skips the
        // choice without going on, so after a household switch the rider stays invisible and the sphere taken. Here such a rider chooses at
        // random; EA's own DecisionMaking says how it ends.
        delegate bool GreDecide(bool athletic);
        static readonly Type sGreSpin = typeof(ElectroDanceSphere).GetNestedType("Spin", BindingFlags.NonPublic);
        static readonly FieldInfo sGreLevel = sGreSpin == null ? null : sGreSpin.GetField("mCurrQuizLevel", kInstAll),
            sGreShown = sGreSpin == null ? null : sGreSpin.GetField("mMessageShowedThisLevel", kInstAll),
            sGreEvents = sGreSpin == null ? null : sGreSpin.GetField("mTriggeredEvents", kInstAll);
        static readonly MethodInfo sGreDecide = sGreSpin == null ? null : sGreSpin.GetMethod("DecisionMaking", kInstAll);
        const int kGreFirstChoice = 9, kGreLastChoice = 11;  // AdvantureEvents.LevelOneChoice, LevelThreeChoice

        static void ApplyGateRideEnd()
        {
            if (sGreLevel == null || sGreShown == null || sGreEvents == null || sGreDecide == null) { AppliedLog().Add("gaterideend: not found: ElectroDanceSphere.Spin members"); return; }
            Patch(sGreSpin, "TriggerAdvantureEvent", typeof(GreHook), "TriggerHook", "TriggerOrig");
        }

        // 0: EA's code runs; 1: chosen, the ride goes on; 2: chosen, the ride ends.
        static int GreChoose(Interaction<Sim, ElectroDanceSphere> ride, int step)
        {
            int[] c = PatchCounters();
            try
            {
                if (ride.Actor == null || ride.Actor.IsSelectable) return 0;
                if (!ShortcutOn("gaterideend")) { c[kGreWould]++; return 0; }
                bool on = ((GreDecide)Bind(typeof(GreDecide), ride, sGreDecide))(RandomUtil.CoinFlip());
                sGreLevel.SetValue(ride, (int)sGreLevel.GetValue(ride) + 1);
                sGreShown.SetValue(ride, 0);
                ((List<int>)sGreEvents.GetValue(ride)).Add(step);
                c[kGreWould + 1]++;
                return on ? 1 : 2;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGreWould + 2]++; return 0; }
        }

        public class GreHook
        {
            // AdvantureEvents is a private enum: int stands in for it.
            public bool TriggerHook(int step)
            {
                int r = step < kGreFirstChoice || step > kGreLastChoice ? 0 : GreChoose((Interaction<Sim, ElectroDanceSphere>)(object)this, step);
                return r == 0 ? TriggerOrig(step) : r == 1;
            }
            public bool TriggerOrig(int step) { return false; } // receives ElectroDanceSphere+Spin.TriggerAdvantureEvent
        }
    }
}
