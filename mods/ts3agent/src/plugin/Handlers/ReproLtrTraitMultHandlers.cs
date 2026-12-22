using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // repro_ltrtraitmult {change?: 10} (forced repro ltrtraitmult-forced).
    //   "An Office Hero who is Sim B of the relationship gets no bonus with a coworker", with EA's own methods, on NPC
    //   descriptions (not in the active household, so ltrtraitmult decides):
    //   1. an NPC with a job and an NPC he has never met, who is put on his coworker list; a new relationship, coworker first,
    //      so that the hero is Sim B.
    //   2. EA's LongTermRelationship.UpdateLiking(change) without the trait, then again with Office Hero (EA's AddElement; a
    //      reward trait, so no free trait slot is needed). ts3fixes' hook judges the second one.
    //   3. the trait, the coworker entry and the relationship are taken away again.
    //   Answer {"hero_is_b":true,"trait":true,"plain":..,"with":..,"boosted":<the second gain is larger>}.
    //   The switches are flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproLtrTraitMult() { Dispatcher.Register("repro_ltrtraitmult", ReproLtrTraitMult); }

        static bool RltNpc(SimDescription d)
        {
            return d != null && d.IsHuman && d.YoungAdultOrAbove && d.IsValidDescription && !d.IsDead && !d.IsEP11Bot && d.TraitManager != null
                && !d.TraitManager.HasElement(TraitNames.OfficeHero) && !d.TraitManager.HasElement(TraitNames.Shy);  // Shy asks whether they are friends
        }

        static object ReproLtrTraitMult(Args a)
        {
            RequireLive();
            float change = (float)a.Double("change", 10.0);
            SimDescription hero = null, other = null;
            List<SimDescription> all = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold) foreach (SimDescription d in h.AllSimDescriptions) if (RltNpc(d)) all.Add(d);
            foreach (SimDescription d in all) if (d.Occupation != null && d.Occupation.Coworkers != null) { hero = d; break; }
            if (hero == null) throw new McpException("repro_ltrtraitmult: no NPC with a job");
            foreach (SimDescription d in all)
                if (d != hero && d.Household != hero.Household && !hero.Occupation.Coworkers.Contains(d) && Relationship.Get(d, hero, false) == null) { other = d; break; }
            if (other == null) throw new McpException("repro_ltrtraitmult: that NPC knows everybody");
            Dictionary<string, object> r = Util.Obj();
            Relationship rel = null;
            try
            {
                hero.Occupation.Coworkers.Add(other);
                rel = Relationship.Get(other, hero, true);
                if (rel == null || rel.LTR == null) throw new McpException("repro_ltrtraitmult: no relationship");
                r["hero_is_b"] = rel.SimDescriptionB == hero;
                float x = rel.LTR.Liking;
                rel.LTR.UpdateLiking(change);
                float y = rel.LTR.Liking;
                hero.TraitManager.AddElement(TraitNames.OfficeHero);
                r["trait"] = hero.TraitManager.HasElement(TraitNames.OfficeHero);
                rel.LTR.UpdateLiking(change);
                float z = rel.LTR.Liking;
                r["plain"] = Math.Round(y - x, 3);
                r["with"] = Math.Round(z - y, 3);
                r["boosted"] = z - y > (y - x) * 1.1f;
                return r;
            }
            finally
            {
                hero.TraitManager.RemoveElement(TraitNames.OfficeHero);
                hero.Occupation.Coworkers.Remove(other);
                if (rel != null) Relationship.RemoveRelationship(rel);
            }
        }
    }
}
