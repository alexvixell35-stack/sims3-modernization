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
        const int kGstGame = 104120, kGstSound = 104123, kGstConcert = 104126, kGstPong = 104129, kGstFx = 104132, kGstTime = 104135, kGstBall = 104138, kGstRefused = 104141;
        const BindingFlags kGstAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GstDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GstTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GstDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GstHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sGstSport = typeof(Stadium).GetNestedType("PlayCollegiateSport", kGstAll), sGstPong = typeof(PingPongTable).GetNestedType("PlayJuicePong", kGstAll),
            sGstArcade = typeof(CocktailTableArcadeMachine).GetNestedType("PlayGame", kGstAll), sGstPool = typeof(PoolTable).GetNestedType("PlayPool", kGstAll), sGstPoolWith = typeof(PoolTable).GetNestedType("PlayPoolWith", kGstAll);
        static readonly string[] kGstSame = { "kDaysToPlayGame", "kGameStartTime", "kGameKickoffMinutes", "kGameLength" };  // EA has the four under the same names in both classes
        static readonly FieldInfo[] sGstPro = GstFields(typeof(ProSports)), sGstCampus = GstFields(sGstSport);
        static readonly FieldInfo sGstShow = typeof(Stadium).GetField("mShowType", kGstAll), sGstScore = typeof(Stadium).GetField("mGameScoreHandle", kGstAll),
            sGstSwapped = sGstPong == null ? null : sGstPong.GetField("mSwapped", kGstAll), sGstScoreX = sGstPong == null ? null : sGstPong.GetField("ScoreX", kGstAll), sGstScoreY = sGstPong == null ? null : sGstPong.GetField("ScoreY", kGstAll),
            sGstMaterials = typeof(CocktailTableArcadeMachine).GetField("kMaterialStates", kGstAll), sGstState = typeof(CocktailTableArcadeMachine).GetField("mCurrentScreenState", kGstAll),
            sGstPassed = typeof(CocktailTableArcadeMachine).GetField("mGameTimePassed", kGstAll), sGstSeats = typeof(CocktailTableArcadeMachine).GetField("mPlayers", kGstAll),
            sGstShooter = typeof(PoolTable).GetField("mCurrentShooter", kGstAll), sGstFailed = typeof(PoolTable).GetField("mFailedShots", kGstAll), sGstExpected = typeof(PoolTable).GetField("mExpectedPlayers", kGstAll);
        static readonly FieldInfo sGstSeatSim = sGstSeats == null ? null : sGstSeats.FieldType.GetElementType().GetField("Player", kGstAll);
        static readonly MethodInfo sGstEndSound = typeof(Stadium).GetMethod("EndGameSounds", kGstAll), sGstUnregister = typeof(PoolTable).GetMethod("UnregisterSim", kGstAll);

        static FieldInfo[] GstFields(Type t)
        {
            FieldInfo[] r = new FieldInfo[kGstSame.Length];
            for (int i = 0; i < r.Length; i++) { r[i] = t == null ? null : t.GetField(kGstSame[i], kGstAll); if (r[i] == null) return null; }
            return r;
        }

        static void ApplyStadiumAndTables()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("campusgame") && GstHave("campusgame", sGstPro, "ProSports.kDaysToPlayGame ..") && GstHave("campusgame", sGstCampus, "Stadium.PlayCollegiateSport.kDaysToPlayGame .."))
            {
                Patch(typeof(Stadium.AttendGame), "SharedAttendTest", new Type[] { typeof(Sim), typeof(Stadium), typeof(bool), tip }, typeof(GstAttendHook), "TestHook", "TestOrig");
                Patch(typeof(Stadium.AttendGame), "ConfigureInteraction", Type.EmptyTypes, typeof(GstStageHook), "StageHook", "StageOrig");
                Patch(typeof(Stadium.AttendGame), "GetInteractionName", Type.EmptyTypes, typeof(GstNameHook), "NameHook", "NameOrig");
                Patch(typeof(Stadium), "PerformConcertAllowed", new Type[] { tip }, typeof(GstPerformHook), "MayHook", "MayOrig");
                Patch(typeof(Stadium), "ClassesAllowedNow", new Type[] { typeof(float), tip }, typeof(GstClassHook), "MayHook", "MayOrig");
                Patch(typeof(Stadium), "IsGameHappening", Type.EmptyTypes, typeof(GstNowHook), "NowHook", "NowOrig");
                Patch(typeof(Stadium), "OnStartupRabbitHole", Type.EmptyTypes, typeof(GstStartHook), "StartHook", "StartOrig");
            }
            if (ShortcutOn("campussound") && GstHave("campussound", sGstSport, "Stadium.PlayCollegiateSport") && GstHave("campussound", sGstEndSound, "Stadium.EndGameSounds") && GstHave("campussound", sGstScore, "Stadium.mGameScoreHandle"))
                Patch(sGstSport, "InRabbitHole", Type.EmptyTypes, typeof(GstSportHook), "InHook", "InOrig");
            if ((ShortcutOn("concertopen") || ShortcutOn("campusgame")) && GstHave("concertopen", sGstShow, "Stadium.mShowType"))
                Patch(typeof(Stadium), "IsOpenAt", new Type[] { typeof(float) }, typeof(GstOpenHook), "OpenHook", "OpenOrig");
            if (ShortcutOn("juicepongwin") && GstHave("juicepongwin", sGstSwapped, "PlayJuicePong.mSwapped") && GstHave("juicepongwin", sGstScoreX, "PlayJuicePong.ScoreX") && GstHave("juicepongwin", sGstScoreY, "PlayJuicePong.ScoreY"))
                Patch(typeof(InteractionInstance), "FinishLinkedInteraction", new Type[] { typeof(bool) }, typeof(GstPongHook), "FinishHook", "FinishOrig");
            if (ShortcutOn("arcadetablefx") && GstHave("arcadetablefx", sGstMaterials, "CocktailTableArcadeMachine.kMaterialStates") && GstHave("arcadetablefx", sGstState, "CocktailTableArcadeMachine.mCurrentScreenState"))
                Patch(typeof(CocktailTableArcadeMachine), "SetScreenState", new Type[] { typeof(CocktailTableArcadeMachine.ScreenState), typeof(Slot) }, typeof(GstFxHook), "StateHook", "StateOrig");
            if (ShortcutOn("arcadetabletime") && GstHave("arcadetabletime", sGstArcade, "CocktailTableArcadeMachine.PlayGame") && GstHave("arcadetabletime", sGstPassed, "CocktailTableArcadeMachine.mGameTimePassed") && GstHave("arcadetabletime", sGstSeatSim, "CocktailTableArcadeMachine.PlayerInfo.Player"))
                Patch(sGstArcade, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(GstTimeHook), "LoopHook", "LoopOrig");
            if (ShortcutOn("poolblocked") && GstHave("poolblocked", sGstShooter, "PoolTable.mCurrentShooter") && GstHave("poolblocked", sGstFailed, "PoolTable.mFailedShots"))
                Patch(typeof(PoolTable), "DoAction", new Type[] { typeof(Sim), typeof(StateMachineClient) }, typeof(GstBallHook), "ActHook", "ActOrig");
            if (ShortcutOn("poolrefused") && GstHave("poolrefused", sGstPoolWith, "PoolTable.PlayPoolWith") && GstHave("poolrefused", sGstPool, "PoolTable.PlayPool") && GstHave("poolrefused", sGstExpected, "PoolTable.mExpectedPlayers") && GstHave("poolrefused", sGstUnregister, "PoolTable.UnregisterSim"))
                Patch(sGstPoolWith, "Run", Type.EmptyTypes, typeof(GstRefusedHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is a stadium that EA calls open really open? concert: it counts as open for the concert of the evening only.
        internal static bool GstOpen(bool ea, bool concert, bool game, bool evening) { return ea && (!concert || game || evening); }

        // Does the noise go on after a player has left? score: the game of the day is running. other: another player practises.
        internal static bool GstNoise(bool score, bool other) { return score || other; }

        // Has a pool player tried often enough? EA counts to three and then answers "no", which nobody reads.
        internal static bool GstGivesUp(bool shooter, int failed, bool answer) { return shooter && failed >= 3 && !answer; }

        // ---- campusgame --------------------------------------------------------------------------------------------------

        static bool sGstIn;
        public static bool sGstTest;  // set by the forced repro only: as if the world were the University
        static bool GstUniversity() { return sGstTest || GameUtils.IsUniversityWorld(); }

        // EA's questions about the next game read four values of the professional league. At University, for the length of one
        // question, they are the four values EA has for the campus games. Nothing in between waits.
        static object[] GstTerm()
        {
            if (sGstIn || !GstUniversity() || !GstTry("campusgame", kGstGame)) return null;
            object[] was = new object[sGstPro.Length];
            for (int i = 0; i < was.Length; i++) { was[i] = sGstPro[i].GetValue(null); sGstPro[i].SetValue(null, sGstCampus[i].GetValue(null)); }
            sGstIn = true;
            PatchCounters()[kGstGame + 1]++;
            return was;
        }

        static void GstTermOver(object[] was)
        {
            if (was == null) return;
            for (int i = 0; i < was.Length; i++) sGstPro[i].SetValue(null, was[i]);
            sGstIn = false;
        }

        public class GstAttendHook
        {
            public static bool TestHook(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstTerm();
                try { return TestOrig(a, target, hasMoney, ref tip); }
                finally { GstTermOver(t); }
            }
            public static bool TestOrig(Sim a, Stadium target, bool hasMoney, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstStageHook
        {
            public void StageHook()
            {
                object[] t = GstTerm();
                try { StageOrig(); }
                finally { GstTermOver(t); }
            }
            public void StageOrig() { }
        }

        public class GstNameHook
        {
            public string NameHook()
            {
                object[] t = GstTerm();
                try { return NameOrig(); }
                finally { GstTermOver(t); }
            }
            public string NameOrig() { return null; }
        }

        public class GstPerformHook
        {
            public bool MayHook(ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstTerm();
                try { return MayOrig(ref tip); }
                finally { GstTermOver(t); }
            }
            public bool MayOrig(ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstClassHook
        {
            public bool MayHook(float duration, ref GreyedOutTooltipCallback tip)
            {
                object[] t = GstTerm();
                try { return MayOrig(duration, ref tip); }
                finally { GstTermOver(t); }
            }
            public bool MayOrig(float duration, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class GstNowHook
        {
            public bool NowHook()
            {
                object[] t = GstTerm();
                try { return NowOrig(); }
                finally { GstTermOver(t); }
            }
            public bool NowOrig() { return false; }
        }

        public class GstStartHook
        {
            public void StartHook()
            {
                StartOrig();
                if (GstUniversity()) GstOneAd((RabbitHole)(object)this);
            }
            public void StartOrig() { }
        }

        // EA offers "go and watch" twice there, so it weighs double.
        static void GstOneAd(RabbitHole hole)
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
                    if (!GstTry("campusgame", kGstGame)) return;
                    ads.RemoveAt(i--);
                    PatchCounters()[kGstGame + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstGame + 2]++; }
        }

        // ---- concertopen -------------------------------------------------------------------------------------------------

        public class GstOpenHook
        {
            public bool OpenHook(float hours24)
            {
                object[] t = sGstPro == null || sGstCampus == null ? null : GstTerm();
                try
                {
                    bool r = OpenOrig(hours24), concert = (ShowVenue.ShowTypes)sGstShow.GetValue(this) == ShowVenue.ShowTypes.kConcert;
                    bool game = ProSports.IsTodayGameDay() && hours24 >= ProSports.GameStartTime && hours24 <= ProSports.GameEndTime;
                    // EA's own hours for "the doors are open"
                    bool evening = SimClock.IsTimeBetweenTimes(hours24, ShowVenue.EveningShowStartHour, ShowVenue.EveningShowStartHour + ShowVenue.EveningShowDurationHours - ShowVenue.AttendInteractionDurationMinutes / 60f);
                    if (GstOpen(r, concert, game, evening) == r || !GstTry("concertopen", kGstConcert)) return r;
                    PatchCounters()[kGstConcert + 1]++;
                    return false;
                }
                finally { GstTermOver(t); }
            }
            public bool OpenOrig(float hours24) { return false; }
        }

        // ---- campussound -------------------------------------------------------------------------------------------------

        static void GstQuiet(InteractionInstance i)
        {
            try
            {
                Stadium s = i.Target as Stadium;
                if (s == null || i.InstanceActor == null || !i.InstanceActor.IsSelectable) return;  // EA starts it for these only
                bool other = false;
                foreach (Sim x in s.ActorsUsingMe) if (x != null && x != i.InstanceActor && x.IsSelectable && x.CurrentInteraction != null && x.CurrentInteraction.GetType() == sGstSport) other = true;
                if (GstNoise(!((AlarmHandle)sGstScore.GetValue(s)).Equals(AlarmHandle.kInvalidHandle), other) || !GstTry("campussound", kGstSound)) return;
                ((GstVoidFn)Bind(typeof(GstVoidFn), s, sGstEndSound))();
                PatchCounters()[kGstSound + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstSound + 2]++; }
        }
        delegate void GstVoidFn();

        public class GstSportHook
        {
            public bool InHook()
            {
                bool r = InOrig();
                GstQuiet((InteractionInstance)(object)this);
                return r;
            }
            public bool InOrig() { return false; }
        }

        // ---- juicepongwin ------------------------------------------------------------------------------------------------

        // Between the last throw and the end EA only picks one of two exits: "x wins" for six points of the guest, "y wins" for
        // six of the host. Host and guest change x and y at each throw, so that is right only after a throw of the host.
        static void GstWinner(object game)
        {
            try
            {
                int x = (int)sGstScoreX.GetValue(game), y = (int)sGstScoreY.GetValue(game);
                if (x < 6 && y < 6 || (bool)sGstSwapped.GetValue(game) || !GstTry("juicepongwin", kGstPong)) return;
                sGstScoreX.SetValue(game, y);
                sGstScoreY.SetValue(game, x);
                PatchCounters()[kGstPong + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstPong + 2]++; }
        }

        public class GstPongHook
        {
            public void FinishHook(bool isMaster)
            {
                if (isMaster && GetType() == sGstPong) GstWinner(this);
                FinishOrig(isMaster);
            }
            public void FinishOrig(bool isMaster) { }
        }

        // ---- arcadetablefx, arcadetabletime ------------------------------------------------------------------------------

        public class GstFxHook
        {
            public void StateHook(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint)
            {
                bool win = state == CocktailTableArcadeMachine.ScreenState.Win;
                if (!win && state != CocktailTableArcadeMachine.ScreenState.Lose || !GstTry("arcadetablefx", kGstFx)) { StateOrig(state, fxJoint); return; }
                // EA's steps with the names the right way round
                CocktailTableArcadeMachine m = (CocktailTableArcadeMachine)(object)this;
                sGstState.SetValue(m, state);
                m.SetMaterial(((string[])sGstMaterials.GetValue(null))[(int)state]);
                m.StopAndCleanupFX();
                VisualEffect.FireOneShotEffect(win ? m.WinScreenFXName : m.LoseScreenFXName, m, fxJoint, VisualEffect.TransitionType.SoftTransition);
                PatchCounters()[kGstFx + 1]++;
            }
            public void StateOrig(CocktailTableArcadeMachine.ScreenState state, Slot fxJoint) { }
        }

        static void GstHalf(InteractionInstance i, float minutes)
        {
            try
            {
                CocktailTableArcadeMachine m = i.Target as CocktailTableArcadeMachine;
                if (m == null) return;
                foreach (object seat in (Array)sGstSeats.GetValue(m)) if (sGstSeatSim.GetValue(seat) == null) return;  // one player: EA's clock is right
                if (!GstTry("arcadetabletime", kGstTime)) return;
                sGstPassed.SetValue(m, (float)sGstPassed.GetValue(m) - minutes / 2f);  // each of the two adds the whole time
                PatchCounters()[kGstTime + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstTime + 2]++; }
        }

        public class GstTimeHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                GstHalf((InteractionInstance)(object)this, loopData.mDeltaTime);
                LoopOrig(smc, loopData);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }

        // ---- poolblocked, poolrefused ------------------------------------------------------------------------------------

        public class GstBallHook
        {
            public bool ActHook(Sim sim, StateMachineClient smc)
            {
                bool shooter = sim != null && ReferenceEquals(sGstShooter.GetValue(this), sim);
                int failed = shooter ? (int)sGstFailed.GetValue(this) : 0;
                bool r = ActOrig(sim, smc);
                if (!GstGivesUp(shooter, failed, r) || !GstTry("poolblocked", kGstBall)) return r;
                sim.AddExitReason(ExitReason.Finished);  // EA's loop ends on it, and the others see that the shooter has left
                GstDone(sim.HasExitReason(ExitReason.Finished), kGstBall);
                return r;
            }
            public bool ActOrig(Sim sim, StateMachineClient smc) { return false; }
        }
        delegate void GstLeaveFn(Sim sim, bool userExited, StateMachineClient stateMachine);

        static void GstNotComing(PoolTable table, Sim host)
        {
            try
            {
                List<Sim> expected = sGstExpected.GetValue(table) as List<Sim>;
                if (expected == null) return;
                foreach (Sim s in new List<Sim>(expected))
                {
                    if (s == null || s == host) continue;
                    bool comes = false;
                    if (!s.HasBeenDestroyed && s.InteractionQueue != null)
                        foreach (InteractionInstance i in s.InteractionQueue.InteractionList) comes |= i != null && i.Target == table && i.GetType() == sGstPool;
                    if (comes || !GstTry("poolrefused", kGstRefused)) continue;
                    ((GstLeaveFn)Bind(typeof(GstLeaveFn), table, sGstUnregister))(s, true, null);  // what EA does when he cancels before he has begun
                    GstDone(!expected.Contains(s), kGstRefused);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGstRefused + 2]++; }
        }

        public class GstRefusedHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                InteractionInstance i = (InteractionInstance)(object)this;
                PoolTable t = i.Target as PoolTable;
                if (r && t != null) GstNotComing(t, i.InstanceActor);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
