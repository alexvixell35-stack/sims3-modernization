using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The stadium and the game tables (docs/11702). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   campusgame       [104120-104122] at University the stadium opens for the campus games, not on the days of the professionals
    //   campussound      [104123-104125] the noise of a campus game ends with the game
    //   concertopen      [104126-104128] on a concert day the stadium counts as open in the evening, not from 10:00 to 10:00 of the next day
    //   juicepongwin     [104129-104131] juice pong: the winner celebrates, whoever threw last
    //   arcadetablefx    [104132-104134] the arcade table shows "win" for a win and "lose" for a loss
    //   arcadetabletime  [104135-104137] two players at the arcade table play as long as one
    //   poolblocked      [104138-104140] pool: a player who cannot reach the ball three times ends the game
    //   poolrefused      [104141-104143] pool: a player who never comes is not waited for
    public static partial class Fixes
    {
        const int kGstqGame = 104120, kGstqSound = 104123, kGstqConcert = 104126, kGstqPong = 104129, kGstqFx = 104132, kGstqTime = 104135, kGstqBall = 104138, kGstqRefused = 104141;
        const BindingFlags kGstqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GstqDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GstqTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GstqDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GstqHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sGstqSport = typeof(Stadium).GetNestedType("PlayCollegiateSport", kGstqAll), sGstqPong = typeof(PingPongTable).GetNestedType("PlayJuicePong", kGstqAll),
            sGstqArcade = typeof(CocktailTableArcadeMachine).GetNestedType("PlayGame", kGstqAll), sGstqPool = typeof(PoolTable).GetNestedType("PlayPool", kGstqAll), sGstqPoolWith = typeof(PoolTable).GetNestedType("PlayPoolWith", kGstqAll);
        static readonly string[] kGstqSame = { "kDaysToPlayGame", "kGameStartTime", "kGameKickoffMinutes", "kGameLength" };  // EA has the four under the same names in both classes
        static readonly FieldInfo[] sGstqPro = GstqFields(typeof(ProSports)), sGstqCampus = GstqFields(sGstqSport);
        static readonly FieldInfo sGstqShow = typeof(Stadium).GetField("mShowType", kGstqAll), sGstqScore = typeof(Stadium).GetField("mGameScoreHandle", kGstqAll),
            sGstqSwapped = sGstqPong == null ? null : sGstqPong.GetField("mSwapped", kGstqAll), sGstqScoreX = sGstqPong == null ? null : sGstqPong.GetField("ScoreX", kGstqAll), sGstqScoreY = sGstqPong == null ? null : sGstqPong.GetField("ScoreY", kGstqAll),
            sGstqMaterials = typeof(CocktailTableArcadeMachine).GetField("kMaterialStates", kGstqAll), sGstqState = typeof(CocktailTableArcadeMachine).GetField("mCurrentScreenState", kGstqAll),
            sGstqPassed = typeof(CocktailTableArcadeMachine).GetField("mGameTimePassed", kGstqAll), sGstqSeats = typeof(CocktailTableArcadeMachine).GetField("mPlayers", kGstqAll),
            sGstqShooter = typeof(PoolTable).GetField("mCurrentShooter", kGstqAll), sGstqFailed = typeof(PoolTable).GetField("mFailedShots", kGstqAll), sGstqExpected = typeof(PoolTable).GetField("mExpectedPlayers", kGstqAll);
        static readonly FieldInfo sGstqSeatSim = sGstqSeats == null ? null : sGstqSeats.FieldType.GetElementType().GetField("Player", kGstqAll);
        static readonly MethodInfo sGstqEndSound = typeof(Stadium).GetMethod("EndGameSounds", kGstqAll), sGstqUnregister = typeof(PoolTable).GetMethod("UnregisterSim", kGstqAll);

        static FieldInfo[] GstqFields(Type t)
        {
            FieldInfo[] r = new FieldInfo[kGstqSame.Length];
            for (int i = 0; i < r.Length; i++) { r[i] = t == null ? null : t.GetField(kGstqSame[i], kGstqAll); if (r[i] == null) return null; }
            return r;
        }

        static void ApplyStadiumAndTables()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("campusgame") && GstqHave("campusgame", sGstqPro, "ProSports.kDaysToPlayGame ..") && GstqHave("campusgame", sGstqCampus, "Stadium.PlayCollegiateSport.kDaysToPlayGame .."))
            {
                Patch(typeof(Stadium.AttendGame), "SharedAttendTest", new Type[] { typeof(Sim), typeof(Stadium), typeof(bool), tip }, typeof(GstqAttendHook), "TestHook", "TestOrig");
                Patch(typeof(Stadium.AttendGame), "ConfigureInteraction", Type.EmptyTypes, typeof(GstqStageHook), "StageHook", "StageOrig");
                Patch(typeof(Stadium.AttendGame), "GetInteractionName", Type.EmptyTypes, typeof(GstqNameHook), "NameHook", "NameOrig");
                Patch(typeof(Stadium), "PerformConcertAllowed", new Type[] { tip }, typeof(GstqPerformHook), "MayHook", "MayOrig");
                Patch(typeof(Stadium), "ClassesAllowedNow", new Type[] { typeof(float), tip }, typeof(GstqClassHook), "MayHook", "MayOrig");
                Patch(typeof(Stadium), "IsGameHappening", Type.EmptyTypes, typeof(GstqNowHook), "NowHook", "NowOrig");
                Patch(typeof(Stadium), "OnStartupRabbitHole", Type.EmptyTypes, typeof(GstqStartHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("campussound") && GstqHave("campussound", sGstqSport, "Stadium.PlayCollegiateSport") && GstqHave("campussound", sGstqEndSound, "Stadium.EndGameSounds") && GstqHave("campussound", sGstqScore, "Stadium.mGameScoreHandle"))
                Patch(sGstqSport, "InRabbitHole", Type.EmptyTypes, typeof(GstqSportHook), "InHook", "InOrig");
            if ((ShortcutOn("concertopen") || ShortcutOn("campusgame")) && GstqHave("concertopen", sGstqShow, "Stadium.mShowType"))
                Patch(typeof(Stadium), "IsOpenAt", new Type[] { typeof(float) }, typeof(GstqOpenHook), "OpenHook", "OpenOrig");
            if (ShortcutOn("juicepongwin") && GstqHave("juicepongwin", sGstqSwapped, "PlayJuicePong.mSwapped") && GstqHave("juicepongwin", sGstqScoreX, "PlayJuicePong.ScoreX") && GstqHave("juicepongwin", sGstqScoreY, "PlayJuicePong.ScoreY"))
                Patch(typeof(InteractionInstance), "FinishLinkedInteraction", new Type[] { typeof(bool) }, typeof(GstqPongHook), "FinishHook", "FinishOrig");
            if (ShortcutOn("arcadetablefx") && GstqHave("arcadetablefx", sGstqMaterials, "CocktailTableArcadeMachine.kMaterialStates") && GstqHave("arcadetablefx", sGstqState, "CocktailTableArcadeMachine.mCurrentScreenState"))
                Patch(typeof(CocktailTableArcadeMachine), "SetScreenState", new Type[] { typeof(CocktailTableArcadeMachine.ScreenState), typeof(Slot) }, typeof(GstqFxHook), "StateHook", "StateOrig");
            if (ShortcutOn("arcadetabletime") && GstqHave("arcadetabletime", sGstqArcade, "CocktailTableArcadeMachine.PlayGame") && GstqHave("arcadetabletime", sGstqPassed, "CocktailTableArcadeMachine.mGameTimePassed") && GstqHave("arcadetabletime", sGstqSeatSim, "CocktailTableArcadeMachine.PlayerInfo.Player"))
                Patch(sGstqArcade, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(GstqTimeHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("poolblocked") && GstqHave("poolblocked", sGstqShooter, "PoolTable.mCurrentShooter") && GstqHave("poolblocked", sGstqFailed, "PoolTable.mFailedShots"))
                Patch(typeof(PoolTable), "DoAction", new Type[] { typeof(Sim), typeof(StateMachineClient) }, typeof(GstqBallHook), "ActHook", "ActOrig");
            if (ShortcutOn("poolrefused") && GstqHave("poolrefused", sGstqPoolWith, "PoolTable.PlayPoolWith") && GstqHave("poolrefused", sGstqPool, "PoolTable.PlayPool") && GstqHave("poolrefused", sGstqExpected, "PoolTable.mExpectedPlayers") && GstqHave("poolrefused", sGstqUnregister, "PoolTable.UnregisterSim"))
                Patch(sGstqPoolWith, "Run", Type.EmptyTypes, typeof(GstqRefusedHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is a stadium that EA calls open really open? concert: it counts as open for the concert of the evening only.
        internal static bool GstqOpen(bool ea, bool concert, bool game, bool evening) { return ea && (!concert || game || evening); }

        // Does the noise go on after a player has left? score: the game of the day is running. other: another player practises.
        internal static bool GstqNoise(bool score, bool other) { return score || other; }

        // Has a pool player tried often enough? EA counts to three and then answers "no", which nobody reads.
        internal static bool GstqGivesUp(bool shooter, int failed, bool answer) { return shooter && failed >= 3 && !answer; }

        // ---- campusgame --------------------------------------------------------------------------------------------------

        static bool sGstqIn;
        public static bool sGstqTest;  // set by the forced repro only: as if the world were the University
        static bool GstqUniversity() { return sGstqTest || GameUtils.IsUniversityWorld(); }

        // EA's questions about the next game read four values of the professional league. At University, for the length of one
        // question, they are the four values EA has for the campus games. Nothing in between waits.
        static object[] GstqTerm()
        {
            if (sGstqIn || !GstqUniversity() || !GstqTry("campusgame", kGstqGame)) return null;
            object[] was = new object[sGstqPro.Length];
            for (int i = 0; i < was.Length; i++) { was[i] = sGstqPro[i].GetValue(null); sGstqPro[i].SetValue(null, sGstqCampus[i].GetValue(null)); }
            sGstqIn = true;
            PatchCounters()[kGstqGame + 1]++;
            return was;
        }

        static void GstqTermOver(object[] was)
        {
            if (was == null) return;
            for (int i = 0; i < was.Length; i++) sGstqPro[i].SetValue(null, was[i]);
            sGstqIn = false;
        }

        public class GstqAttendHook
        {
            public static bool TestHook(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstqTerm();
                try { return TestOrig(a, target, hasMoney, ref tip); }
                finally { GstqTermOver(t); }
            }
            public static bool TestOrig(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstqStageHook
        {
            public void StageHook()
            {
                object[] t = GstqTerm();
                try { StageOrig(); }
                finally { GstqTermOver(t); }
            }
            public void StageOrig() { }
        }

        public class GstqNameHook
        {
            public string NameHook()
            {
                object[] t = GstqTerm();
                try { return NameOrig(); }
                finally { GstqTermOver(t); }
            }
            public string NameOrig() { return null; }
        }

        public class GstqPerformHook
        {
            public bool MayHook(ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstqTerm();
                try { return MayOrig(ref tip); }
                finally { GstqTermOver(t); }
            }
            public bool MayOrig(ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstqClassHook
        {
            public bool MayHook(float duration, ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstqTerm();
                try { return MayOrig(duration, ref tip); }
                finally { GstqTermOver(t); }
            }
            public bool MayOrig(float duration, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstqNowHook
        {
            public bool NowHook()
            {
                object[] t = GstqTerm();
                try { return NowOrig(); }
                finally { GstqTermOver(t); }
            }
            public bool NowOrig() { return false; }
        }

        public class GstqStartHook
        {
            public void StartHook()
            {
                StartOrig();
                if (GstqUniversity()) GstqOneAd((RabbitHole)(object)this);
            }
            public void StartOrig() { }
        }

        // EA offers "go and watch" twice there, so it weighs double.
        static void GstqOneAd(RabbitHole hole)
        {
            try
            {
                ArrayList ads = hole.MetaAds;
                bool seen = false;
                for (int i = 0; i < ads.Count; i++)
                {
                    InteractionObjectPair p = ads[i] as InteractionObjectPair;
                    if (p == null || p.InteractionDefinition != Stadium.AutonomouslyAttendGame.Singleton) continue;
                    if (!seen) { seen = true; continue; }
                    if (!GstqTry("campusgame", kGstqGame)) return;
                    ads.RemoveAt(i--);
                    PatchCounters()[kGstqGame + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstqGame + 2]++; }
        }

        // ---- concertopen -------------------------------------------------------------------------------------------------

        public class GstqOpenHook
        {
            public bool OpenHook(float hours24)
            {
                object[] t = sGstqPro == null || sGstqCampus == null ? null : GstqTerm();
                try
                {
                    bool r = OpenOrig(hours24), concert = (ShowVenue.ShowTypes)sGstqShow.GetValue(this) == ShowVenue.ShowTypes.kConcert;
                    bool game = ProSports.IsTodayGameDay() && hours24 >= ProSports.GameStartTime && hours24 <= ProSports.GameEndTime;
                    // EA's own hours for "the doors are open"
                    bool evening = SimClock.IsTimeBetweenTimes(hours24, ShowVenue.EveningShowStartHour, ShowVenue.EveningShowStartHour + ShowVenue.EveningShowDurationHours - ShowVenue.AttendInteractionDurationMinutes / 60f);
                    if (GstqOpen(r, concert, game, evening) == r || !GstqTry("concertopen", kGstqConcert)) return r;
                    PatchCounters()[kGstqConcert + 1]++;
                    return false;
                }
                finally { GstqTermOver(t); }
            }
            public bool OpenOrig(float hours24) { return false; }
        }

        // ---- campussound -------------------------------------------------------------------------------------------------

        static void GstqQuiet(InteractionInstance i)
        {
            try
            {
                Stadium s = i.Target as Stadium;
                if (s == null || i.InstanceActor == null || !i.InstanceActor.IsSelectable) return;  // EA starts it for these only
                bool other = false;
                foreach (Sim x in s.ActorsUsingMe) if (x != null && x != i.InstanceActor && x.IsSelectable && x.CurrentInteraction != null && x.CurrentInteraction.GetType() == sGstqSport) other = true;
                if (GstqNoise(!((AlarmHandle)sGstqScore.GetValue(s)).Equals(AlarmHandle.kInvalidHandle), other) || !GstqTry("campussound", kGstqSound)) return;
                ((GstqVoidFn)Bind(typeof(GstqVoidFn), s, sGstqEndSound))();
                PatchCounters()[kGstqSound + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstqSound + 2]++; }
        }
        delegate void GstqVoidFn();

        public class GstqSportHook
        {
            public bool InHook()
            {
                bool r = InOrig();
                GstqQuiet((InteractionInstance)(object)this);
                return r;
            }
            public bool InOrig() { return false; }
        }

        // ---- juicepongwin ------------------------------------------------------------------------------------------------

        // Between the last throw and the end EA only picks one of two exits: "x wins" for six points of the guest, "y wins" for
        // six of the host. Host and guest change x and y at each throw, so that is right only after a throw of the host.
        static void GstqWinner(object game)
        {
            try
            {
                int x = (int)sGstqScoreX.GetValue(game), y = (int)sGstqScoreY.GetValue(game);
                if (x < 6 && y < 6 || (bool)sGstqSwapped.GetValue(game) || !GstqTry("juicepongwin", kGstqPong)) return;
                sGstqScoreX.SetValue(game, y);
                sGstqScoreY.SetValue(game, x);
                PatchCounters()[kGstqPong + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstqPong + 2]++; }
        }

        public class GstqPongHook
        {
            public void FinishHook(bool isMaster)
            {
                if (isMaster && GetType() == sGstqPong) GstqWinner(this);
                FinishOrig(isMaster);
            }
            public void FinishOrig(bool isMaster) { }
        }

        // ---- arcadetablefx, arcadetabletime ------------------------------------------------------------------------------

        public class GstqFxHook
        {
            public void StateHook(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint)
            {
                bool win = state == CocktailTableArcadeMachine.ScreenState.Win;
                if (!win && state != CocktailTableArcadeMachine.ScreenState.Lose || !GstqTry("arcadetablefx", kGstqFx)) { StateOrig(state, fxJoint); return; }
                // EA's steps with the names the right way round
                CocktailTableArcadeMachine m = (CocktailTableArcadeMachine)(object)this;
                sGstqState.SetValue(m, state);
                m.SetMaterial(((string[])sGstqMaterials.GetValue(null))[(int)state]);
                m.StopAndCleanupFX();
                VisualEffect.FireOneShotEffect(win ? m.WinScreenFXName : m.LoseScreenFXName, m, fxJoint, VisualEffect.TransitionType.SoftTransition);
                PatchCounters()[kGstqFx + 1]++;
            }
            public void StateOrig(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint) { }
        }

        static void GstqHalf(InteractionInstance i, float minutes)
        {
            try
            {
                CocktailTableArcadeMachine m = i.Target as CocktailTableArcadeMachine;
                if (m == null) return;
                foreach (object seat in (Array)sGstqSeats.GetValue(m)) if (sGstqSeatSim.GetValue(seat) == null) return;  // one player: EA's clock is right
                if (!GstqTry("arcadetabletime", kGstqTime)) return;
                sGstqPassed.SetValue(m, (float)sGstqPassed.GetValue(m) - minutes / 2f);  // each of the two adds the whole time
                PatchCounters()[kGstqTime + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstqTime + 2]++; }
        }

        public class GstqTimeHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                GstqHalf((InteractionInstance)(object)this, loopData.mDeltaTime);
                LoopOrig(smc, loopData);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- poolblocked, poolrefused ------------------------------------------------------------------------------------

        public class GstqBallHook
        {
            public bool ActHook(Sim sim, StateMachineClient smc)
            {
                bool shooter = sim != null && ReferenceEquals(sGstqShooter.GetValue(this), sim);
                int failed = shooter ? (int)sGstqFailed.GetValue(this) : 0;
                bool r = ActOrig(sim, smc);
                if (!GstqGivesUp(shooter, failed, r) || !GstqTry("poolblocked", kGstqBall)) return r;
                sim.AddExitReason(ExitReason.Finished);  // EA's loop ends on it, and the others see that the shooter has left
                GstqDone(sim.HasExitReason(ExitReason.Finished), kGstqBall);
                return r;
            }
            public bool ActOrig(Sim sim, StateMachineClient smc) { return false; }
        }
        delegate void GstqLeaveFn(Sim sim, bool userExited, StateMachineClient stateMachine);

        static void GstqNotComing(PoolTable table, Sim host)
        {
            try
            {
                List<Sim> expected = sGstqExpected.GetValue(table) as List<Sim>;
                if (expected == null) return;
                foreach (Sim s in new List<Sim>(expected))
                {
                    if (s == null || s == host) continue;
                    bool comes = false;
                    if (!s.HasBeenDestroyed && s.InteractionQueue != null)
                        foreach (InteractionInstance i in s.InteractionQueue.InteractionList) comes |= i != null && i.Target == table && i.GetType() == sGstqPool;
                    if (comes || !GstqTry("poolrefused", kGstqRefused)) continue;
                    ((GstqLeaveFn)Bind(typeof(GstqLeaveFn), table, sGstqUnregister))(s, true, null);  // what EA does when he cancels before he has begun
                    GstqDone(!expected.Contains(s), kGstqRefused);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstqRefused + 2]++; }
        }

        public class GstqRefusedHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                InteractionInstance i = (InteractionInstance)(object)this;
                PoolTable t = i.Target as PoolTable;
                if (r && t != null) GstqNotComing(t, i.InstanceActor);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
