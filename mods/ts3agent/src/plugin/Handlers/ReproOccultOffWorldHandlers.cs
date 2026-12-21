using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repro for ts3fixes occultoffworld, vampire half (docs/2094, repro occultoffworld-forced).
    // repro_occultoffworld {}: picks an off-world human (SimDescription with no CreatedSim, young adult or older, not in the
    //   active household, no occult, not pregnant; a different one each call), makes it a vampire with EA's
    //   OccultManager.AddOccultType(Vampire) (EA's OccultVampire.OnAddition adds VampireHiddenTrait off-world too), then
    //   removes it again with EA's OccultManager.RemoveOccultType(Vampire), which calls OccultVampire.OnRemoval (the hooked
    //   method). EA's OnRemoval returns at once for a Sim that is not instantiated, so the hidden trait stays (switch off:
    //   occultoffworld_would +1, trait_left=true); switch on the fix removes it (occultoffworld_vampire +1, trait_left=false).
    //   A trait EA left behind is removed by the step after the read, so the next load does not bring the vampire back.
    // Answer: {"line":"occultoffworld force: <name> vampire added=<bool> removed=<bool> trait_left=<bool>", ...}
    public static partial class Handlers
    {
        static void RegisterReproOccultOffWorld() { Dispatcher.Register("repro_occultoffworld", ReproOccultOffWorld); }

        static readonly List<ulong> sOowUsed = new List<ulong>();

        static object ReproOccultOffWorld(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Household active = Household.ActiveHousehold;
            SimDescription pick = null;
            if (Household.sHouseholdList != null)
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == active || h.AllSimDescriptions == null) continue;
                    foreach (SimDescription sd in h.AllSimDescriptions)
                    {
                        if (sd == null || sd.CreatedSim != null || !sd.IsHuman || !sd.YoungAdultOrAbove || sd.IsPregnant) continue;
                        if (sd.OccultManager == null || sd.OccultManager.HasAnyOccultType() || sd.IsGhost) continue;
                        if (sd.TraitManager == null || sOowUsed.Contains(sd.SimDescriptionId)) continue;
                        pick = sd;
                        break;
                    }
                    if (pick != null) break;
                }
            if (pick == null) throw new McpException("repro_occultoffworld: no off-world human young adult or older without an occult");
            sOowUsed.Add(pick.SimDescriptionId);
            bool added = pick.OccultManager.AddOccultType(OccultTypes.Vampire, false, false, false);
            if (!added) throw new McpException("repro_occultoffworld: EA's AddOccultType(Vampire) refused " + pick.FullName);
            bool removed = pick.OccultManager.RemoveOccultType(OccultTypes.Vampire);
            bool left = pick.TraitManager.HasElement(TraitNames.VampireHiddenTrait);
            if (left) pick.TraitManager.RemoveElement(TraitNames.VampireHiddenTrait);
            r["sim"] = pick.FullName;
            r["added"] = added;
            r["removed"] = removed;
            r["trait_left"] = left;
            r["line"] = "occultoffworld force: " + pick.FullName + " vampire added=" + (added ? "true" : "false") + " removed=" + (removed ? "true" : "false")
                + " trait_left=" + (left ? "true" : "false");
            return r;
        }
    }
}
