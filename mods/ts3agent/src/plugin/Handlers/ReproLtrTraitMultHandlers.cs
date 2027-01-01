using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;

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
    //   The switches are flipped by the repro's `patches` steps, never here; only {"case":"both"} (RltBoth) flips and restores them itself.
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
            if (a.Str("case", "") == "both") return RltBoth();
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

        // ---- case both: ltrtraitmult(hh) and officeheroboth(hh) (docs/2056) correct the Office Hero on the same method. However the four
        // switches stand, he gets EA's tuning once. In a build without officeheroboth its switches must change nothing.

        static readonly string[] kRltSwitches = { "ltrtraitmult", "ltrtraitmulthh", "officeheroboth", "officeherobothhh" };

        static void RltSet(string bits)
        {
            Dictionary<string, bool> sw = (Dictionary<string, bool>)AppDomain.CurrentDomain.GetData("ts3fixes.switches");
            for (int i = 0; i < 4; i++) sw[kRltSwitches[i]] = bits[i] == '1';
            Util.SwitchesChanged();
        }

        // what EA's UpdateLiking makes of the change, from a liking of 0
        static float RltMoved(Relationship rel, float change)
        {
            rel.LTR.SetLiking(0f);
            rel.LTR.UpdateLiking(change);
            float moved = rel.LTR.Liking;
            rel.LTR.SetLiking(0f);
            return moved;
        }

        static bool RltOtherIn()
        {
            foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                if (t != null) return t.GetNestedType("R15HeroHook", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) != null;
            }
            return false;
        }

        // One pair. bits: the four switches in the order of kRltSwitches. Every wrong number goes into bad; twice: of them, the bonus given twice.
        static string RltPair(string name, SimDescription hero, SimDescription other, bool played, bool heroIsA, bool otherIn, ref int rows, ref int twice, List<string> bad)
        {
            Relationship rel = null;
            string said = name + ":";
            bool added = false;
            try
            {
                if (!hero.Occupation.Coworkers.Contains(other)) { hero.Occupation.Coworkers.Add(other); added = true; }
                rel = heroIsA ? Relationship.Get(hero, other, true) : Relationship.Get(other, hero, true);
                if (rel == null || rel.LTR == null) throw new McpException("setup: no relationship, " + name);
                if ((heroIsA ? rel.SimDescriptionA : rel.SimDescriptionB) != hero) throw new McpException("setup: the hero is on the wrong side, " + name);
                float[] plain = new float[2];
                RltSet("0000");
                for (int i = 0; i < 2; i++) { plain[i] = RltMoved(rel, i == 0 ? 2f : -2f); if (Math.Abs(plain[i]) < 0.01f) throw new McpException("setup: the liking did not move without the trait, " + name); }
                hero.TraitManager.AddElement(TraitNames.OfficeHero);
                if (!hero.TraitManager.HasElement(TraitNames.OfficeHero)) throw new McpException("setup: the trait Office Hero was refused, " + name);
                foreach (string bits in new string[] { "0000", "1100", "1111", "1110", "0011", "1000", "0100", "1001", "0111", "1011" })
                {
                    RltSet(bits);
                    bool mine = bits[played ? 1 : 0] == '1', his = otherIn && bits[2] == '1' && (!played || bits[3] == '1');
                    said += " " + bits;
                    for (int i = 0; i < 2; i++)
                    {
                        float mult = i == 0 ? TraitTuning.OfficeHeroRelationshipMultiplier : TraitTuning.OfficeHeroRelationshipMultiplierLoss;
                        float want = heroIsA || mine || his ? mult : 1f, got = RltMoved(rel, i == 0 ? 2f : -2f) / plain[i];
                        said += (i == 0 ? "=" : "/") + Math.Round(got, 2);
                        rows++;
                        if (Math.Abs(got - want) <= 0.02f) continue;
                        if (Math.Abs(got - mult * mult) <= 0.02f) twice++;
                        bad.Add(name + " " + bits + (i == 0 ? " gain " : " loss ") + Math.Round(got, 2) + " not " + want);
                    }
                }
                return said;
            }
            finally
            {
                hero.TraitManager.RemoveElement(TraitNames.OfficeHero);
                if (added) hero.Occupation.Coworkers.Remove(other);
                if (rel != null) Relationship.RemoveRelationship(rel);
            }
        }

        static object RltBoth()
        {
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) throw new McpException("setup: no switch table");
            if (Household.ActiveHousehold == null) throw new McpException("setup: no played household");
            float up = TraitTuning.OfficeHeroRelationshipMultiplier, down = TraitTuning.OfficeHeroRelationshipMultiplierLoss;
            if (up <= 1.05f || down <= 0f || down >= 0.95f) throw new McpException("setup: the tuning of the Office Hero is " + up + " and " + down + ", nothing to measure");
            List<SimDescription> all = new List<SimDescription>(), family = new List<SimDescription>();
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsActive && !h.IsSpecialHousehold) foreach (SimDescription d in h.AllSimDescriptions) if (RltNpc(d)) all.Add(d);
            foreach (SimDescription d in Household.ActiveHousehold.AllSimDescriptions) if (RltNpc(d)) family.Add(d);
            if (family.Count == 0) throw new McpException("setup: no grown, not shy Sim without the trait in the played household");
            SimDescription hero = null, npc = null, mine = null;
            int jobs = 0;
            foreach (SimDescription d in all)
            {
                if (d.Occupation == null || d.Occupation.Coworkers == null) continue;
                jobs++; npc = null; mine = null;
                foreach (SimDescription o in all) if (o != d && o.Household != d.Household && !d.Occupation.Coworkers.Contains(o) && Relationship.Get(o, d, false) == null) { npc = o; break; }
                foreach (SimDescription o in family) if (Relationship.Get(o, d, false) == null) { mine = o; break; }
                if (npc != null && mine != null) { hero = d; break; }
            }
            if (hero == null) throw new McpException("setup: no NPC with a job who knows neither some NPC nor some Sim of the family; NPCs with a job " + jobs);
            bool otherIn = RltOtherIn();
            int rows = 0, twice = 0;
            List<string> bad = new List<string>();
            string said = "";
            bool[] had = new bool[4], was = new bool[4];
            for (int i = 0; i < 4; i++) { bool v; had[i] = sw.TryGetValue(kRltSwitches[i], out v); was[i] = v; }
            try
            {
                said = RltPair("npc", hero, npc, false, false, otherIn, ref rows, ref twice, bad);
                said += "; " + RltPair("played", hero, mine, true, false, otherIn, ref rows, ref twice, bad);
                said += "; " + RltPair("hero is A", hero, npc, false, true, otherIn, ref rows, ref twice, bad);
            }
            finally
            {
                for (int i = 0; i < 4; i++) if (had[i]) sw[kRltSwitches[i]] = was[i]; else sw.Remove(kRltSwitches[i]);
                Util.SwitchesChanged();
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "ltrtraitmult both: officeheroboth in this build " + (otherIn ? "yes" : "no") + ", tuning " + up + " and " + down + ", measured " + rows + ", wrong " + bad.Count + ", given twice " + twice
                + "; verdict: " + (bad.Count == 0 ? "FIXED" : twice > 0 ? "BROKEN" : "UNEXPECTED");
            if (bad.Count > 0) r["wrong"] = string.Join(", ", bad.ToArray());
            r["rows"] = said;
            return r;
        }
    }
}
