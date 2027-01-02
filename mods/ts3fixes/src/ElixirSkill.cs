using System;
using System.Collections.Generic;
using Sims3.Gameplay.Skills;

namespace Ts3Fixes
{
    // docs/2319 elixirskill: the Skill Booster and Enlightenment elixirs raise a random skill of the Sim. EA also draws skills that are already full, and then the elixir is used up for nothing.
    // Here a full skill is drawn only when the Sim has no other.
    public static partial class Fixes
    {
        static void ApplyElixirSkill()
        {
            Patch(typeof(SkillManager), "GetRandomVisibleSkillSimHas", new Type[] { typeof(List<SkillNames>) }, typeof(ElixirSkillHook), "PickHook", "PickOrig");
        }

        public class ElixirSkillHook
        {
            public Skill PickHook(List<SkillNames> skillsToOmit)
            {
                if (!ShortcutOn("elixirskill")) return PickOrig(skillsToOmit);
                List<SkillNames> omit = new List<SkillNames>(skillsToOmit);
                object o = this;
                foreach (Skill s in ((SkillManager)o).List) if (s.ReachedMaxLevel()) omit.Add(s.Guid);
                // all full: EA's own draw, because no answer means "start a new skill" to one caller
                return PickOrig(omit) ?? PickOrig(skillsToOmit);
            }

            public Skill PickOrig(List<SkillNames> skillsToOmit) { return null; }   // receives EA's body
        }
    }
}
