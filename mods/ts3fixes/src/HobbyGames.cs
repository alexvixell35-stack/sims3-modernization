using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Chess, bowling, tattoos and murals (docs/8205). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   chessrankstale  [69130-69132] a ranked chess challenge that never happened does not count for the next two players
    //   bowlingturn     [69133-69135] a bowler who has thrown all his frames gets no further turn
    //   tattoolate      [69136-69138] a tattoo that was cut off does not go on by alarm
    //   muralstartover  [69139-69141] "start over" on a mural cleans in the tuned share of the time
    public static partial class Fixes
    {
        const int kHgmChess = 69130, kHgmBowl = 69133, kHgmTattoo = 69136, kHgmMural = 69139;
        const BindingFlags kHgmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HgmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HgmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HgmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HgmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sHgmPlay = typeof(ChessTable).GetNestedType("PracticeChess", kHgmAll);
        static readonly FieldInfo sHgmRanked = typeof(ChessTable).GetField("mbPlayingForChessRank", kHgmAll), sHgmPair = typeof(ChessTable).GetField("mSimsPlayingForChessRank", kHgmAll);
        static readonly Type sHgmLane = typeof(ChessTable).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");  // internal
        static readonly Type sHgmGame = sHgmLane != null ? sHgmLane.GetNestedType("BowlInBowlingLane", kHgmAll) : null;
        static readonly FieldInfo sHgmTurn = sHgmLane != null ? sHgmLane.GetField("mCurrentSimID", kHgmAll) : null, sHgmBowlers = sHgmLane != null ? sHgmLane.GetField("mBowlingSimIDs", kHgmAll) : null;
        static readonly FieldInfo sHgmFrame = sHgmGame != null ? sHgmGame.GetField("mFrame", kHgmAll) : null, sHgmFrames = sHgmGame != null ? sHgmGame.GetField("mNumFrames", kHgmAll) : null;
        static readonly Type sHgmGive = typeof(TattooChair).GetNestedType("GiveTattoo", kHgmAll), sHgmSelf = typeof(TattooChair).GetNestedType("GiveTattooToSelf", kHgmAll), sHgmRemove = typeof(TattooChair).GetNestedType("RemoveTattoos", kHgmAll);
        static readonly Type sHgmClean = typeof(GraffitiSurface).GetNestedType("CleanupStreetArt", kHgmAll);
        static readonly FieldInfo sHgmOver = sHgmClean != null ? sHgmClean.GetField("mIsStartOver", kHgmAll) : null, sHgmSize = typeof(GraffitiSurface).GetField("mSize", kHgmAll);
        static readonly FieldInfo sHgmTimes = typeof(GraffitiSurface).GetField("kDurationCleanup", kHgmAll), sHgmShare = typeof(GraffitiSurface).GetField("kStartOverReducedMultiplyer", kHgmAll);

        static void ApplyHobbyGames()
        {
            if (ShortcutOn("chessrankstale") && HgmHave("chessrankstale", sHgmPlay, "ChessTable+PracticeChess") && HgmHave("chessrankstale", sHgmRanked, "ChessTable.mbPlayingForChessRank") && HgmHave("chessrankstale", sHgmPair, "ChessTable.mSimsPlayingForChessRank"))
                Patch(sHgmPlay, "ActorLosesTheGame", new Type[] { typeof(Sim) }, typeof(HgmChessHook), "LoseHook", "LoseOrig");
            if (ShortcutOn("bowlingturn") && HgmHave("bowlingturn", sHgmTurn, "BowlingLane.mCurrentSimID") && HgmHave("bowlingturn", sHgmBowlers, "BowlingLane.mBowlingSimIDs") && HgmHave("bowlingturn", sHgmFrame, "BowlInBowlingLane.mFrame") && HgmHave("bowlingturn", sHgmFrames, "BowlInBowlingLane.mNumFrames"))
                Patch(sHgmLane, "IsSimsTurn", new Type[] { typeof(Sim) }, typeof(HgmBowlHook), "TurnHook", "TurnOrig");
            if (ShortcutOn("tattoolate") && HgmHave("tattoolate", sHgmGive, "TattooChair+GiveTattoo") && HgmHave("tattoolate", sHgmSelf, "TattooChair+GiveTattooToSelf") && HgmHave("tattoolate", sHgmRemove, "TattooChair+RemoveTattoos"))
            {
                Patch(sHgmGive, "OnDisplayCas", Type.EmptyTypes, typeof(HgmGiveHook), "CasHook", "CasOrig");
                Patch(sHgmGive, "OnRemoveTattoos", Type.EmptyTypes, typeof(HgmGiveHook), "OffHook", "OffOrig");
                Patch(sHgmSelf, "OnDisplayCas", Type.EmptyTypes, typeof(HgmSelfHook), "CasHook", "CasOrig");
                Patch(sHgmRemove, "OnRemoveTattoos", Type.EmptyTypes, typeof(HgmRemoveHook), "OffHook", "OffOrig");
            }
            if (ShortcutOn("muralstartover") && HgmHave("muralstartover", sHgmOver, "GraffitiSurface+CleanupStreetArt.mIsStartOver") && HgmHave("muralstartover", sHgmSize, "GraffitiSurface.mSize") && HgmHave("muralstartover", sHgmTimes, "GraffitiSurface.kDurationCleanup") && HgmHave("muralstartover", sHgmShare, "GraffitiSurface.kStartOverReducedMultiplyer"))
                Patch(sHgmClean, "CleanLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(HgmMuralHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this the match that was marked as ranked?
        internal static bool HgmSamePair(object a, object b, object x, object y) { return a != null && b != null && (a == x && b == y || a == y && b == x); }

        // Who bowls next: the first in the list after from who still has frames, or -1.
        internal static int HgmNext(bool[] done, int from)
        {
            for (int i = 1; i <= done.Length; i++) { int n = (from + i) % done.Length; if (!done[n]) return n; }
            return -1;
        }

        // Is the shortened cleaning over? EA's own loop ends at the full time.
        internal static bool HgmClean(bool startOver, float life, float full, float share) { return startOver && life >= full * share && life < full; }

        // ---- chessrankstale -----------------------------------------------------------------------------------------------

        // Has this Sim an action at this table still to come or running?
        static bool HgmComing(Sim s, GameObject table)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == table) return true;
            return false;
        }

        public class HgmChessHook
        {
            public void LoseHook(Sim opponent)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                ChessTable t = i.Target as ChessTable;
                Sim[] pair = null;
                bool put = false;
                try
                {
                    if (t != null && opponent != null && (bool)sHgmRanked.GetValue(t))
                    {
                        pair = (Sim[])sHgmPair.GetValue(t);
                        if (pair != null && pair.Length == 2 && !HgmSamePair(pair[0], pair[1], i.InstanceActor, opponent) && HgmTry("chessrankstale", kHgmChess))
                        {
                            sHgmRanked.SetValue(t, false);  // EA's ending of an unranked game
                            put = HgmComing(pair[0], t) && HgmComing(pair[1], t);  // the two are on their way: their match comes next
                            if (!put) { pair[0] = null; pair[1] = null; }
                            HgmDone(!(bool)sHgmRanked.GetValue(t), kHgmChess);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHgmChess + 2]++; }
                LoseOrig(opponent);
                if (put && pair[0] != null && pair[1] != null) sHgmRanked.SetValue(t, true);
            }
            public void LoseOrig(Sim opponent) { }
        }

        // ---- bowlingturn -------------------------------------------------------------------------------------------------

        static InteractionInstance HgmGame(ulong id)
        {
            SimDescription d = SimDescription.Find(id);
            Sim s = d != null ? d.CreatedSim : null;
            InteractionInstance g = s != null && s.InteractionQueue != null ? s.InteractionQueue.GetCurrentInteraction() : null;
            return sHgmGame.IsInstanceOfType(g) ? g : null;
        }

        // All frames thrown? A bowler who has not begun (0 of 0 frames) is not done.
        static bool HgmThrown(InteractionInstance g)
        {
            int all = g != null ? (int)sHgmFrames.GetValue(g) : 0;
            return all > 0 && (int)sHgmFrame.GetValue(g) >= all;
        }

        public class HgmBowlHook
        {
            // Every waiting bowler asks this each tick.
            public bool TurnHook(Sim sim)
            {
                bool r = TurnOrig(sim);
                if (!r) return false;
                try
                {
                    InteractionInstance mine = HgmGame(sim.SimDescription.SimDescriptionId);
                    if (!HgmThrown(mine) || sim.HasExitReason(ExitReason.Finished) || !HgmTry("bowlingturn", kHgmBowl)) return r;
                    List<ulong> all = (List<ulong>)sHgmBowlers.GetValue(this);
                    bool[] done = new bool[all.Count];
                    for (int i = 0; i < done.Length; i++) { InteractionInstance g = HgmGame(all[i]); done[i] = g == null || HgmThrown(g); }
                    int next = HgmNext(done, all.IndexOf(sim.SimDescription.SimDescriptionId));
                    if (next >= 0) sHgmTurn.SetValue(this, all[next]);
                    else
                        foreach (ulong id in all) { InteractionInstance g = HgmGame(id); if (g != null) g.InstanceActor.AddExitReason(ExitReason.Finished); }  // as EA when everyone is done
                    HgmDone(next < 0 || (ulong)sHgmTurn.GetValue(this) == all[next], kHgmBowl);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHgmBowl + 2]++; }
                return r;
            }
            public bool TurnOrig(Sim sim) { return false; }
        }

        // ---- tattoolate --------------------------------------------------------------------------------------------------

        // The alarm sits on the chair and outlives a reset of the tattooist.
        static bool HgmLate(object interaction)
        {
            try
            {
                InteractionInstance i = (InteractionInstance)interaction;
                if (i.InstanceActor != null && i.InstanceActor.CurrentInteraction == i && !i.StandardExitCalled || !HgmTry("tattoolate", kHgmTattoo)) return false;
                HgmDone(true, kHgmTattoo);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHgmTattoo + 2]++; }
            return false;
        }

        public class HgmGiveHook
        {
            public void CasHook() { if (!HgmLate(this)) CasOrig(); }
            public void CasOrig() { }
            public void OffHook() { if (!HgmLate(this)) OffOrig(); }
            public void OffOrig() { }
        }

        public class HgmSelfHook
        {
            public void CasHook() { if (!HgmLate(this)) CasOrig(); }
            public void CasOrig() { }
        }

        public class HgmRemoveHook
        {
            public void OffHook() { if (!HgmLate(this)) OffOrig(); }
            public void OffOrig() { }
        }

        // ---- muralstartover ----------------------------------------------------------------------------------------------

        public class HgmMuralHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                LoopOrig(smc, ld);
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (!(bool)sHgmOver.GetValue(this) || i.InstanceActor.HasExitReason(ExitReason.Finished)) return;
                    float full = ((float[])sHgmTimes.GetValue(null))[Convert.ToInt32(sHgmSize.GetValue(i.Target))];
                    if (!HgmClean(true, ld.mLifeTime, full, Convert.ToSingle(sHgmShare.GetValue(null))) || !HgmTry("muralstartover", kHgmMural)) return;
                    i.InstanceActor.AddExitReason(ExitReason.Finished);
                    HgmDone(i.InstanceActor.HasExitReason(ExitReason.Finished), kHgmMural);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHgmMural + 2]++; }
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }
    }
}
