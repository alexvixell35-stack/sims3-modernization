using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // skill_elixir_force (docs/2319, ts3fixes ElixirSkill.cs): a household Sim has Painting at level 3 or a bit more and every other visible skill full or removed.
    //   200 draws of EA's random skill, then three times what EA does for the Enlightenment elixir when the Sim falls asleep. The skills stay: for a scratch save.
    public static partial class Handlers
    {
        static void RegisterForceElixirSkill()
        {
            Dispatcher.Register("skill_elixir_force", SkillElixirForce);
        }

        static object SkillElixirForce(Args a)
        {
            RequireLive();
            Sim s = null;
            Skill paint = null;
            foreach (Sim x in Household.ActiveHousehold.Sims)
            {
                if (!x.IsHuman || !x.SimDescription.TeenOrAbove) continue;
                paint = x.SkillManager.GetElement(SkillNames.Painting) ?? x.SkillManager.AddElement(SkillNames.Painting);
                if (paint != null && paint.SkillLevel <= 6) { s = x; break; }
            }
            if (s == null) throw new Exception("no Sim with little painting skill in the household");
            if (paint.SkillLevel < 3) paint.ForceSkillLevelUp(3);
            s.SkillManager.AddElement(SkillNames.Logic);
            s.SkillManager.AddElement(SkillNames.Cooking);
            int others = 0, removed = 0;
            foreach (Skill k in new List<Skill>(s.SkillManager.List))
            {
                if (k.IsHiddenSkill() || k == paint) continue;
                k.ForceSkillLevelUp(k.MaxSkillLevel);
                if (k.ReachedMaxLevel()) others++;
                else { s.SkillManager.RemoveElement(k.Guid); removed++; }   // a level of it needs more than points
            }
            int full = 0, none = 0;
            for (int i = 0; i < 200; i++)
            {
                Skill k = s.SkillManager.GetRandomVisibleSkillSimHas();
                if (k == null) none++; else if (k.ReachedMaxLevel()) full++;
            }
            int before = paint.SkillLevel;
            for (int i = 0; i < 3; i++) s.HandleEnlightenedPotions(false);
            int gained = paint.SkillLevel - before;
            bool fine = full == 0 && none == 0 && gained == 3;
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "elixirskill: " + s.FullName + ", painting " + before + ", " + others + " full skills (" + removed + " removed): a full skill in " + full + " of 200 draws, none in " + none + "; three elixirs raise painting by " + gained;
            r["verdict"] = fine ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }
    }
}
