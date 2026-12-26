using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repro for ts3fixes traitweights (docs/2092, repro traitweights-forced). The switch is flipped by the repro's
    // patches steps, never here.
    // repro_traitweights {babies?: 12, seed?: 2092}: picks a mother and a father (instantiated human young adults or older)
    //   whose traits together hold at least one positive and one negative trait as EA's AddTraitsToList sorts them for a baby, then makes `babies` baby
    //   SimDescriptions with EA's Genetics.MakeDescendant(dad, mom, Baby, Female, averageMood 15, new Random(seed + i),
    //   interactive false, updateGenealogy false, setName false): the "average mood" branch of InheritTraits, whose two
    //   SelectGeneticTrait draws build the parent (or grandparent) weight list with AddWeights(pos) then AddWeights(neg). The
    //   babies are never instantiated nor added to a household and are disposed at once. Answer: mom, dad, pos, neg, babies,
    //   and the ts3fixes counter changes reordered / would / errors (slots 9977-9979) over the call.
    public static partial class Handlers
    {
        static void RegisterReproTraitWeights() { Dispatcher.Register("repro_traitweights", ReproTraitWeights); }

        static readonly CASAGSAvailabilityFlags sRtwBaby = CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(CASAgeGenderFlags.Baby | CASAgeGenderFlags.Human);

        static void RtwCount(SimDescription d, ref int pos, ref int neg)
        {
            if (d == null || d.TraitManager == null) return;
            foreach (Trait t in d.TraitManager.List)
            {
                // EA's AddTraitsToList filter for a baby: no horrible, reward or baby-invalid trait
                if (t == null || (float)t.Score < TraitManager.HorribleScore || t.IsReward || !t.TraitValidForAgeSpecies(sRtwBaby)) continue;
                if (t.Score < 0) neg++; else pos++;
            }
        }

        static object ReproTraitWeights(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 9979) throw new McpException("repro_traitweights: ts3fixes counters missing (mod not loaded or too old)");
            List<SimDescription> moms = new List<SimDescription>(), dads = new List<SimDescription>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s != null && !s.HasBeenDestroyed ? s.SimDescription : null;
                if (d == null || !d.IsHuman || !d.YoungAdultOrAbove || d.IsDead || d.TraitManager == null) continue;
                (d.IsFemale ? moms : dads).Add(d);
            }
            SimDescription mom = null, dad = null;
            int pos = 0, neg = 0;
            foreach (SimDescription m in moms)
            {
                foreach (SimDescription f in dads)
                {
                    int p = 0, n = 0;
                    RtwCount(m, ref p, ref n);
                    RtwCount(f, ref p, ref n);
                    if (p > 0 && n > 0) { mom = m; dad = f; pos = p; neg = n; break; }
                }
                if (mom != null) break;
            }
            if (mom == null) throw new McpException("repro_traitweights: no instantiated mother and father whose traits hold both a positive and a negative trait");
            int babies = (int)a.Long("babies", 12), seed = (int)a.Long("seed", 2092), made = 0;
            int[] b = (int[])c.Clone();
            for (int i = 0; i < babies; i++)
            {
                SimDescription baby = Genetics.MakeDescendant(dad, mom, CASAgeGenderFlags.Baby, CASAgeGenderFlags.Female, 15f, new Random(seed + i), false, false, false);
                if (baby == null) continue;
                made++;
                try { baby.Dispose(); } catch (Exception) { }
            }
            bool? on = ModOn("traitweights");
            int re = c[9977] - b[9977], would = c[9978] - b[9978], err = c[9979] - b[9979];
            Dictionary<string, object> r = Util.Obj();
            r["mom"] = mom.FullName;
            r["dad"] = dad.FullName;
            r["pos"] = pos;
            r["neg"] = neg;
            r["babies"] = made;
            r["reordered"] = re;
            r["would"] = would;
            r["errors"] = err;
            r["line"] = "traitweights force (switch " + (on == true ? "on" : "off") + "): " + made + " babies of " + mom.FullName + " and " + dad.FullName
                + " (" + pos + " positive, " + neg + " negative traits); reordered +" + re + ", would +" + would + ", errors +" + err
                + "; verdict: " + (on == true ? (re > 0 ? "FIXED" : "NOT HIT") : (would > 0 ? "BROKEN" : "NOT HIT"));
            return r;
        }
    }
}
