using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;

namespace Ts3Fixes
{
    // One owner for Sarcophagus.GetMummyIngredients, shared by every fix of its canopic jar list (canopicjars, TombFix1215.cs,
    // docs/2062; mummyjarcount, OccultGuards2.cs, docs/2098). Two swaps on the method chain, and the inner fix's trim hid the
    // case from the outer one (m1221a: the outer switch off still saw five jars, its would counter stayed 0). Each fix
    // registers its list step from its own Apply, behind its own switch at load; the first registration installs the hook.
    // The hook calls EA's body once, unchanged (EA marks the first five in use when the list reaches five and setInUse is
    // set), then hands every registered step the count EA found and the list. A step decides from EA's count, not from what
    // an earlier step left, so each fix's counters read the same alone or together. This file is the same on every branch
    // that uses it.
    public static partial class Fixes
    {
        internal delegate void SjStep(Sim sim, int eaCount, List<CollectableRelic> list);
        static readonly List<SjStep> sSjSteps = new List<SjStep>();
        static bool sSjHooked;

        // Adds a step; installs the shared hook on the first call. True when the hook is in place.
        static bool SjRegister(SjStep step)
        {
            if (step != null && !sSjSteps.Contains(step)) sSjSteps.Add(step);
            if (sSjHooked) return true;
            sSjHooked = Patch(typeof(Sarcophagus), "GetMummyIngredients", new Type[] { typeof(Sim), typeof(bool) }, typeof(SjJarHook), "JarsHook", "JarsOrig");
            return sSjHooked;
        }

        // The steps cut the list in place; trims to the same first five, so the order of the steps does not matter.
        static void SjTrim(List<CollectableRelic> list, int keep)
        {
            if (list != null && keep >= 0 && list.Count > keep) list.RemoveRange(keep, list.Count - keep);
        }

        public class SjJarHook
        {
            public List<CollectableRelic> JarsHook(Sim sim, bool setInUse)
            {
                List<CollectableRelic> list = JarsOrig(sim, setInUse);
                if (list == null) return list;
                int ea = list.Count;
                for (int i = 0; i < sSjSteps.Count; i++) sSjSteps[i](sim, ea, list);  // each step catches its own errors
                return list;
            }
            public List<CollectableRelic> JarsOrig(Sim sim, bool setInUse) { return null; } // receives Sarcophagus.GetMummyIngredients's original body
        }
    }
}
