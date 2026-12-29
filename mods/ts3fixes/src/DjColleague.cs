using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.PerformanceObjects;

namespace Ts3Fixes
{
    // Two slips in EA's code (docs/12605), each with its own switch, both on. [verified, decompiled]
    //   djrandom: the DJ booth's random music is meant to be another kind than the one playing, but wraps around one too early: a beginner has two kinds, and the first is followed by itself every other time.
    //   colleagueknown: "are these two coworkers" asks the second Sim's list for the second Sim himself, so a coworker noted on that side only is no coworker.
    // Counters: djrandom [120906] would / [120907] put right / [120908] errors, colleagueknown [120909-120911] the same.
    public static partial class Fixes
    {
        const int kDcDj = 120906, kDcJob = 120909;

        static void ApplyDjColleague()
        {
            Patch(typeof(DJTurntable), "GetRandomGenre", new Type[] { typeof(Sim) }, typeof(DcDjHook), "GenreHook", "GenreOrig");
            Patch(typeof(Occupation), "HaveCoworkerRelation", new Type[] { typeof(SimDescription), typeof(SimDescription) }, typeof(DcJobHook), "RelationHook", "RelationOrig");
        }

        // how many kinds this DJ may play, as EA counts them
        static int DcUnlocked(DJTurntable booth, Sim dj)
        {
            int level = booth.GetDJLevel(dj), n = 0;
            if (level >= 0 && level <= 5)
                for (int i = 0; i < booth.RandomGenreIndex; i++) if (level >= DJTurntable.kGenreUnlockLevels[i]) n++;
            return n;
        }

        // one of the others, each as likely as the next; -1: there is no choice
        static int DcGenre(DJTurntable booth, Sim dj)
        {
            int n = DcUnlocked(booth, dj), now = booth.CurrentGenre;
            if (n < 2) return -1;
            PatchCounters()[kDcDj]++;
            if (!ShortcutOn("djrandom")) return -1;
            PatchCounters()[kDcDj + 1]++;
            if (now < 0 || now >= n) return RandomUtil.GetInt(n - 1);
            int pick = RandomUtil.GetInt(n - 2);
            return pick >= now ? pick + 1 : pick;
        }

        public class DcDjHook
        {
            public int GenreHook(Sim dj)
            {
                int genre = -1;
                try { genre = DcGenre((DJTurntable)(object)this, dj); }
                catch (Exception) { PatchCounters()[kDcDj + 2]++; }
                return genre >= 0 ? genre : GenreOrig(dj);
            }

            public int GenreOrig(Sim dj) { return 0; } // receives DJTurntable.GetRandomGenre
        }

        public class DcJobHook
        {
            public static bool RelationHook(SimDescription actor, SimDescription target)
            {
                if (RelationOrig(actor, target)) return true;
                try
                {
                    Occupation his = target.Occupation;
                    if (actor.Occupation == null || his == null || his.Coworkers == null || !his.Coworkers.Contains(actor)) return false;
                    PatchCounters()[kDcJob]++;
                    if (!ShortcutOn("colleagueknown")) return false;
                    PatchCounters()[kDcJob + 1]++;
                    return true;
                }
                catch (Exception) { PatchCounters()[kDcJob + 2]++; }
                return false;
            }

            public static bool RelationOrig(SimDescription actor, SimDescription target) { return false; } // receives Occupation.HaveCoworkerRelation
        }
    }
}
