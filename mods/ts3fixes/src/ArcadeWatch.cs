using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.HobbiesSkills;

namespace Ts3Fixes
{
    // arcadewatch, arcadewatchhh (EA bug, both ON): tunings kArcadeWatch, kArcadeWatchHh; docs/12408.
    //
    // [verified, decompiled] Two scoring functions are named WatchGameScoringFunction (ArcadeMachineBase, CocktailTableArcadeMachine).
    // Autonomy.FindAllScoringFunctions stores them by bare name, the last type wins: the table's. For an upright machine it answers 0,
    // so nobody ever watches one by free will. Now the table's function hands an upright machine to that machine's own EA function.
    //
    // Counters: [119801] would (switch off), [119802] scored by the right function, [119803] left alone (a played Sim, hh off),
    // [119804] errors.
    public static partial class Fixes
    {
        const int kArwWould = 119801, kArwFixed = 119802, kArwPlayed = 119803, kArwErrors = 119804;

        static void ApplyArcadeWatch()
        {
            Patch(typeof(CocktailTableArcadeMachine), "WatchGameScoringFunction", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(ArwScoreHook), "ScoreHook", "ScoreOrig");
        }

        static float ArwScore(Sim actor, InteractionObjectPair pair, float ea)
        {
            try
            {
                if (pair == null || !(pair.Target is ArcadeMachineBase)) return ea;
                float own = ArcadeMachineBase.WatchGameScoringFunction(actor, pair);
                if (own == ea) return ea;
                int[] c = PatchCounters();
                if (!ShortcutOn("arcadewatch")) { c[kArwWould]++; return ea; }
                if (IsPlayerSim(actor) && !ShortcutOn("arcadewatchhh")) { c[kArwPlayed]++; return ea; }
                c[kArwFixed]++;
                return own;
            }
            catch (Exception e)
            {
                if (PatchCounters()[kArwErrors]++ < 5) DiagLine("arcadewatch: error " + e.GetType().Name + ": " + e.Message);
                return ea;
            }
        }

        public class ArwScoreHook
        {
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim Actor, InteractionObjectPair interactionObjectPair) { return ArwScore(Actor, interactionObjectPair, ScoreOrig(Actor, interactionObjectPair)); }
            public static float ScoreOrig(Sim Actor, InteractionObjectPair interactionObjectPair) { return 0f; } // receives CocktailTableArcadeMachine.WatchGameScoringFunction's original header
        }
    }
}
