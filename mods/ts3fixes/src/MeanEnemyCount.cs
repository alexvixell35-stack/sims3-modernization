using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3205 meanenemycount (tuning kMeanEnemyCount, ON, performance beyond EA). MoodManager.UpdateMoodLerp asks
    //   TraitFunctions.MeanTraitMoodPenaltyForEnemies for every Mean-Spirited Sim on each mood update (the active Sim every
    //   sim tick). EA copies all of the Sim's relationships into a new array (Relationship.GetRelationships) and tests
    //   AreEnemies on each. The swap walks Relationship.sAllRelationships' inner dictionary in place (no copy, same count) and
    //   keeps the count for one sim-minute per Sim (an enemy made or lost shows within a sim-minute; the per-enemy tuning
    //   value is EA's). Memo only on the sim thread; cleared on world quit. Counters [32856] answers from the memo, [32857]
    //   counted in place, [32858] would (switch off), [32859] errors (EA's body runs instead).
    // Check: MeanEnemyCountChecks.cs.
    public static partial class Fixes
    {
        const int kMeMemo = 32856, kMeCounted = 32857, kMeWould = 32858, kMeErrors = 32859;
        const long kMeTicksPerBucket = 37; // SimClock ticks per sim-minute (EA's kSimulatorTicksPerSimMinute = 37.5)
        struct MeRec { public long Bucket; public int Enemies; }
        static readonly Dictionary<ulong, MeRec> sMeMemo = new Dictionary<ulong, MeRec>();

        static void ApplyMeanEnemyCount()
        {
            if (!ShortcutOn("meanenemycount")) return;
            if (Patch(typeof(TraitFunctions), "MeanTraitMoodPenaltyForEnemies", new Type[] { typeof(Sim) }, typeof(MeHook), "PenaltyHook", "PenaltyOrig"))
                World.OnWorldQuitEventHandler += delegate { sMeMemo.Clear(); };
        }

        // Enemies of desc, walked in place.
        internal static int MeCount(SimDescription desc)
        {
            Dictionary<SimDescription, Relationship> inner;
            if (desc == null || !Relationship.sAllRelationships.TryGetValue(desc, out inner)) return 0;
            int n = 0;
            foreach (Relationship r in inner.Values) if (r.AreEnemies()) n++;
            return n;
        }

        public class MeHook
        {
            public static float PenaltyHook(Sim sim)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("meanenemycount")) { c[kMeWould]++; return PenaltyOrig(sim); }
                try
                {
                    if (!sim.HasTrait(TraitNames.MeanSpirited)) return 0f; // EA: num stays 0
                    SimDescription d = sim.SimDescription;
                    long bucket = SimClock.CurrentTicks / kMeTicksPerBucket;
                    bool memo = OnSimThread();
                    MeRec r;
                    int n;
                    if (memo && sMeMemo.TryGetValue(d.SimDescriptionId, out r) && r.Bucket == bucket) { n = r.Enemies; c[kMeMemo]++; }
                    else
                    {
                        n = MeCount(d);
                        c[kMeCounted]++;
                        if (memo) { r.Bucket = bucket; r.Enemies = n; sMeMemo[d.SimDescriptionId] = r; }
                    }
                    return (float)n * TraitTuning.MeanTraitMoodPenaltyPerEnemy;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMeErrors]++; }
                return PenaltyOrig(sim);
            }
            public static float PenaltyOrig(Sim sim) { return 0f; } // receives TraitFunctions.MeanTraitMoodPenaltyForEnemies's body
        }
    }
}
