using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Pool, trampoline, and the pension of active careers (docs/8606). Four switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   poolodds          [73180-73182] the pool skill decides who is likely to win, not who came to the table first
    //   pooljoin          [73183-73185] a Sim who never got to the pool table does not end the game of the others
    //   trampolinelevel   [73186-73188] finished turns on the trampoline no longer listen to the skill
    //   pensiontravel     [73189-73191] a trip keeps the earnings that the pension of an active career is made of
    public static partial class Fixes
    {
        const int kShrOdds = 73180, kShrJoin = 73183, kShrJump = 73186, kShrPension = 73189;
        const BindingFlags kShrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). ShrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool ShrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ShrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool ShrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sShrPlayers = typeof(PoolTable).GetField("mPlayers", kShrAll), sShrA = typeof(PoolTable).GetField("mTeamA", kShrAll), sShrB = typeof(PoolTable).GetField("mTeamB", kShrAll),
            sShrGame = typeof(PoolTable).GetField("mCurrentGameSequence", kShrAll), sShrState = typeof(PoolTable).GetField("mCurrentGameState", kShrAll);
        static readonly Type sShrPlay = typeof(Trampoline).GetNestedType("Play", kShrAll);
        static readonly FieldInfo sShrSkill = sShrPlay != null ? sShrPlay.GetField("TrampolineSkill", kShrAll) : null, sShrEvent = typeof(Skill).GetField("SkillLevelUpEvent", kShrAll);
        static readonly MethodInfo sShrListen = sShrPlay != null ? sShrPlay.GetMethod("TrampolineSkill_SkillLevelUpEvent", kShrAll) : null;
        static readonly FieldInfo sShrEarned = typeof(ActiveCareer).GetField("mLifetimeEarningsForPensionCalculation", kShrAll);
        static readonly uint sShrEarnedId = ResourceUtils.HashString32("ts3fixes.ActiveCareer.PensionEarnings"), sShrLeftId = ResourceUtils.HashString32("ts3fixes.ActiveCareer.DateLeft");
        const uint kShrAgeKey = 159035943u;  // EA's own key: the age at which the job was started

        static void ApplyShowRest()
        {
            if (ShortcutOn("poolodds") && ShrHave("poolodds", sShrPlayers, "PoolTable.mPlayers") && ShrHave("poolodds", sShrA, "PoolTable.mTeamA") && ShrHave("poolodds", sShrB, "PoolTable.mTeamB") && ShrHave("poolodds", sShrGame, "PoolTable.mCurrentGameSequence"))
                Patch(typeof(PoolTable), "BeginGame", Type.EmptyTypes, typeof(ShrPoolHook), "BeginHook", "BeginOrig");
            if (ShortcutOn("pooljoin") && ShrHave("pooljoin", sShrPlayers, "PoolTable.mPlayers") && ShrHave("pooljoin", sShrState, "PoolTable.mCurrentGameState"))
                Patch(typeof(PoolTable), "UnregisterSim", new Type[] { typeof(Sim), typeof(bool), typeof(StateMachineClient) }, typeof(ShrPoolHook), "LeaveHook", "LeaveOrig");
            if (ShortcutOn("trampolinelevel") && ShrHave("trampolinelevel", sShrSkill, "Trampoline+Play.TrampolineSkill") && ShrHave("trampolinelevel", sShrListen, "Trampoline+Play.TrampolineSkill_SkillLevelUpEvent") && ShrHave("trampolinelevel", sShrEvent, "Skill.SkillLevelUpEvent"))
                Patch(sShrPlay, "Cleanup", Type.EmptyTypes, typeof(ShrJumpHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("pensiontravel") && ShrHave("pensiontravel", sShrEarned, "ActiveCareer.mLifetimeEarningsForPensionCalculation")
                && Patch(typeof(XpBasedCareer), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(ShrTripHook), "ExportHook", "ExportOrig"))
                Patch(typeof(XpBasedCareer), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(ShrTripHook), "ImportHook", "ImportOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the first team win? EA's own numbers: a roll over the skill points of both teams. roll is 0..1.
        internal static bool ShrFirstWins(float first, float second, float roll) { return first + second <= 0f ? roll < 0.5f : roll * (first + second) < first; }

        // Does this leave end the game? Only when somebody who plays leaves.
        internal static bool ShrEnds(bool userExited, bool plays, bool running) { return userExited && (plays || !running); }

        // ---- poolodds, pooljoin --------------------------------------------------------------------------------------------

        static float ShrPoints(List<Sim> team)
        {
            float p = 0f;
            foreach (Sim s in team) { Skill k = s.SkillManager.GetElement(SkillNames.Pool); if (k != null) p += k.SkillPoints; }
            return team.Count > 0 ? p / team.Count : 0f;
        }

        public class ShrPoolHook
        {
            public void BeginHook()
            {
                BeginOrig();
                try
                {
                    // EA adds up the points of both teams, rolls, and throws the roll away: the first team always gets a winning game
                    PoolTable.GameSequence g = (PoolTable.GameSequence)sShrGame.GetValue(this);
                    List<Sim> a = (List<Sim>)sShrA.GetValue(this), b = (List<Sim>)sShrB.GetValue(this);
                    if (g == null || !g.TeamAWins || a.Count == 0 || b.Count == 0 || ShrFirstWins(ShrPoints(a), ShrPoints(b), RandomUtil.GetFloat(0f, 1f)) || !ShrTry("poolodds", kShrOdds)) return;
                    sShrGame.SetValue(this, RandomUtil.GetRandomObjectFromList(PoolTable.GameSequence.EightBallGamesB).Clone());  // the first team breaks in these too
                    ShrDone(!((PoolTable.GameSequence)sShrGame.GetValue(this)).TeamAWins, kShrOdds);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShrOdds + 2]++; }
            }
            public void BeginOrig() { }

            public void LeaveHook(Sim sim, bool userExited, StateMachineClient stateMachine)
            {
                try
                {
                    string state = sShrState.GetValue(this).ToString();
                    bool running = state == "Playing";
                    if (userExited && !ShrEnds(true, ((List<Sim>)sShrPlayers.GetValue(this)).Contains(sim), running) && ShrTry("pooljoin", kShrJoin)) { userExited = false; ShrDone(true, kShrJoin); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShrJoin + 2]++; }
                LeaveOrig(sim, userExited, stateMachine);
            }
            public void LeaveOrig(Sim sim, bool userExited, StateMachineClient stateMachine) { }
        }

        // ---- trampolinelevel -----------------------------------------------------------------------------------------------

        public class ShrJumpHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                try
                {
                    Skill k = (Skill)sShrSkill.GetValue(this);
                    if (k == null) return;
                    Delegate all = (Delegate)sShrEvent.GetValue(k), mine = null;
                    if (all == null) return;
                    foreach (Delegate d in all.GetInvocationList()) if (d.Target == (object)this) mine = d;
                    if (mine == null || !ShrTry("trampolinelevel", kShrJump)) return;
                    sShrEvent.SetValue(k, Delegate.Remove(all, mine));
                    all = (Delegate)sShrEvent.GetValue(k);
                    bool gone = true;
                    if (all != null) foreach (Delegate d in all.GetInvocationList()) gone &= d.Target != (object)this;
                    ShrDone(gone, kShrJump);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShrJump + 2]++; }
            }
            public void CleanupOrig() { }
        }

        // ---- pensiontravel -------------------------------------------------------------------------------------------------

        public class ShrTripHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    ActiveCareer c = (object)this as ActiveCareer;
                    if (c != null)
                    {
                        writer.WriteInt32(sShrEarnedId, (int)sShrEarned.GetValue(c));  // also with the switch off: the import only counts then
                        writer.WriteInt64(sShrLeftId, c.mDateLeftOccupation.Ticks);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShrPension + 2]++; }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    ActiveCareer c = (object)this as ActiveCareer;
                    int earned;
                    if (c == null || !reader.ReadInt32(sShrEarnedId, out earned, 0) || earned <= (int)sShrEarned.GetValue(c) || !ShrTry("pensiontravel", kShrPension)) return r;
                    sShrEarned.SetValue(c, earned);
                    long left;
                    if (reader.ReadInt64(sShrLeftId, out left, 0L) && left != 0L) c.mDateLeftOccupation = new DateAndTime(left);
                    uint age;
                    if (reader.ReadUint32(kShrAgeKey, out age, 0u) && age != 0u) c.mAgeWhenJobFirstStarted = (CASAgeGenderFlags)age;  // EA reads it and stores the id of a boss instead
                    ShrDone((int)sShrEarned.GetValue(c) == earned, kShrPension);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShrPension + 2]++; }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }
    }
}
