using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishdeadtriggers (docs/2902): three wishes whose trigger EA never delivers. Each sits behind its own switch, all ON by default
    // (they restore what EA's own data and code next to them say).
    //
    // Install time [verified, applied log of the 12-22 game load]: from ApplyTuned both feedback hooks were refused, "already
    // compiled". EA binds every feedback function to a delegate when it parses the wish table at start-up, and a delegate gives the
    // method its interpreter record, which Patch reads as compiled. So these two go in from Apply, before the parse (as WishContent's
    // do), always; they only pass through until ApplyWishDeadTriggers arms the one whose switch is on at load. DoScoring is no
    // delegate target: its hook goes in from ApplyTuned, only when on at load.
    //
    // wishresurrect (kWishResurrect) [verified, decompiled DreamsAndPromisesDelegateFunctions.ResurrectSimFeedbackFunction /
    //   Urnstone+ResurrectSim.Run / OccultGenie.PostMakeWishProcessing]: "Resurrect $sim" (primitive 861743731, SatisfiableByThirdParty,
    //   so its listener hears every Sim's kResurrectedSim) completes only when e.TargetObject is the subject. Ambrosia and the
    //   resurrection machine run Urnstone.ResurrectSim, which sends SendEvent(kResurrectedSim, Actor) with the resurrected ghost as the
    //   actor and no target; only the Genie wish sends (actor, target). Fix: an event with no target is read with its actor as the
    //   target (EA's own feedback body then matches the subject), so the resurrected Sim completes the wish whoever brought it back.
    // wishbetrayer (kWishBetrayer) [verified, decompiled SimIsBeingCheatedOnFeedbackFunction / Autonomy heartbeat /
    //   RomanceVisibilityState.TryGetBetrayer]: the hidden gate "Is $Sim being cheated on" (primitive 1877159280, two nodes in the
    //   Socialization tree "Be friends with $sim") triggers on kSimHeartbeat, which Autonomy sends as SendEvent(kSimHeartbeat, mActor):
    //   the owner's own heartbeat, no target. EA's feedback is SimMatchesSubject(e.TargetObject as Sim), always null, so the gate never
    //   completes and its visible child "Tell About Betrayer's Other Relationship" (1877159278) is never offered. The gate inherits
    //   the friend as its subject, and its name says what it waits for. Fix: on a heartbeat with no target the subject Sim is tested
    //   with EA's own RomanceVisibilityState.TryGetBetrayer (the test EA's "Tell about betrayer" social uses); when the friend is
    //   being cheated on, EA's feedback body runs with the friend as the target. The Level Two Romantic twin (1877159279, same code)
    //   is in no tree and has no EA definition of what it waits for: left alone.
    // wisharenawin (kWishArenaWin) [verified, decompiled SnowWaterFightArena.DoScoring]: the EP8 tree "Snowball and Waterballoon
    //   Fight" gates its visible "Win $n Arena Matches" behind "Win an Arena Match (snowball)" (kWinSnowballFight) and "(water
    //   balloon)" (kWinWaterBalloonFight); no code sends either event. DoScoring sends kHaveSnowballFight/kHaveWaterBalloonFight and
    //   kWinArenaMatch to each selectable winner at game over. Fix: right after EA's DoScoring ends a game, each selectable winner (the
    //   scorer and the team mate EA reads at slot+2) also gets the win event of the arena's fight type, as EA sends kWinArenaMatch.
    //   Dew fights (EP11) have no win primitive: nothing sent.
    //
    // Counters (docs/2902, block 30420-30459): [30420] resurrect events read by their actor (on), [30421] would (off), [30422] errors,
    // [30423] cheated-on gates completed (on), [30424] would (off), [30425] errors, [30426] arena win events sent (on), [30427] would
    // (off), [30428] errors; 30429-30459 spare. Check: WishDeadTriggersCheck (WishDeadTriggersChecks.cs).
    public static partial class Fixes
    {
        const int kWdtResFix = 30420, kWdtResWould = 30421, kWdtResErr = 30422;
        const int kWdtBetFix = 30423, kWdtBetWould = 30424, kWdtBetErr = 30425;
        const int kWdtArenaFix = 30426, kWdtArenaWould = 30427, kWdtArenaErr = 30428;
        static readonly FieldInfo sWdtSlots = typeof(SnowWaterFight).GetField("PlayerSlots", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sWdtOver = typeof(SnowWaterFightArena).GetField("mIsGameOver", BindingFlags.Instance | BindingFlags.NonPublic);

        static bool sWdtResArmed, sWdtBetArmed;  // the switch was on at load

        // From Apply (the tuning is not read yet, so no switch test here).
        static void ApplyWishFeedbackHooks()
        {
            Type[] fb = new Type[] { typeof(Event), typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "ResurrectSimFeedbackFunction", fb, typeof(WdtResHook), "ResHook", "ResOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "SimIsBeingCheatedOnFeedbackFunction", fb, typeof(WdtBetHook), "BetHook", "BetOrig");
        }

        static void ApplyWishDeadTriggers()
        {
            sWdtResArmed = ShortcutOn("wishresurrect");
            sWdtBetArmed = ShortcutOn("wishbetrayer");
            if (ShortcutOn("wisharenawin"))
            {
                if (sWdtSlots == null || sWdtOver == null) AppliedLog().Add("wisharenawin: SnowWaterFight.PlayerSlots or SnowWaterFightArena.mIsGameOver not found, not patched");
                else Patch(typeof(SnowWaterFightArena), "DoScoring", new Type[] { typeof(Sim) }, typeof(WdtArenaHook), "ScoringHook", "ScoringOrig");
            }
        }

        // Pure (also used by the check): the arena win event EA's tree listens for, per SnowWaterFight.BallFightType index
        // (0 Waterballoon, 1 Snowball, 2 Dew); kEventNone when no wish waits for it.
        internal static EventTypeId WdtArenaWinEvent(int fightType)
        {
            return fightType == 0 ? EventTypeId.kWinWaterBalloonFight : fightType == 1 ? EventTypeId.kWinSnowballFight : EventTypeId.kEventNone;
        }

        // Pure: the winners EA's DoScoring rewards: the scorer's slot and the team mate at slot + 2 (4 slots). -1 = none.
        internal static int WdtArenaMate(int slot, int slots)
        {
            if (slot < 0 || slots != 4) return -1;
            return (slot + 2) % 4;
        }

        // Pure: a feedback event with no target whose actor should be read as the target.
        internal static bool WdtReadActor(bool hasTarget, bool actorIsSim)
        {
            return !hasTarget && actorIsSim;
        }

        public class WdtResHook
        {
            public static FeedbackResult ResHook(Event e, ActiveDreamNode node)
            {
                if (!sWdtResArmed) return ResOrig(e, node);
                Sim a = null;
                try
                {
                    a = e != null ? e.Actor as Sim : null;
                    if (!WdtReadActor(e != null && e.TargetObject != null, a != null)) return ResOrig(e, node);
                    FeedbackResult r = ResOrig(new Event(e.Id, e.Actor, a), node);  // EA's own subject test on the resurrected Sim
                    if (r == null || !r.Result) return ResOrig(e, node);
                    if (!ShortcutOn("wishresurrect")) { PatchCounters()[kWdtResWould]++; return ResOrig(e, node); }
                    PatchCounters()[kWdtResFix]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdtResErr]++; return ResOrig(e, node); }
            }
            public static FeedbackResult ResOrig(Event e, ActiveDreamNode node) { return null; }  // receives ResurrectSimFeedbackFunction
        }

        public class WdtBetHook
        {
            public static FeedbackResult BetHook(Event e, ActiveDreamNode node)
            {
                if (!sWdtBetArmed) return BetOrig(e, node);
                try
                {
                    if (e == null || e.TargetObject != null || node == null || node.Subject == null) return BetOrig(e, node);
                    Sim friend = node.Subject.mSim;
                    SimDescription betrayer;
                    if (friend == null || friend.SimDescription == null || !RomanceVisibilityState.TryGetBetrayer(friend, out betrayer)) return BetOrig(e, node);
                    if (!ShortcutOn("wishbetrayer")) { PatchCounters()[kWdtBetWould]++; return BetOrig(e, node); }
                    FeedbackResult r = BetOrig(new Event(e.Id, e.Actor, friend), node);  // EA's SimMatchesSubject on the betrayed friend
                    if (r != null && r.Result) PatchCounters()[kWdtBetFix]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdtBetErr]++; return BetOrig(e, node); }
            }
            public static FeedbackResult BetOrig(Event e, ActiveDreamNode node) { return null; }  // receives SimIsBeingCheatedOnFeedbackFunction
        }

        public class WdtArenaHook
        {
            public void ScoringHook(Sim actor)
            {
                SnowWaterFightArena arena = (SnowWaterFightArena)(object)this;
                bool wasOver = true;
                Sim[] slots = null;
                try
                {
                    wasOver = (bool)sWdtOver.GetValue(arena);
                    Sim[] live = sWdtSlots.GetValue(arena) as Sim[];
                    if (live != null) slots = (Sim[])live.Clone();  // EA's DoScoring reads the team from these slots
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdtArenaErr]++; }
                ScoringOrig(actor);
                if (wasOver || slots == null || actor == null) return;
                try
                {
                    if (!(bool)sWdtOver.GetValue(arena)) return;  // this hit did not end the game
                    WdtArenaSend(slots, actor, (int)arena.CurrBallFightType, ShortcutOn("wisharenawin"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWdtArenaErr]++; }
            }
            public void ScoringOrig(Sim actor) { }  // receives SnowWaterFightArena.DoScoring
        }

        // The win events for the winners of a game EA's DoScoring just ended (also called by the forced repro's handler). Returns
        // how many were sent (on) or would have been (off).
        internal static int WdtArenaSend(Sim[] slots, Sim actor, int fightType, bool on)
        {
            EventTypeId id = WdtArenaWinEvent(fightType);
            if (id == EventTypeId.kEventNone || slots == null || actor == null) return 0;
            int mate = WdtArenaMate(Array.IndexOf(slots, actor), slots.Length);
            int n = 0;
            for (int i = 0; i < 2; i++)
            {
                Sim s = i == 0 ? actor : mate >= 0 ? slots[mate] : null;
                if (s == null || s.HasBeenDestroyed || !s.IsSelectable) continue;  // EA sends kWinArenaMatch to selectable winners only
                n++;
                if (!on) { PatchCounters()[kWdtArenaWould]++; continue; }
                EventTracker.SendEvent(id, s);  // next to EA's kWinArenaMatch, same actor
                PatchCounters()[kWdtArenaFix]++;
            }
            return n;
        }
    }
}
