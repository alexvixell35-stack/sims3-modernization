using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.ChallengeDelegates;

namespace Ts3Fixes
{
    // shellbottle (tuning kShellBottle, ON by default, restores EA intent; docs/2951). A message in a bottle no longer
    // counts as a seashell for the "Collect a $SeashellType" challenge circumstance (Island Paradise, 25 completions).
    //
    // [verified, decompiled ChallengeDelegateFunctions.ForcedMatchSeashellTypeIfNotBottle] The start function is meant to
    // hand back the collected shell's type as the node subject, and subject 0 (SeashellTypes.Undefined) for the three
    // bottle types. Its test is `guid != MessageInABottle || guid != MessageInABottleMapFrag || guid !=
    // MessageInABottlePlumbobIsland`: three != joined with || are true for every value, so the subject-0 branch never runs
    // and a bottle is handed back as its own type. SeashellTypeMatchesSubjectFeedbackFunction then compares the event's
    // type with the subject, finds them equal and counts the bottle. Bottles are Seashell objects and send the same
    // kShellCollected event (Collecting.cs), so every bottle picked up counts toward the 25.
    // Fix: after EA's body, a bottle's subject is replaced by EA's own other branch, Create(SeashellType, 0). The feedback
    // function never matches 0, so the bottle is not counted. Real shells are untouched. No tuning value changes.
    // All Sims, household included (the challenge is the player's own; EA's intended result). EA binds the function with
    // Delegate.CreateDelegate by name when the challenge data loads; the delegate names the same method whose body is
    // swapped, so it reaches the hook (same as cloudedshell's and horseranch's check functions).
    // The hook goes in only when the switch is on at load.
    //
    // Counters: [31010] bottles kept out of the count (on), [31011] would (runtime switch off: bottle counted as EA does),
    // [31012] errors; 31013-31019 spare. Check: ShellBottleChecks.cs.
    public static partial class Fixes
    {
        const int kShbFixed = 31010, kShbWould = 31011, kShbErrors = 31012;

        static void ApplyShellBottle()
        {
            if (!ShortcutOn("shellbottle")) return;
            Patch(typeof(ChallengeDelegateFunctions), "ForcedMatchSeashellTypeIfNotBottle", new Type[] { typeof(Event), typeof(ChallengeNode), typeof(Sim) }, typeof(ShbHook), "StartHook", "StartOrig");
        }

        // Pure: is this shell type one of the three message-in-a-bottle types the function's name excludes?
        internal static bool ShbIsBottle(SeashellTypes t)
        {
            return t == SeashellTypes.MessageInABottle || t == SeashellTypes.MessageInABottleMapFrag || t == SeashellTypes.MessageInABottlePlumbobIsland;
        }

        public class ShbHook
        {
            public static List<ChallengeNodeSubject> StartHook(Event e, ChallengeNode node, Sim Owner)
            {
                List<ChallengeNodeSubject> r = StartOrig(e, node, Owner);
                int[] c = PatchCounters();
                try
                {
                    GuidEvent<SeashellTypes> g = e as GuidEvent<SeashellTypes>;
                    if (g == null || r == null || r.Count != 1 || !ShbIsBottle(g.Guid)) return r;
                    if (r[0] == null || r[0].EnumValue == 0uL) return r;   // already EA's bottle branch (a core mod's fix)
                    if (!ShortcutOn("shellbottle")) { c[kShbWould]++; return r; }
                    r[0] = ChallengeNodeSubject.Create(ChallengeSubjectType.SeashellType, 0uL);
                    c[kShbFixed]++;
                }
                catch (Exception) { c[kShbErrors]++; }
                return r;
            }
            public static List<ChallengeNodeSubject> StartOrig(Event e, ChallengeNode node, Sim Owner) { return null; } // receives ForcedMatchSeashellTypeIfNotBottle's original body
        }
    }
}
