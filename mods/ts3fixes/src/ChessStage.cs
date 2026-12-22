using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // chessstage (tuning kChessStage, default off; local 2026-12-03).
    // Natural runs: npcstallend cancelled ChessTable+PracticeChess 2223 times in 49 of 73 one-hour jobs (its top entry).
    // [verified, decompiled] ChessTable.PracticeChess.ConfigureInteraction gives the game two stages: a ChessTimedStage of
    // ChessTable.kTimeToCompleteStage hours (3 in the shipped tuning) and a skill stage. SetStages makes the timed stage
    // the active one through the field, so nothing starts it. A TimedStage counts only after Start() (mbTimerActive), and
    // Start is called from InteractionInstance.StartStages and from the ActiveStage setter (a stage picked in the UI) only.
    // No ChessTable method calls StartStages (callgraph: 267 callers, none in ChessTable; 228 of the 236 classes that
    // build a TimedStage start it in their own type family). So CompletionFraction stays 0, UpdateLoop never adds
    // ExitReason.StageComplete, and the game's own 3-hour end never comes. What is left: the fun exit (Fun +15, and only
    // with live motives), the stress exit, and for a low-LOD Sim EA's low-LOD cap (360 min by day).
    // Fix: PracticeChess.Run starts the active timed stage first (TimedStage.Start, the call EA's ActiveStage setter makes;
    // it does nothing on a running timer). EA's UpdateLoop then ends the game with StageComplete after the tuned hours and
    // EA's Run finishes as for any other exit (commodities, Exit animation, the opponent's TwoPlayerGame step).
    // Scope: autonomous games only (Autonomous, or priority level Autonomous or lower: EA's own test for its autonomous
    // exits), of every Sim: this is EA's own exit path, so household Sims playing on their own get it too. A game the
    // player directed, and the opponent a directed challenge pulled in, stay as shipped: EA's shipped game never ends
    // those after 3 hours, so this fix does not either. PlayChessWithDeath has its own stages and is never autonomous.
    // Counters [108004] timed stages started, [108005] unstarted stage seen with the switch off.
    // Stage end (local 2026-12-04): with the timer started, npcstallend still ended games at 3.0-3.2 sim-hours (natural run
    // 1204a: IP 31), and ChessStageCheck("live") found every running game autonomous with its timer running.
    // [verified, decompiled] UpdateLoop adds StageComplete only between two calls of PracticeChessDelegate, and the delegate
    // has a wait of its own: it loops (Simulator.Sleep(0)) until the table's next move time passes the time it read on
    // entry, or the Sim has an exit reason. A winner waits there for the loser's new game (mSimThatJustWon), a player for
    // the opponent's move, and each move adds 8-12 minutes to the old move time, not to now. A game held in that wait never
    // reaches UpdateLoop, so a started stage cannot end it. So when the fix starts a stage it also sets one alarm for the
    // stage's end (+1 sim-minute): a game still on that stage then gets EA's own exit reason, StageComplete, which ends the
    // wait (HasExitReason) and the loop (ExitReason.Default), and EA's Run finishes as for EA's own stage end. Which wait
    // held the game goes to the log (capped).
    // Counters [108006] games ended at their stage end, [108007] games already over by then (EA's stage end or any other exit),
    // [108008] of [108006]: the Sim was waiting on the other player (winner flag set, or the opponent's turn).
    public static partial class Fixes
    {
        static readonly Type sChsType = typeof(ChessTable).GetNestedType("PracticeChess", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sChsTimer = B12F(typeof(TimedStage), "mbTimerActive");
        static readonly FieldInfo sChsNextMove = B12F(typeof(ChessTable), "mTimeForNextMove");
        static readonly FieldInfo sChsJustWon = B12F(typeof(ChessTable), "mSimThatJustWon");
        static readonly FieldInfo sChsHours = B12F(typeof(ChessTable), "kTimeToCompleteStage");
        static readonly MethodInfo sChsOpponent = typeof(ChessTable).GetMethod("GetOpponentSim", kB11All, null, new Type[] { typeof(Sim) }, null);
        static readonly MethodInfo sChsMyTurn = typeof(ChessTable).GetMethod("IsItMyTurn", kB11All, null, new Type[] { typeof(Sim) }, null);
        static int sChsLines;

        static void ApplyChessStage()
        {
            if (sChsType == null || sChsTimer == null) { AppliedLog().Add("chessstage: not found: " + (sChsType == null ? "ChessTable+PracticeChess " : "") + (sChsTimer == null ? "TimedStage.mbTimerActive" : "")); return; }
            Patch(typeof(ChessTable).GetNestedType("PracticeChess", BindingFlags.Public | BindingFlags.NonPublic), "Run", Type.EmptyTypes, typeof(ChessStageHook), "RunHook", "RunOrig");
        }

        // true: an autonomous game whose active stage is a timed stage that nobody started
        internal static bool ChsStart(bool autonomous, bool timedStage, bool timerRunning) { return autonomous && timedStage && !timerRunning; }

        public class ChessStageHook
        {
            public bool RunHook()
            {
                try
                {
                    InteractionInstance ii = (InteractionInstance)(object)this;
                    TimedStage st = ii.ActiveStage as TimedStage;
                    bool auto = ii.Autonomous || ii.GetPriority().Level <= InteractionPriorityLevel.Autonomous;
                    if (ChsStart(auto, st != null, st != null && (bool)sChsTimer.GetValue(st)))
                    {
                        if (ShortcutOn("chessstage")) { st.Start(); PatchCounters()[108004]++; ChsArm(ii, st, ChsStageMinutes() + 1f); }
                        else PatchCounters()[108005]++;
                    }
                }
                catch (Exception) { }  // EA's Run runs as before
                return RunOrig();
            }

            public bool RunOrig() { return false; }  // receives ChessTable+PracticeChess.Run
        }

        static float ChsStageMinutes()
        {
            float h = sChsHours != null ? Convert.ToSingle(sChsHours.GetValue(null)) : 3f;
            return (h > 0f && h < 1000f ? h : 3f) * 60f;
        }

        // 0: the game is over (or left the stage), 1: not due yet, look again, 2: due, still playing: StageComplete
        internal static int ChsDueDecide(bool stillPlaying, bool sameStage, bool complete)
        {
            if (!stillPlaying || !sameStage) return 0;
            return complete ? 2 : 1;
        }

        static void ChsArm(InteractionInstance ii, TimedStage st, float minutes)
        {
            Sim a = ii.InstanceActor;
            if (a == null || AlarmManager.Global == null) return;
            AlarmManager.Global.AddAlarm(minutes, TimeUnit.Minutes, delegate { try { ChsDue(ii, st, a); } catch (Exception) { } },
                "Ts3Fixes.ChessStage", AlarmType.NeverPersisted, null);
        }

        static void ChsDue(InteractionInstance ii, TimedStage st, Sim a)
        {
            bool playing = !a.HasBeenDestroyed && object.ReferenceEquals(a.CurrentInteraction, ii);
            int v = ChsDueDecide(playing, object.ReferenceEquals(ii.ActiveStage, st), playing && st.IsComplete(ii));
            if (v == 0) { PatchCounters()[108007]++; return; }
            if (v == 1) { ChsArm(ii, st, 15f); return; }  // no chess code pauses the stage; look again
            if (!ShortcutOn("chessstage") || a.HasExitReason()) return;
            string wait = ChsWait(ii.Target as ChessTable, a);
            a.AddExitReason(ExitReason.StageComplete);
            PatchCounters()[108006]++;
            if (wait.StartsWith("winner") || wait.StartsWith("opponent")) PatchCounters()[108008]++;
            if (sChsLines++ < 60)
                DiagLine("chessstage: game at its stage end (" + SimClock.ElapsedTime(TimeUnit.Hours, ii.InteractionStartedAt).ToString("0.0")
                    + " h), " + (HouseholdExempt(a) ? "household" : "NPC") + ", " + wait + ": StageComplete");
        }

        // which part of PracticeChessDelegate's move wait the Sim is in (read-only)
        static string ChsWait(ChessTable t, Sim a)
        {
            if (t == null) return "no table";
            Sim won = sChsJustWon != null ? sChsJustWon.GetValue(t) as Sim : null;
            Sim opp = sChsOpponent != null ? sChsOpponent.Invoke(t, new object[] { a }) as Sim : null;
            bool mine = sChsMyTurn == null || (bool)sChsMyTurn.Invoke(t, new object[] { a });
            float behind = sChsNextMove != null ? SimClock.ElapsedTime(TimeUnit.Minutes) - Convert.ToSingle(sChsNextMove.GetValue(t)) : 0f;
            string clock = "move time " + behind.ToString("0") + " min behind";
            if (won == a) return "winner waiting for a new game" + (opp == null ? " (no opponent)" : "") + ", " + clock;
            if (opp != null && !mine) return "opponent's turn, " + clock;
            return (opp == null ? "solo" : "own turn") + ", " + clock;
        }

        // repro chessstage-check: the decision with controls, EA's stage rule on a real TimedStage (read-only: a stage of
        // its own, in no interaction), the hook's live path, and the counters
        public static object ChessStageCheck(string what)
        {
            if (what == "live") return ChsLive();
            bool f = false, c = false;
            try
            {
                TimedStage st = new TimedStage("chessstage-check", 180f, false, true, false);
                bool idle = !(bool)sChsTimer.GetValue(st) && !st.IsComplete(null);  // not started: never complete
                st.Start();
                f = ChsStart(true, true, false) && idle && (bool)sChsTimer.GetValue(st) && ChsDueDecide(true, true, true) == 2;
                c = !ChsStart(false, true, false) && !ChsStart(true, false, false) && !ChsStart(true, true, true)
                    && ChsDueDecide(false, true, true) == 0 && ChsDueDecide(true, false, true) == 0 && ChsDueDecide(true, true, false) == 1;
            }
            catch (Exception) { }
            return B12Check(what, "chessstage", 108004, new string[] { "timed stages started", "unstarted stage seen (switch off)" },
                CkLive("chessstage"), "autonomous game, timed stage not started: started", f, "player-directed, no timed stage, or timer running: EA's Run", c);
        }

        // ChessStageCheck("live"), read-only: the chess games running now, to see which ones the fix skips
        // (natural run 1203a: npcstallend still ended games at 3 sim-hours with the switch on). No Sim names.
        static string ChsLive()
        {
            if (sChsType == null || sChsTimer == null) return "chessstage live: members not found";
            int n = 0, auto = 0, running = 0, late = 0;
            List<string> rows = new List<string>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                InteractionInstance ii = s.CurrentInteraction;
                if (ii == null || !sChsType.IsInstanceOfType(ii)) continue;
                n++;
                TimedStage st = ii.ActiveStage as TimedStage;
                bool on = st != null && (bool)sChsTimer.GetValue(st);
                InteractionPriorityLevel lvl = ii.GetPriority().Level;
                bool a = ii.Autonomous || lvl <= InteractionPriorityLevel.Autonomous;
                float h = SimClock.ElapsedTime(TimeUnit.Hours, ii.InteractionStartedAt);
                if (a) auto++;
                if (on) running++;
                if (on && h > 3.1f) late++;  // started and past EA's 3-hour stage, still playing: UpdateLoop did not end it
                if (rows.Count < 12)
                    rows.Add("autonomous " + ii.Autonomous + ", priority " + lvl + ", stage " + (ii.ActiveStage == null ? "none" : ii.ActiveStage.GetType().Name)
                        + ", timer " + on + ", " + h.ToString("0.0") + " h, " + (HouseholdExempt(s) ? "household" : "NPC") + ", " + ChsWait(ii.Target as ChessTable, s));
            }
            int[] k = PatchCounters();
            return "chessstage live: " + n + " games, " + auto + " autonomous by EA's test, " + running + " timers running, " + late + " running past 3.1 h"
                + "; stage ends so far: ended 108006=" + k[108006] + ", already over 108007=" + k[108007] + ", waiting on the other player 108008=" + k[108008]
                + (rows.Count > 0 ? "; " + string.Join("; ", rows.ToArray()) : "");
        }
    }
}
