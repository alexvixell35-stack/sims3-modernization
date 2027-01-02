using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // moodletclick (docs/12766), ON by default (a fault of our own autonomyfailcooldown). No tuning change, nothing new in a save. [verified, decompiled]
    //
    // A click on a need moodlet runs Autonomy.AutoSolveCommodity. For an animal it searches twice: first with the mark UserDirected, then once more with the mark
    // Autonomous, because only that search looks at what the animal does alone (graze, gallop, drink at the pond). autonomyfailcooldown takes the second search for
    // free will and refuses what failed twice in the last hour: the click does nothing for up to two hours.
    //
    // Fix: in that second search nothing is refused. It is known by the search type BuffAutoSolve together with mForceScoreSoloInteractions, which only
    // AutoSolveCommodity sets. The type alone is not enough: BuffManager.CreateInteractionForAutoSolveBuff uses it for the game's own picks of every Sim in need, and
    // there the cooldown is right.
    //
    // Counters: 125310 offers refused although the player asked (off) / 125311 let through (on) / 125312 errors.
    public static partial class Fixes
    {
        const int kMcl = 125310;

        static readonly FieldInfo sMclSolo = typeof(AutonomyT).GetField("mForceScoreSoloInteractions", kInstAll);

        // from AfcRefuse (AutonomyFailCooldown.cs), for an offer that is cooling down. True = do not refuse.
        static bool MclSpare(AutonomyT a)
        {
            if (a.CurrentSearchType != AutonomySearchType.BuffAutoSolve) return false;
            if (sMclSolo == null) { PatchCounters()[kMcl + 2]++; return false; }
            if (!(bool)sMclSolo.GetValue(a)) return false;
            if (!ShortcutOn("autonomyfailcooldown")) return false;  // a row left from before: nothing would be refused
            bool on = ShortcutOn("moodletclick");
            PatchCounters()[on ? kMcl + 1 : kMcl]++;
            return on;
        }
    }
}
