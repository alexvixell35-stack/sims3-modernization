using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // trapdisarmskill (tuning kTrapDisarmSkill, off by default; docs/2102).
    // EA bug fix in World Adventures' tomb traps.
    //
    // [verified, IL] TombTrap+Disarm.Run reads the actor's Handiness level with Skill.GetSkillLevel and throws it away (IL
    // `call GetSkillLevel; pop`), then interpolates the fail chance between its two tunables
    // kChanceToFailDisarmingForHandinessLevel0 (0.5) and ...Level10 (0.01) at a constant input `ldc.r4 2`. Every Sim fails a
    // disarm about 40% of the time whatever its Handiness, so a level-10 handy Sim fails as often as a beginner. DiveWell.Dive
    // and TombTrap's own inspect time feed the read level into the same LinearInterpolate call. Fix: a copy of Run with the
    // Handiness level as the input; every other step (route, Test, animation, Sands of Understanding halving, outcome, TNS,
    // callbacks) is EA's, in EA's order, with the same yields. EA's Hazmat line (scales mTimeBeforeStoppingDisarm before it is
    // set, so it does nothing) is kept as a no-op lead in docs/2102 and not changed here.
    // An EA bug fix with no teleport, fake or save change, so it applies to every Sim (household included, CLAUDE.md).
    //
    // Counters: [10100] disarms rolled with the skill level, [10101] disarms left to EA (switch off),
    // [10102] errors (EA's Run used), [10103] rolls where the skill changed the fail chance by more than 0.05.
    // Check: TombTrapDisarmChecks.cs.
    public static partial class Fixes
    {
        const BindingFlags kTdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sTdType = typeof(TombTrap).GetNestedType("Disarm", kTdAll);
        static readonly FieldInfo sTdToDisarm = sTdType == null ? null : sTdType.GetField("mTimeToSuccesfullyDisarm", kTdAll);
        static readonly FieldInfo sTdBeforeStop = sTdType == null ? null : sTdType.GetField("mTimeBeforeStoppingDisarm", kTdAll);
        static readonly FieldInfo sTdMinMin = sTdType == null ? null : sTdType.GetField("kMinimumMinutesToDisarmTrap", kTdAll);
        static readonly FieldInfo sTdMaxMin = sTdType == null ? null : sTdType.GetField("kMaximumMinutesToDisarmTrap", kTdAll);
        static readonly FieldInfo sTdFind = sTdType == null ? null : sTdType.GetField("kMinutesToFindTrapDisarmable", kTdAll);
        static readonly FieldInfo sTdFail0 = sTdType == null ? null : sTdType.GetField("kChanceToFailDisarmingForHandinessLevel0", kTdAll);
        static readonly FieldInfo sTdFail10 = sTdType == null ? null : sTdType.GetField("kChanceToFailDisarmingForHandinessLevel10", kTdAll);
        static readonly FieldInfo sTdSands = sTdType == null ? null : sTdType.GetField("kSandsOfUnderstandingFailureChanceMultiplier", kTdAll);
        static readonly MethodInfo sTdLoopDel = sTdType == null ? null : sTdType.GetMethod("LoopDel", kTdAll);
        static readonly MethodInfo sTdRegister = sTdType == null ? null : sTdType.GetMethod("RegisterCallbacks", kTdAll);
        static readonly MethodInfo sTdLocalize = sTdType == null ? null : sTdType.GetMethod("LocalizeString", kTdAll);
        static readonly FieldInfo sTdCanDisarm = typeof(TombTrap).GetField("mCanBeDisarmed", kTdAll);
        static readonly FieldInfo sTdTrapType = typeof(TombTrap).GetField("mTrapType", kTdAll);
        static readonly PropertyInfo sTdFloor = typeof(TombTrap).GetProperty("IsFloorTrap", kTdAll);
        static readonly PropertyInfo sTdSlots = typeof(TombTrap).GetProperty("DisarmAndInspectRoutingSlots", kTdAll);
        static readonly MethodInfo sTdMirror = typeof(TombTrap).GetMethod("ShouldPlayMirroredAnimations", kTdAll);
        static readonly MethodInfo sTdIk = typeof(TombTrap).GetMethod("GetIKSuffix", kTdAll);

        internal static string TdMissing()
        {
            string m = "";
            if (sTdType == null) return "TombTrap+Disarm";
            if (sTdToDisarm == null) m += "mTimeToSuccesfullyDisarm ";
            if (sTdBeforeStop == null) m += "mTimeBeforeStoppingDisarm ";
            if (sTdMinMin == null || sTdMaxMin == null || sTdFind == null) m += "Disarm minute tunables ";
            if (sTdFail0 == null || sTdFail10 == null || sTdSands == null) m += "Disarm chance tunables ";
            if (sTdLoopDel == null) m += "LoopDel ";
            if (sTdRegister == null) m += "RegisterCallbacks ";
            if (sTdLocalize == null) m += "LocalizeString ";
            if (sTdCanDisarm == null || sTdTrapType == null) m += "TombTrap.mCanBeDisarmed/mTrapType ";
            if (sTdFloor == null || sTdSlots == null || sTdMirror == null || sTdIk == null) m += "TombTrap slot members ";
            return m.Trim();
        }

        static void ApplyTrapDisarmSkill()
        {
            string m = TdMissing();
            if (m.Length > 0) { AppliedLog().Add("trapdisarmskill: members not found (" + m + "), not patched"); return; }
            Patch(sTdType, "Run", Type.EmptyTypes, typeof(TdsHook), "RunHook", "RunOrig");
        }

        // ---- decisions (also used by the check) ----
        // true = the copy with the skill level, false = EA's Run
        internal static bool TdDecide(bool on, bool canDisarm) { return on && canDisarm; }

        // EA's interpolation; EA passes input 2, the fix passes the Handiness level
        internal static float TdFailChance(float fail0, float fail10, int maxLevel, float input, bool sands, float sandsMult)
        {
            float span = maxLevel;
            float t = span <= 0f ? 0f : input / span;   // MathHelpers.LinearInterpolate(0, max, a, b, x) = a + (b - a) * x / max
            float num = fail0 + (fail10 - fail0) * t;
            if (sands) num *= sandsMult;
            return num;
        }

        public abstract class TdsHook : Interaction<Sim, TombTrap>
        {
            public bool RunHook()
            {
                bool d;
                try { d = TdDecide(ShortcutOn("trapdisarmskill"), true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[10102]++; d = false; }
                if (!d) { PatchCounters()[10101]++; return RunOrig(); }
                return RunCopy();
            }

            // TombTrap+Disarm.Run, EA's steps in EA's order; changed: the fail-chance input is the Handiness level.
            bool RunCopy()
            {
                Tutorialette.TriggerLesson(Lessons.TombFloorWallObstacle, Actor);
                if (Actor.BuffManager.HasElement(BuffNames.Fear))
                {
                    Actor.ShowTNSIfSelectable(Localization.LocalizeString(Actor.IsFemale, "Gameplay/Objects/TombObjects/TombTrap:FearRefuseTNS", Actor), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, Actor.ObjectId);
                    Actor.PlaySoloAnimation("a_fearModdlet_refuse_x", true);
                    return false;
                }
                Slot[] slots = (Slot[])sTdSlots.GetValue(Target, null);
                Slot slot;
                if (!Actor.RouteToSlotListAndCheckInUse((IGameObject)Target, slots, out slot)) return false;
                if (!Test()) return false;
                StandardEntry();
                BeginCommodityUpdates();
                EnterStateMachine("TombTrap", "Enter", "x");
                SetActor("trap", Target);
                SetParameter("isFloorTrap", (bool)sTdFloor.GetValue(Target, null));
                SetParameter("trapType", sTdTrapType.GetValue(Target));
                SetParameter("isMirrored", (bool)sTdMirror.Invoke(Target, new object[] { slot }));
                SetParameter("IKsuffix", (string)sTdIk.Invoke(Target, new object[] { slot }));
                AnimateSim("Disarm Trap");
                float toDisarm = RandomUtil.GetFloat((float)sTdMinMin.GetValue(null), (float)sTdMaxMin.GetValue(null));
                sTdToDisarm.SetValue(this, toDisarm);
                // EA: if (TombStats.IsHazmatSim) mTimeBeforeStoppingDisarm *= kHazmatSimSetOffTrapMultiplier; overwritten
                // below on every path, so it changes nothing (docs/2102 lead); not copied.
                int outcome;   // EA's Disarm.Outcome: 0 Fail, 1 Success, 2 CantBeDisarmed
                float beforeStop;
                if ((bool)sTdCanDisarm.GetValue(Target) && (Sims3.SimIFace.Enums.TrapType)sTdTrapType.GetValue(Target) != Sims3.SimIFace.Enums.TrapType.None)
                {
                    int level = (int)Skill.GetSkillLevel(Actor, SkillNames.Handiness);
                    int max = SkillManager.GetMaximumSupportedSkillLevel(SkillNames.Handiness);
                    float fail0 = (float)sTdFail0.GetValue(null), fail10 = (float)sTdFail10.GetValue(null);
                    bool sands = Target.SandsOfUnderstandingComponent != null;
                    float sandsMult = (float)sTdSands.GetValue(null);
                    float num = MathHelpers.LinearInterpolate(0f, max, fail0, fail10, level);
                    if (sands) num *= sandsMult;
                    PatchCounters()[10100]++;
                    if (Math.Abs(num - TdFailChance(fail0, fail10, max, 2f, sands, sandsMult)) > 0.05f) PatchCounters()[10103]++;
                    if (RandomUtil.RandomChance01(num))
                    {
                        outcome = 0;
                        beforeStop = RandomUtil.GetFloat((float)sTdMinMin.GetValue(null), toDisarm);
                    }
                    else
                    {
                        outcome = 1;
                        beforeStop = toDisarm;
                    }
                }
                else
                {
                    outcome = 2;
                    beforeStop = (float)sTdFind.GetValue(null);
                }
                sTdBeforeStop.SetValue(this, beforeStop);
                ProgressMeter.ShowProgressMeter(Actor, 0f, ProgressMeter.GlowType.Weak);
                InsideLoopFunction loop = (InsideLoopFunction)Bind(typeof(InsideLoopFunction), this, sTdLoopDel);
                bool flag = DoLoop(ExitReason.Default, loop, null);
                ProgressMeter.HideProgressMeter(Actor, flag && outcome == 1);
                SetParameter("success", !flag || outcome != 0);
                sTdRegister.Invoke(this, new object[] { flag && outcome != 2 });
                AnimateSim("Exit");
                if (flag)
                {
                    if (outcome == 2)
                    {
                        string text = (string)sTdLocalize.Invoke(null, new object[] { "CannotDisarmTNS", new object[0] });
                        Actor.ShowTNSIfSelectable(text, StyledNotification.NotificationStyle.kGameMessagePositive, ObjectGuid.InvalidObjectGuid, Actor.ObjectId);
                    }
                    else if (outcome == 1)
                    {
                        Target.RemoveComponent<SandsOfUnderstandingComponent>();
                    }
                }
                EndCommodityUpdates(flag);
                StandardExit();
                return flag;
            }

            public bool RunOrig() { return false; } // TombTrap+Disarm.Run
        }
    }
}
