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
    // Counters [4044] timed stages started, [4045] unstarted stage seen with the switch off.
    public static partial class Fixes
    {
        static readonly Type sChsType = typeof(ChessTable).GetNestedType("PracticeChess", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sChsTimer = B12F(typeof(TimedStage), "mbTimerActive");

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
                        if (ShortcutOn("chessstage")) { st.Start(); PatchCounters()[4044]++; }
                        else PatchCounters()[4045]++;
                    }
                }
                catch (Exception) { }  // EA's Run runs as before
                return RunOrig();
            }

            public bool RunOrig() { return false; }  // receives ChessTable+PracticeChess.Run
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
                f = ChsStart(true, true, false) && idle && (bool)sChsTimer.GetValue(st);
                c = !ChsStart(false, true, false) && !ChsStart(true, false, false) && !ChsStart(true, true, true);
            }
            catch (Exception) { }
            return B12Check(what, "chessstage", 4044, new string[] { "timed stages started", "unstarted stage seen (switch off)" },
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
                        + ", timer " + on + ", " + h.ToString("0.0") + " h, " + (HouseholdExempt(s) ? "household" : "NPC"));
            }
            return "chessstage live: " + n + " games, " + auto + " autonomous by EA's test, " + running + " timers running, " + late + " running past 3.1 h"
                + (rows.Count > 0 ? "; " + string.Join("; ", rows.ToArray()) : "");
        }
    }
}
