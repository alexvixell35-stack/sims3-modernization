using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/403 §4 lane G0: generic object catch-up framework. At each catch-up run (CxRun, the first slice of the page-in's
    // catch-up, no pass of its own) every object on the lot is classified to a family (P/R/D/T/H), `none` or `never` by
    // GenericCatchUpCore.Classify and one light line is logged per page-in. G0 APPLIES NOTHING: GcApply is the per-family hook
    // the later lanes (G1 producers, G2 decay, G3 processes) fill, each behind its own switch.
    //   Switch kCloudedGenericCatchUp (default ON: log and counters only; needs kCloudedCatchUp).
    //   Household: the active household's lot, an unknown scope (no active household) and objects held by a household, selected
    //   or unknown-scope Sim (IsPlayerSim, never lifted by HouseholdToo) are `never-hh`.
    //   Counters 6232-6241 (docs/registry.md fixes-6232): objects P, R, D, T, H, none, never, never-hh; lines; never once-skips (6241). `applied=` is in the line only.
    public static partial class Fixes
    {
        static readonly Dictionary<Type, int> sGcKind = new Dictionary<Type, int>();   // type -> family without the scope part

        static int GcKind(GameObject o)
        {
            Type ty = o.GetType();
            int k;
            if (sGcKind.TryGetValue(ty, out k)) return k;
            List<string> chain = new List<string>();
            for (Type t = ty; t != null && t != typeof(object); t = t.BaseType) chain.Add(t.Name);
            return sGcKind[ty] = GenericCatchUpCore.Classify(chain, false);
        }

        // held by a household, selected or unknown-scope Sim (parent chain); no generic per-object owner field exists [inferred]
        static bool GcHeldByPlayer(GameObject o)
        {
            for (IGameObject p = o.Parent; p != null; p = p.Parent)
            {
                Sim s = p as Sim;
                if (s != null) return IsPlayerSim(s);
            }
            return false;
        }

        // docs/403 §4.7: a `never` object (fish, cow plant, hazards) keeps its state at page-in: the GC-9 once-fire skips it.
        // Scope-free on purpose (a skip only matches vanilla, which never once-fires); counted in 6241 and in the catch-up line.
        static bool GcOnceSkip(CxJob job, GameObject o)
        {
            if (!Instantiator.kCloudedGenericCatchUp || GcKind(o) != GenericCatchUpCore.kNever) return false;
            job.NeverSkip++; PatchCounters()[6241]++;
            return true;
        }

        // G0 hook, stays 0: G1-G3 (docs/403 §4.8) apply per alarm inside the replay (CloudedCore.kProducerItems / kEndStateItems rows,
        // CxItemOn -> GcFamilyOn), which runs after CxRun's household / unknown-scope exits and CxFireDamp; GcClassify runs before both.
        static int GcApply(int kind, GameObject o, double dtH) { return 0; }

        // docs/403 §4.8: one default-off switch per family (G1 producers, G2 decay, G3 processes); off = the GC-9 once-fire as before
        static bool GcFamilyOn(char fam)
        {
            switch (fam)
            {
                case 'R': return Instantiator.kCloudedGenericProducers;
                case 'D': return Instantiator.kCloudedGenericDecay;
                case 'T': return Instantiator.kCloudedGenericProcesses;
                default: return false;
            }
        }

        // calls made through a generic family row: 9330 R, 9331 D, 9332 T (docs/registry.md fixes-9330)
        static void GcCount(string key)
        {
            char f = CloudedCore.GenericFamily(CloudedCore.CatchUpItem(key));
            if (f != 0) PatchCounters()[f == 'R' ? 9330 : f == 'D' ? 9331 : 9332]++;
        }

        static void GcClassify(Lot lot, ulong id, GameObject[] objs, double dtH)
        {
            int[] n = new int[GenericCatchUpCore.kKinds];
            int applied = 0, threw = 0;
            Household act = Household.ActiveHousehold;
            bool lotExempt = act == null || (lot.Household != null && lot.Household == act);
            foreach (GameObject o in objs)
            {
                if (o == null || o is Sim) continue;
                int k;
                try
                {
                    k = lotExempt || GcHeldByPlayer(o) ? GenericCatchUpCore.kHousehold : GcKind(o);
                    if (k >= GenericCatchUpCore.kPlant && k <= GenericCatchUpCore.kHazard) applied += GcApply(k, o, dtH);
                }
                catch (Exception) { threw++; k = GenericCatchUpCore.kHousehold; }   // unreadable = treated as household
                n[k]++;
            }
            int[] c = PatchCounters();
            c[6232] += n[GenericCatchUpCore.kPlant]; c[6233] += n[GenericCatchUpCore.kProducer]; c[6234] += n[GenericCatchUpCore.kDecay];
            c[6235] += n[GenericCatchUpCore.kProcess]; c[6236] += n[GenericCatchUpCore.kHazard]; c[6237] += n[GenericCatchUpCore.kNone];
            c[6238] += n[GenericCatchUpCore.kNever]; c[6239] += n[GenericCatchUpCore.kHousehold]; c[6240]++;
            CbDiag("clouded-generic: lot=0x" + id.ToString("X16") + " fam P=" + n[GenericCatchUpCore.kPlant] + " R=" + n[GenericCatchUpCore.kProducer] + " D=" + n[GenericCatchUpCore.kDecay]
                + " T=" + n[GenericCatchUpCore.kProcess] + " H=" + n[GenericCatchUpCore.kHazard] + " never=" + n[GenericCatchUpCore.kNever]
                + " never-hh=" + n[GenericCatchUpCore.kHousehold] + " none=" + n[GenericCatchUpCore.kNone] + " applied=" + applied
                + " dt=" + dtH.ToString("F1") + "h" + (act == null ? " unknown-scope" : lotExempt ? " household" : "") + (threw > 0 ? " threw=" + threw : ""));
        }
    }
}
