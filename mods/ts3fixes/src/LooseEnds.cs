using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.MapTags;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Resort;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Four loose ends (docs/12733). Four switches, all ON by default (EA bugs). No tuning change, nothing new in a save. [verified, decompiled] each.
    //
    //   dominowins     Showtime, University Life: DominoTable and PingPongTable.PlayJuicePong name a winner but send none of kGamePlayed, kGameWon,
    //                  kGameLost, kWonGameAgainstSim, which chess, darts and the others send.
    //   jarfree        Into the Future: Terrarium.EatBug marks the jar as in use and has three ways out before the meal that leave the mark.
    //   grownpunished  Generations: AgeUp itself leaves the punishment of a teen who becomes a young adult. EA's own rule (Cleanup, then null) is in
    //                  Sim.SetupSelectableSimManagers. AgeUp.Run gets there at its end, by ForceSelectActor, but only when the birthday Sim is the
    //                  selected one. Without a cake EA selects him first. So it stays after a birthday with a cake while another Sim is
    //                  selected, or when the player selects another Sim during the birthday; then until it runs out, a load or a change of family.
    //   diveglow       Island Paradise: Household.CleanupHighlightedDiveLotDictionary asks the wrong way round whether the pack is there, so any cleaned
    //                  lot ends the glow of all marked spots; and the resort clerk takes a mark that no longer glows for a live one.
    public static partial class Fixes
    {
        const int kLsnWins = 124200;   // finished games without events (off) / events sent (on) / errors
        const int kLsnJar = 124210;    // jars left in use (off) / set free (on) / errors
        const int kLsnGrown = 124220;  // played teens who became young adults, punished or not: left to EA (off; it ends them later if the Sim is selected) / ended (on) / errors
        const int kLsnGlow = 124230;   // live marks lost, or expired marks met by the clerk (off) / kept or taken away (on) / errors. Expired marks where EA would mark a deeper spot by itself count too

        static readonly FieldInfo sLsnPlayers = typeof(DominoTable.PlayDominoes).GetField("mCurrentPlayers", kInstAll);
        static readonly FieldInfo sLsnMaster = typeof(PingPongTable.PlayJuicePong).GetField("isMaster", kInstAll), sLsnSwapped = typeof(PingPongTable.PlayJuicePong).GetField("mSwapped", kInstAll),
            sLsnHit = typeof(PingPongTable.PlayJuicePong).GetField("mSplash", kInstAll);

        static void ApplyLooseEnds()
        {
            if (sLsnPlayers == null) AppliedLog().Add("dominowins: not found: PlayDominoes.mCurrentPlayers");
            else Patch(typeof(DominoTable.PlayDominoes), "ActorWinsTheGame", Type.EmptyTypes, typeof(LsnDominoHook), "WinHook", "WinOrig");
            if (sLsnMaster == null || sLsnSwapped == null || sLsnHit == null) AppliedLog().Add("dominowins: not found: a field of PlayJuicePong");
            else Patch(typeof(PingPongTable.PlayJuicePong), "Run", Type.EmptyTypes, typeof(LsnPongHook), "RunHook", "RunOrig");

            Patch(typeof(Terrarium.EatBug), "RunFromInventory", Type.EmptyTypes, typeof(LsnJarHook), "EatHook", "EatOrig");

            Patch(typeof(AgeUp), "FixupBuffsOnAging", Type.EmptyTypes, typeof(LsnGrownHook), "AgeHook", "AgeOrig");

            Patch(typeof(Household), "CleanupHighlightedDiveLotDictionary", Type.EmptyTypes, typeof(LsnGlowHook), "CleanHook", "CleanOrig");
            Patch(typeof(ResortFrontDesk.AskAboutDivingSpots), "OnPostAnimate", Type.EmptyTypes, typeof(LsnClerkHook), "AskHook", "AskOrig");
        }

        static void LsnError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // The case is there: count it. True: the switch is on, do it.
        static bool LsnCase(bool on, int slot)
        {
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // ---- dominowins ----------------------------------------------------------------------------------------------------

        // What Dartboard sends at the end of a game, once for one game with one winner.
        static void LsnGameOver(bool on, Sim winner, Sim[] players)
        {
            if (winner == null || winner.HasBeenDestroyed || players == null) return;
            List<Sim> there = new List<Sim>();
            foreach (Sim s in players) if (s != null && !s.HasBeenDestroyed && !there.Contains(s)) there.Add(s);
            if (there.Count < 2 || !there.Contains(winner) || !LsnCase(on, kLsnWins)) return;
            foreach (Sim a in there)
                foreach (Sim b in there)
                    if (a != b) EventTracker.SendEvent(EventTypeId.kGamePlayed, a, b);
            EventTracker.SendEvent(EventTypeId.kGameWon, winner, null);
            foreach (Sim l in there)
            {
                if (l == winner) continue;
                EventTracker.SendEvent(EventTypeId.kWonGameAgainstSim, winner, l);
                EventTracker.SendEvent(EventTypeId.kGameLost, l, winner);
            }
        }

        public class LsnDominoHook  // `this` is the winner's order: EA calls it once per game
        {
            protected void WinHook()
            {
                Sim[] players = null;
                try { players = (Sim[])sLsnPlayers.GetValue(this); }
                catch (Exception e) { LsnError("dominowins", kLsnWins, e); }
                WinOrig();
                try { LsnGameOver(ShortcutOn("dominowins"), ((InteractionInstance)(object)this).InstanceActor, players); }
                catch (ResetException) { throw; }
                catch (Exception e) { LsnError("dominowins", kLsnWins, e); }
            }
            protected void WinOrig() { }
        }

        // Pure: has the host won? The last throw decides every game: a hit wins for the one who threw, a miss for the other. swapped: the guest
        // would throw next, so the host threw last. Not read from the two scores: juicepongwin (docs/11702) swaps them at the end.
        internal static bool LsnHostWins(bool swapped, bool hit) { return swapped == hit; }

        public class LsnPongHook  // `this` is the order of either player; only the host's keeps the score. The game with coins is the same order
        {
            protected bool RunHook()
            {
                bool done = RunOrig();
                try
                {
                    PingPongTable.PlayJuicePong game = (PingPongTable.PlayJuicePong)(object)this;
                    if (!done || !(bool)sLsnMaster.GetValue(game) || game.ScoreX < 6 && game.ScoreY < 6) return done;
                    LsnGameOver(ShortcutOn("dominowins"), LsnHostWins((bool)sLsnSwapped.GetValue(game), (bool)sLsnHit.GetValue(game)) ? game.Master : game.Slave, new Sim[] { game.Master, game.Slave });
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LsnError("dominowins", kLsnWins, e); }
                return done;
            }
            protected bool RunOrig() { return false; }
        }

        // ---- jarfree -------------------------------------------------------------------------------------------------------

        static void LsnFree(bool on, Inventory pocket, IGameObject jar)
        {
            try
            {
                if (pocket == null || jar == null || !pocket.Contains(jar) || !pocket.GetInUse(jar) || !LsnCase(on, kLsnJar)) return;
                pocket.SetNotInUse(jar);
            }
            catch (Exception e) { LsnError("jarfree", kLsnJar, e); }
        }

        public class LsnJarHook
        {
            // After a meal the jar is gone. A mark that was there before this order belongs to another one and stays.
            protected bool EatHook()
            {
                Inventory pocket = null;
                IGameObject jar = null;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim eater = i.InstanceActor;
                    if (eater != null && eater.Inventory != null && !eater.Inventory.GetInUse(i.Target)) { pocket = eater.Inventory; jar = i.Target; }
                }
                catch (Exception e) { LsnError("jarfree", kLsnJar, e); }
                bool eaten = false;
                try { eaten = EatOrig(); }
                finally { if (!eaten) LsnFree(ShortcutOn("jarfree"), pocket, jar); }
                return eaten;
            }
            protected bool EatOrig() { return false; }
        }

        // ---- grownpunished -------------------------------------------------------------------------------------------------

        public class LsnGrownHook  // EA's step for the moodlets in the middle of a birthday; the new age is set already
        {
            protected void AgeHook()
            {
                AgeOrig();
                try
                {
                    Sim s = ((InteractionInstance)(object)this).InstanceActor;
                    if (s == null || s.Punishment == null || s.SimDescription.Child || s.SimDescription.Teen || !LsnCase(ShortcutOn("grownpunished"), kLsnGrown)) return;
                    s.Punishment.Cleanup();  // both as in Sim.SetupSelectableSimManagers
                    s.Punishment = null;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LsnError("grownpunished", kLsnGrown, e); }
            }
            protected void AgeOrig() { }
        }

        // ---- diveglow ------------------------------------------------------------------------------------------------------

        static bool LsnGlows(DivingLotMapTag.DiveLotMapTagData mark)
        {
            return SimClock.ElapsedTime(TimeUnit.Hours, mark.StartTime, SimClock.CurrentTime()) <= DivingLotMapTag.kGlowTimeout;  // EA's question in ShowDiveLotGlow
        }

        // The questions of EA's careful branch: the Sim is there and played, the lot is there, the time is not over.
        static bool LsnKeep(ulong sim, DivingLotMapTag.DiveLotMapTagData mark)
        {
            if (mark == null || LotManager.GetLot(mark.LotID) == null || !LsnGlows(mark)) return false;
            SimDescription d = SimDescription.Find(sim);
            return d != null && d.IsValid && d.IsValidDescription && d.Household != null && d.Household.IsActive;
        }

        // Puts the live marks back.
        static void LsnRestore(bool on, PairedListDictionary<ulong, DivingLotMapTag.DiveLotMapTagData> marks)
        {
            List<ulong> gone = new List<ulong>();
            int kept = 0;
            foreach (KeyValuePair<ulong, DivingLotMapTag.DiveLotMapTagData> m in marks)
                if (LsnKeep(m.Key, m.Value)) kept++; else gone.Add(m.Key);
            if (kept == 0 || !LsnCase(on, kLsnGlow)) return;
            foreach (ulong g in gone) marks.Remove(g);
            Household.sHighlightedDiveLots = marks;
        }

        public class LsnGlowHook
        {
            public static void CleanHook()
            {
                PairedListDictionary<ulong, DivingLotMapTag.DiveLotMapTagData> marks = Household.sHighlightedDiveLots;
                CleanOrig();  // with the pack it forgets them all
                if (marks == null || Household.sHighlightedDiveLots != null) return;
                try { LsnRestore(ShortcutOn("diveglow"), marks); }
                catch (ResetException) { throw; }
                catch (Exception e) { LsnError("diveglow", kLsnGlow, e); }
            }
            public static void CleanOrig() { }
        }

        public class LsnClerkHook
        {
            // A mark whose time is over does not glow, but EA takes it for the spot the Sim knows already and marks nothing, unless he may dive deeper by now.
            public void AskHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor;
                    DivingLotMapTag.DiveLotMapTagData mark;
                    if (s != null && s.IsSelectable && !i.Autonomous && Household.sHighlightedDiveLots != null
                        && Household.sHighlightedDiveLots.TryGetValue(s.SimDescription.SimDescriptionId, out mark) && !LsnGlows(mark) && LsnCase(ShortcutOn("diveglow"), kLsnGlow))
                        Household.sHighlightedDiveLots.Remove(s.SimDescription.SimDescriptionId);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LsnError("diveglow", kLsnGlow, e); }
                AskOrig();
            }
            public void AskOrig() { }
        }
    }
}
