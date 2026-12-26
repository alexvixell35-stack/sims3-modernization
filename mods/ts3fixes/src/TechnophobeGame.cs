using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // technophobegame (tuning kTechnophobeGame, ON by default, restores EA intent; docs/2600). Wires up a tunable EA tuned
    // but never read.
    //
    // [verified, decompiled Computer] Computer.kTechnophobeTraitMaximumGameTime ("Maximum amount of time that a Technophobe
    // Sim will play computer games", 20 in the shipped tuning) is read nowhere. The two game loops, PlayComputerGames.LoopDel
    // and PlayVideoPoker.LoopDel, end a Technophobe (AntiTV) Sim's session at kTechnophobeTraitMaximumChatTime (50) instead;
    // the chat interactions (ChatSpecific, ChatRandom) use the chat limit as they should. The store tablet's
    // PlayGameOnTablet.LoopDel copies the same choice (Computer's chat limit in a game loop).
    // Fix: the three loop delegates run EA's own body with the game limit in place of the chat limit. Everything else in
    // each body (the imaginary friend cancel, the events, the tablet's kGamingDuration and full-Fun exits) is EA's, line
    // for line. A player order is not blocked: the Sim plays, and the session ends at EA's tuned game length, as a chat
    // session already ends at the chat length. Applies to all Sims (a tunable restored, docs/1024).
    //
    // Counters: [13700] session ended at the game limit, earlier than EA's chat limit would have (NPC),
    //   [13701] the same for a household or selected Sim, [13702] errors (EA's chat limit kept for that tick),
    //   [14320] would: switch off at run time (hooks in), a Technophobe's session passed the game limit this tick while still
    //   under the chat limit, and EA's body ran on (read-only: the trait, the exit reason and the two limits).
    // Check: TechnophobeGameChecks.cs.
    public static partial class Fixes
    {
        const int kTpgNpc = 13700, kTpgHh = 13701, kTpgErrors = 13702, kTpgWould = 14320;
        static FieldInfo sTpgTabletDur;  // Tablet.kGamingDuration (private static, [Tunable], 120): the tablet game's length for other Sims

        static void ApplyTechnophobeGame()
        {
            if (!ShortcutOn("technophobegame")) return;
            sTpgTabletDur = typeof(Tablet).GetField("kGamingDuration", BindingFlags.Static | BindingFlags.NonPublic);
            Patch(typeof(Computer.PlayComputerGames), "LoopDel", null, typeof(TpgGamesHook), "LoopDelHook", "LoopDelOrig");
            Patch(typeof(Computer.PlayVideoPoker), "LoopDel", null, typeof(TpgPokerHook), "LoopDelHook", "LoopDelOrig");
            Patch(typeof(Tablet.PlayGameOnTablet), "LoopDel", null, typeof(TpgTabletHook), "LoopDelHook", "LoopDelOrig");
        }

        // Pure (also used by the check): does a Technophobe's game session end now? EA compares with '>' on the computer and
        // '>=' on the tablet; both kept.
        internal static bool TpgOver(bool technophobe, float lifeTime, float limit, bool inclusive)
        {
            return technophobe && (inclusive ? lifeTime >= limit : lifeTime > limit);
        }

        // Count a session the game limit ended before EA's chat limit would have (once: the exit reason is set right after).
        static void TpgCount(Sim a, float lifeTime, bool inclusive)
        {
            if (a.HasExitReason(ExitReason.Finished) || TpgOver(true, lifeTime, Computer.kTechnophobeTraitMaximumChatTime, inclusive)) return;
            PatchCounters()[IsPlayerSim(a) ? kTpgHh : kTpgNpc]++;
        }

        // Switch off (hooks in): the same read-only test as the on path, once per session (the tick the game limit is passed),
        // then EA's body runs and keeps the chat limit.
        static void TpgWould(Sim a, InteractionInstance.LoopData d, bool inclusive)
        {
            try
            {
                if (a == null || a.HasExitReason(ExitReason.Finished) || !a.HasTrait(TraitNames.AntiTV)) return;
                float g = Computer.kTechnophobeTraitMaximumGameTime, prev = d.mLifeTime - d.mDeltaTime;
                bool passed = inclusive ? d.mLifeTime >= g && prev < g : d.mLifeTime > g && prev <= g;
                if (passed && !TpgOver(true, d.mLifeTime, Computer.kTechnophobeTraitMaximumChatTime, inclusive)) PatchCounters()[kTpgWould]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTpgErrors]++; }
        }

        // EA's Computer.PlayComputerGames.LoopDel / PlayVideoPoker.LoopDel (identical bodies), with the game limit.
        static void TpgComputerLoop(Sim actor, Computer target, InteractionInstance.LoopData loopData)
        {
            OccultImaginaryFriend occult;
            if (loopData.mDeltaTime == loopData.mLifeTime && OccultImaginaryFriend.TryGetOccultFromSim(actor, out occult) && !occult.IsReal)
            {
                actor.AddExitReason(ExitReason.CanceledByScript);
                return;
            }
            if (TpgOver(actor.HasTrait(TraitNames.AntiTV), loopData.mLifeTime, Computer.kTechnophobeTraitMaximumGameTime, false))
            {
                TpgCount(actor, loopData.mLifeTime, false);
                actor.AddExitReason(ExitReason.Finished);
            }
            EventTracker.SendEvent(EventTypeId.kPlayedVideoOrComputerGame, actor, target);
            if (actor.LotCurrent.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.NerdShop)
                EventTracker.SendEvent(EventTypeId.kPlayedGamesAtNerdShop, actor, actor.LotCurrent);
        }

        // The tablet's length for a non-Technophobe: EA's kGamingDuration, read at use.
        static float TpgTabletDuration()
        {
            try { if (sTpgTabletDur != null) return (float)sTpgTabletDur.GetValue(null); }
            catch (Exception) { }
            PatchCounters()[kTpgErrors]++;
            return 120f;  // EA's code default
        }

        public class TpgGamesHook
        {
            public void LoopDelHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Interaction<Sim, Computer> ii = (Interaction<Sim, Computer>)(object)this;
                if (!ShortcutOn("technophobegame")) { TpgWould(ii.Actor, loopData, false); LoopDelOrig(smc, loopData); return; }
                TpgComputerLoop(ii.Actor, ii.Target, loopData);
            }
            public void LoopDelOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives the original LoopDel
        }

        public class TpgPokerHook
        {
            public void LoopDelHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Interaction<Sim, Computer> ii = (Interaction<Sim, Computer>)(object)this;
                if (!ShortcutOn("technophobegame")) { TpgWould(ii.Actor, loopData, false); LoopDelOrig(smc, loopData); return; }
                TpgComputerLoop(ii.Actor, ii.Target, loopData);
            }
            public void LoopDelOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives the original LoopDel
        }

        // EA's Tablet.PlayGameOnTablet.LoopDel, with the game limit for a Technophobe.
        public class TpgTabletHook
        {
            public void LoopDelHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Interaction<Sim, Tablet> ii = (Interaction<Sim, Tablet>)(object)this;
                Sim actor = ii.Actor;
                if (!ShortcutOn("technophobegame")) { TpgWould(actor, loopData, true); LoopDelOrig(smc, loopData); return; }
                OccultImaginaryFriend occult;
                if (loopData.mDeltaTime == loopData.mLifeTime && OccultImaginaryFriend.TryGetOccultFromSim(actor, out occult) && !occult.IsReal)
                {
                    actor.AddExitReason(ExitReason.CanceledByScript);
                    return;
                }
                bool technophobe = actor.HasTrait(TraitNames.AntiTV);
                float num = technophobe ? Computer.kTechnophobeTraitMaximumGameTime : TpgTabletDuration();
                if (loopData.mLifeTime >= num || actor.Motives.IsMax(CommodityKind.Fun))
                {
                    if (TpgOver(technophobe, loopData.mLifeTime, num, true)) TpgCount(actor, loopData.mLifeTime, true);
                    actor.AddExitReason(ExitReason.Finished);
                }
                EventTracker.SendEvent(EventTypeId.kPlayedVideoOrComputerGame, actor, ii.Target);
                if (actor.LotCurrent.GetMetaAutonomyVenueType() == MetaAutonomyVenueType.NerdShop)
                    EventTracker.SendEvent(EventTypeId.kPlayedGamesAtNerdShop, actor, actor.LotCurrent);
            }
            public void LoopDelOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // receives the original LoopDel
        }
    }
}
