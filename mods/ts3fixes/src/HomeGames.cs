using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Games for several players at home (docs/12276). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   consoletogether  [115913-115915] two Sims who start the console almost together both stay on the list of players
    //   dartsaccuse      [115916-115918] only a Sim who plays is accused over a rigged dartboard
    //   dartswalk        [115919-115921] a thrower who is cancelled or blocked on his walk leaves alone, and at once when cancelled
    //   dartstie         [115922-115924] a tie at darts counts as a game for every player
    //   horseshoewalk    [115925-115927] the same walk at the horseshoe court
    public static partial class Fixes
    {
        const int kHgmqConsole = 115913, kHgmqAccuse = 115916, kHgmqWalk = 115919, kHgmqTie = 115922, kHgmqShoe = 115925;
        const BindingFlags kHgmqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kHgmqPause = 3f;  // EA's own pause between two tries, in all three walks
        const int kHgmqTries = 3;     // EA's own number of tries with a pause

        static readonly FieldInfo sHgmqPlayers = typeof(TV).GetField("mSimsPlayingVideoGameSystem", kHgmqAll);
        static readonly Type sHgmqTurn = typeof(HorseshoeCourt).GetNestedType("TakeTurn", kHgmqAll);

        static void ApplyHomeGames()
        {
            if (ShortcutOn("consoletogether"))
            {
                if (sHgmqPlayers == null) AppliedLog().Add("consoletogether: not found: TV.mSimsPlayingVideoGameSystem");
                else Patch(typeof(TV.PlayVideoGameSystemOnTV), "SwitchToVideoGameChannel", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(HgmqConsoleHook), "ChannelHook", "ChannelOrig");
            }
            bool walk = ShortcutOn("dartswalk");
            if (walk || ShortcutOn("dartsaccuse")) Patch(typeof(Dartboard), "DoFinishGame", new Type[] { typeof(bool) }, typeof(HgmqEndHook), "FinishHook", "FinishOrig");
            if (walk)
            {
                Patch(typeof(Dartboard), "RouteAndCleanBoard", new Type[] { typeof(Sim) }, typeof(HgmqFetchHook), "FetchHook", "FetchOrig");
                Patch(typeof(Dartboard), "RouteToThrow", new Type[] { typeof(Sim) }, typeof(HgmqLineHook), "LineHook", "LineOrig");
            }
            if (ShortcutOn("dartstie")) Patch(typeof(Dartboard), "DisplayScore", new Type[] { typeof(Dartboard.Team).MakeByRefType() }, typeof(HgmqTieHook), "ScoreHook", "ScoreOrig");
            if (ShortcutOn("horseshoewalk"))
            {
                if (sHgmqTurn == null) AppliedLog().Add("horseshoewalk: not found: HorseshoeCourt+TakeTurn");
                else Patch(sHgmqTurn, "RouteToStart", new Type[] { typeof(Sim) }, typeof(HgmqShoeHook), "StartHook", "StartOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has something ended the order of a walking Sim? A failed route alone has not: EA tries again after it.
        internal static bool HgmqCalledOff(ExitReason r) { return (r & ExitReason.Default & ~ExitReason.RouteFailed) != ExitReason.None; }

        // Is the rigger spared the accusation? He is, unless he is in the game now and has thrown in it (EA's own mark for that).
        internal static bool HgmqSpared(bool rigged, bool playsNow, bool hasThrown) { return rigged && !(playsNow && hasThrown); }

        // Does the game go on without the one who did not get to the board?
        internal static bool HgmqGoesOn(bool completed, bool hisTurn, int others) { return !completed && hisTurn && others > 0; }

        // ---- consoletogether ----------------------------------------------------------------------------------------------
        // Every Sim who found the TV off presses the remote, and EA's press empties the list of players. With others playing on the game
        // channel nothing is left to do: EA's Run adds the Sim itself right afterwards, with its limit of players and the credit for
        // playing together.

        // The Sims on the list, other than this one, who are playing on this TV right now.
        static List<Sim> HgmqOthers(TV tv, Sim me)
        {
            List<Sim> r = new List<Sim>();
            foreach (Sim s in (List<Sim>)sHgmqPlayers.GetValue(tv))
            {
                if (s == null || s == me || s.HasBeenDestroyed) continue;
                TV.PlayVideoGameSystemOnTV i = s.CurrentInteraction as TV.PlayVideoGameSystemOnTV;
                if (i != null && i.Target == tv) r.Add(s);
            }
            return r;
        }

        public class HgmqConsoleHook
        {
            public void ChannelHook(StateMachineClient smc, IEvent evt)
            {
                TV tv = null;
                List<Sim> others = null;
                try
                {
                    TV.PlayVideoGameSystemOnTV i = (TV.PlayVideoGameSystemOnTV)(object)this;
                    tv = i.Target;
                    others = HgmqOthers(tv, i.Actor);
                    if (others.Count > 0 && !ShortcutOn("consoletogether")) { PatchCounters()[kHgmqConsole]++; others = null; }
                    else if (others.Count > 0 && tv.TurnedOn && tv.CurrentChannel != null && tv.CurrentChannel.IsVideoGameChannel) { PatchCounters()[kHgmqConsole + 1]++; return; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { others = null; PatchCounters()[kHgmqConsole + 2]++; }
                ChannelOrig(smc, evt);
                if (others == null || others.Count == 0) return;
                try
                {
                    // the channel was changed in between: EA's press was needed, the list is put back
                    List<Sim> list = (List<Sim>)sHgmqPlayers.GetValue(tv);
                    list.Clear();
                    list.AddRange(others);
                    PatchCounters()[kHgmqConsole + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHgmqConsole + 2]++; }
            }
            public void ChannelOrig(StateMachineClient smc, IEvent evt) { }
        }

        // ---- dartsaccuse, and the end of dartswalk ----------------------------------------------------------------------------
        // EA calls this with false at two places only: the thrower did not get to the board, or not to the line. During the throws EA
        // takes only the one who breaks off out of the game (Quit, then the next player); the same two calls are made here.

        public class HgmqEndHook
        {
            public void FinishHook(bool gameWasCompleted)
            {
                Dartboard d = (Dartboard)(object)this;
                Sim rigger = null;
                try
                {
                    if (!gameWasCompleted && HgmqLeaveAlone(d)) return;
                    if (gameWasCompleted && d.Teams.Count > 1 && HgmqSpared(d.CheatingSim != null, d.Players.Contains(d.CheatingSim), d.CheatingHasOccurred))
                    {
                        if (ShortcutOn("dartsaccuse")) { rigger = d.CheatingSim; d.CheatingSim = null; }
                        else PatchCounters()[kHgmqAccuse]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(gameWasCompleted ? kHgmqAccuse : kHgmqWalk) + 2]++; }
                try { FinishOrig(gameWasCompleted); }
                finally
                {
                    if (rigger != null) { d.CheatingSim = rigger; PatchCounters()[kHgmqAccuse + 1]++; }
                }
            }
            public void FinishOrig(bool gameWasCompleted) { }
        }

        // True when the thrower has left and the others play on.
        static bool HgmqLeaveAlone(Dartboard d)
        {
            Sim me = d.CurrentPlayer;
            Dartboard.TakeTurnThrowingDarts turn = me != null ? me.CurrentInteraction as Dartboard.TakeTurnThrowingDarts : null;
            int others = 0;
            foreach (Dartboard.Team t in d.Teams)
                foreach (Sim s in t.TeamPlayers) if (s != null && s != me && !s.HasBeenDestroyed) others++;
            if (!HgmqGoesOn(false, turn != null && turn.Target == d, others)) return false;
            if (!ShortcutOn("dartswalk")) { PatchCounters()[kHgmqWalk]++; return false; }
            d.Quit(me);
            if (d.Teams.Count > 0) d.PushNextInteractionAfterPlay(me, turn, true);
            PatchCounters()[kHgmqWalk + 1]++;
            return true;
        }

        // ---- the walks: dartswalk and horseshoewalk ---------------------------------------------------------------------------
        // As many tries and pauses as EA has, with three differences: every try plans its way anew, a Sim whose order has ended stops
        // trying, and a failed first try leaves no exit reason behind after a good one (with it he would not throw at all).

        // print: the footprint that is cleared before each pause, 0 for none. firstTry: EA makes one try more, without a pause.
        static bool HgmqWalkTo(Sim sim, GameObject o, Slot slot, bool firstTry, uint print, bool wait, int would)
        {
            bool ok = firstTry && sim.RouteToSlot(o, slot), changed = false;
            for (int n = 0; !ok && n < kHgmqTries; n++)
            {
                if (HgmqCalledOff(sim.ExitReason)) { changed = true; break; }
                ok = sim.RouteToSlot(o, slot);
                if (ok) break;
                if (HgmqCalledOff(sim.ExitReason)) { changed = true; break; }
                if (print != 0u) HgmqPush(o, print, sim, wait);
                DateAndTime since = SimClock.CurrentTime();
                while (!HgmqCalledOff(sim.ExitReason) && SimClock.ElapsedTime(TimeUnit.Minutes, since) < kHgmqPause) Simulator.Sleep(0u);
            }
            if (ok && sim.HasExitReason(ExitReason.RouteFailed)) { sim.RemoveExitReason(ExitReason.RouteFailed); changed = true; }
            if (changed) PatchCounters()[would + 1]++;
            return ok;
        }

        // Switch off: would this walk have gone differently?
        static void HgmqWalkWould(Sim sim, bool ok, int would)
        {
            if (ok ? sim.HasExitReason(ExitReason.RouteFailed) : HgmqCalledOff(sim.ExitReason)) PatchCounters()[would]++;
        }

        // EA's way to clear a place: the footprint is on for a moment and everybody else is pushed off it.
        static void HgmqPush(GameObject o, uint print, Sim sim, bool wait)
        {
            o.EnableFootprintAndPushSims(print, sim, wait);
            o.DisableFootprint(print);
        }

        static readonly uint kHgmqDartPrint = ResourceUtils.HashString32("dartboard_ftp_pathingShape"), kHgmqShoePrint = ResourceUtils.HashString32("horseshoeCourt_pathing_toggleShape");

        // To the board, where the darts of the last turn are taken out.
        public class HgmqFetchHook
        {
            public bool FetchHook(Sim sim)
            {
                if (!ShortcutOn("dartswalk")) { bool r = FetchOrig(sim); HgmqWalkWould(sim, r, kHgmqWalk); return r; }
                Dartboard d = (Dartboard)(object)this;
                HgmqPush(d, kHgmqDartPrint, sim, false);
                if (!HgmqWalkTo(sim, d, Slot.RoutingSlot_1, false, 0u, false, kHgmqWalk)) return false;
                sim.PlaySoloAnimation("A_genericSwipe_pickUp_counter_x");
                foreach (IGameObject dart in d.Darts) dart.Destroy();
                d.Darts.Clear();
                return true;
            }
            public bool FetchOrig(Sim sim) { return false; }
        }

        // To the line from which he throws.
        public class HgmqLineHook
        {
            public bool LineHook(Sim sim)
            {
                if (!ShortcutOn("dartswalk")) { bool r = LineOrig(sim); HgmqWalkWould(sim, r, kHgmqWalk); return r; }
                Dartboard d = (Dartboard)(object)this;
                HgmqPush(d, kHgmqDartPrint, sim, false);
                sim.LookAtManager.DisableLookAts();
                bool ok = HgmqWalkTo(sim, d, Slot.RoutingSlot_0, true, kHgmqDartPrint, false, kHgmqWalk);
                if (ok) d.EnableFootprintAndPushSims(kHgmqDartPrint, sim, false);
                sim.LookAtManager.EnableLookAts();
                return ok;
            }
            public bool LineOrig(Sim sim) { return false; }
        }

        public class HgmqShoeHook
        {
            public bool StartHook(Sim sim)
            {
                if (!ShortcutOn("horseshoewalk")) { bool r = StartOrig(sim); HgmqWalkWould(sim, r, kHgmqShoe); return r; }
                HorseshoeCourt court = (HorseshoeCourt)((InteractionInstance)(object)this).Target;
                HgmqPush(court, kHgmqShoePrint, sim, false);
                bool ok = HgmqWalkTo(sim, court, Slot.RoutingSlot_0, true, kHgmqShoePrint, true, kHgmqShoe);
                if (ok) court.EnableFootprintAndPushSims(kHgmqShoePrint, sim, false);
                return ok;
            }
            public bool StartOrig(Sim sim) { return false; }
        }

        // ---- dartstie: EA's loop over the players ends with the first one who gets the message ---------------------------------

        public class HgmqTieHook
        {
            public void ScoreHook(out Dartboard.Team winningTeam)
            {
                ScoreOrig(out winningTeam);
                if (winningTeam != null) return;
                try
                {
                    Dartboard d = (Dartboard)(object)this;
                    bool on = ShortcutOn("dartstie"), told = false, missed = false;
                    foreach (Sim s in new List<Sim>(d.Players))
                    {
                        if (told)
                        {
                            missed = true;
                            if (on) EventTracker.SendEvent(EventTypeId.kPlayDarts, s, null);
                        }
                        else told = s.IsSelectable && d.GetTeam(s) != null;  // EA stops here
                    }
                    if (missed) PatchCounters()[on ? kHgmqTie + 1 : kHgmqTie]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHgmqTie + 2]++; }
            }
            public void ScoreOrig(out Dartboard.Team winningTeam) { winningTeam = null; }
        }
    }
}
