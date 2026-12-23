using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12345: two things siblings do. Both ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   gamewonevents  [117831-117833] pool, ping pong, horseshoes and hopscotch count as games won, lost and played, as darts do
    //   hugheldpetwarm [117834-117836] hugging a held pet takes So Cold and the haunting ghost away, as hugging a big dog does
    public static partial class Fixes
    {
        const int kGmwnGame = 117831, kGmwnHug = 117834;
        const BindingFlags kGmwnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sGmwnPong = typeof(PingPongTable).GetNestedType("PlayPingPong", kGmwnAll);
        static readonly Type sGmwnThrow = typeof(HorseshoeCourt).GetNestedType("TakeTurn", kGmwnAll);
        static readonly Type sGmwnHop = typeof(HopscotchCourt).GetNestedType("TakeTurn", kGmwnAll);
        static readonly Type sGmwnHeld = typeof(Sim).GetNestedType("HugHeldPet", kGmwnAll);

        static object GmwnGet(object o, Type t, string field) { return t.GetField(field, kGmwnAll).GetValue(o); }

        // The case is there: count it. True: the switch is on, do it.
        static bool GmwnCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void GmwnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyGameWins()
        {
            Patch(typeof(PoolTable), "AdvanceShot", Type.EmptyTypes, typeof(GmwnPoolHook), "Hook", "Orig");
            if (sGmwnPong == null) AppliedLog().Add("gamewonevents: PingPongTable.PlayPingPong not found, not patched");
            else Patch(sGmwnPong, "Run", Type.EmptyTypes, typeof(GmwnPongHook), "Hook", "Orig");
            if (sGmwnThrow == null) AppliedLog().Add("gamewonevents: HorseshoeCourt.TakeTurn not found, not patched");
            else Patch(sGmwnThrow, "EndGame", new Type[] { typeof(Sim) }, typeof(GmwnThrowHook), "Hook", "Orig");
            if (sGmwnHop == null) AppliedLog().Add("gamewonevents: HopscotchCourt.TakeTurn not found, not patched");
            else Patch(sGmwnHop, "EndGame", Type.EmptyTypes, typeof(GmwnHopHook), "Hook", "Orig");
            if (sGmwnHeld == null) AppliedLog().Add("hugheldpetwarm: Sim.HugHeldPet not found, not patched");
            else Patch(sGmwnHeld, "Run", Type.EmptyTypes, typeof(GmwnHugHook), "Hook", "Orig");
        }

        // ---- gamewonevents

        static bool GmwnThere(Sim s) { return s != null && !s.HasBeenDestroyed; }

        // What Dartboard.SendGameEvents sends, for one finished game. played: this table doesn't send "played a game with" itself.
        static void GmwnGameOver(List<Sim> winners, List<Sim> losers, bool played)
        {
            winners.RemoveAll(delegate (Sim s) { return !GmwnThere(s); });
            losers.RemoveAll(delegate (Sim s) { return !GmwnThere(s) || winners.Contains(s); });
            if (winners.Count == 0 || !GmwnCase("gamewonevents", kGmwnGame)) return;
            if (played)
            {
                List<Sim> all = new List<Sim>(winners);
                all.AddRange(losers);
                foreach (Sim a in all)
                    foreach (Sim b in all)
                        if (a != b) EventTracker.SendEvent(EventTypeId.kGamePlayed, a, b);
            }
            foreach (Sim w in winners)
            {
                EventTracker.SendEvent(EventTypeId.kGameWon, w, null);
                foreach (Sim l in losers)
                {
                    EventTracker.SendEvent(EventTypeId.kWonGameAgainstSim, w, l);
                    EventTracker.SendEvent(EventTypeId.kGameLost, l, w);
                }
            }
        }

        public class GmwnPoolHook  // `this` is the table
        {
            // Only the last shot of a game counts the shot up and leaves the table at "game over".
            protected bool Hook()
            {
                object table = this;
                int shot = -1;
                object game = null;
                try
                {
                    shot = (int)GmwnGet(table, typeof(PoolTable), "mCurrentSequenceIndex");
                    game = GmwnGet(table, typeof(PoolTable), "mCurrentGameSequence");
                }
                catch (Exception e) { GmwnError("gamewonevents", kGmwnGame, e); }
                bool r = Orig();
                try
                {
                    if (game == null || Convert.ToInt32(GmwnGet(table, typeof(PoolTable), "mCurrentGameState")) != (int)PoolTable.GameState.GameOver
                        || (int)GmwnGet(table, typeof(PoolTable), "mCurrentSequenceIndex") != shot + 1) return r;
                    List<Sim> players = (List<Sim>)GmwnGet(table, typeof(PoolTable), "mPlayers");
                    if (players.Count < 2) return r;  // alone at the table, from the start or because the others left: EA sends no win either
                    List<Sim> team = (List<Sim>)GmwnGet(table, typeof(PoolTable), ((PoolTable.GameSequence)game).TeamAWins ? "mTeamA" : "mTeamB");
                    GmwnGameOver(players.FindAll(delegate (Sim s) { return team.Contains(s); }), players.FindAll(delegate (Sim s) { return !team.Contains(s); }), true);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GmwnError("gamewonevents", kGmwnGame, e); }
                return r;
            }
            protected bool Orig() { return false; }
        }

        public class GmwnPongHook  // `this` is the order of either player; X keeps the score, and his order is true only after a whole game
        {
            protected bool Hook()
            {
                bool done = Orig();
                try
                {
                    object order = this;
                    if (!done || !(bool)GmwnGet(order, sGmwnPong, "mIsSimX")) return done;
                    Sim x = (Sim)GmwnGet(order, sGmwnPong, "mSimX"), y = (Sim)GmwnGet(order, sGmwnPong, "mSimY");
                    bool xWins = (int)GmwnGet(order, sGmwnPong, "scoreX") >= (int)GmwnGet(null, typeof(PingPongTable), "kWinScore");  // EA's own question
                    GmwnGameOver(new List<Sim> { xWins ? x : y }, new List<Sim> { xWins ? y : x }, true);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GmwnError("gamewonevents", kGmwnGame, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        public class GmwnThrowHook  // `this` is the last thrower's order
        {
            protected void Hook(Sim winner)
            {
                Orig(winner);
                try
                {
                    object court = ((InteractionInstance)(object)this).Target;
                    // Whoever has a score has thrown in this game; one who has only just joined has not lost it.
                    Dictionary<Sim, int> scores = (Dictionary<Sim, int>)GmwnGet(court, typeof(HorseshoeCourt), "mScores");
                    GmwnGameOver(new List<Sim> { winner }, new List<Sim>((Queue<Sim>)GmwnGet(court, typeof(HorseshoeCourt), "mPlayerQueue")).FindAll(delegate (Sim s) { return s != null && scores.ContainsKey(s); }), false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GmwnError("gamewonevents", kGmwnGame, e); }
            }
            protected void Orig(Sim winner) { }
        }

        public class GmwnHopHook  // `this` is the last hopper's order
        {
            protected void Hook()
            {
                Orig();
                try
                {
                    object court = ((InteractionInstance)(object)this).Target;
                    List<Sim> won = (List<Sim>)GmwnGet(court, typeof(HopscotchCourt), "mWinningPlayers"), hopped = (List<Sim>)GmwnGet(court, typeof(HopscotchCourt), "mPlayersWhoHaveHopped");
                    List<Sim> here = new List<Sim>((Queue<Sim>)GmwnGet(court, typeof(HopscotchCourt), "mPlayerQueue"));
                    GmwnGameOver(here.FindAll(delegate (Sim s) { return won.Contains(s); }), here.FindAll(delegate (Sim s) { return hopped.Contains(s) && !won.Contains(s); }), false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GmwnError("gamewonevents", kGmwnGame, e); }
            }
            protected void Orig() { }
        }

        // ---- hugheldpetwarm

        public class GmwnHugHook  // `this` is the order of the Sim who holds the pet; it is true after the hug
        {
            protected bool Hook()
            {
                bool done = Orig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor as Sim;
                    if (!done || !GmwnThere(s) || s.BuffManager == null) return done;
                    BuffHaunted.BuffInstanceHaunted ghost = s.BuffManager.GetElement(BuffNames.Haunted) as BuffHaunted.BuffInstanceHaunted;
                    if (ghost != null && (ghost.mUrnStone == null || ghost.mUrnStone.MyGhost == null)) ghost = null;  // haunted, but no ghost is out
                    if (!s.BuffManager.HasElement(BuffNames.SoCold) && ghost == null || !GmwnCase("hugheldpetwarm", kGmwnHug)) return done;
                    s.BuffManager.RemoveElement(BuffNames.SoCold);  // both as in SocialCallback.HugPetAfterCallback
                    if (ghost != null) ghost.DeSpawnGhost();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { GmwnError("hugheldpetwarm", kGmwnHug, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }
    }
}
