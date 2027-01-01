using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // resetskills_force {"mod":"NRaasOverwatch"|"NRaasMasterController"}: a town Sim with Logic 5, Photography and the moodlets Pumped and Zen gets the mod's own Sim reset
    //   (docs/2311, ts3fixes ResetSkills.cs). Compares the skill speeds before and after, and again when the moodlets have ended.
    public static partial class Handlers
    {
        static void RegisterForceResetSkills()
        {
            Dispatcher.Register("resetskills_force", ResetSkillsForce);
        }

        static object ResetSkillsForce(Args a)
        {
            RequireLive();
            Type reset = null;
            foreach (Assembly m in AppDomain.CurrentDomain.GetAssemblies()) if (m.GetName().Name == a.Str("mod")) reset = m.GetType("NRaas.CommonSpace.Tasks.ResetSimTask");
            if (reset == null) throw new Exception("mod not loaded: " + a.Str("mod"));
            SimDescription sd = null;
            int home = 0, logic = 0, role = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s.LotHome != null && s.Household != Household.ActiveHousehold && s.SimDescription.IsHuman)
                {
                    home++;
                    if (s.SimDescription.AssignedRole != null) role++;
                    if (s.SkillManager != null && s.SkillManager.GetElement(SkillNames.Logic) != null) logic++;
                }
                if (s.LotHome != null && s.Household != Household.ActiveHousehold && s.SimDescription.TeenOrAbove && s.SimDescription.IsHuman && s.SimDescription.AssignedRole == null && s.SkillManager != null
                    && s.SkillManager.GetElement(SkillNames.Logic) == null && !s.BuffManager.HasElement(BuffNames.Pumped)) { sd = s.SimDescription; break; }
            }
            if (sd == null) throw new Exception("no town Sim without Logic: " + home + " Sims with a home, " + role + " in a role, " + logic + " with Logic");
            SkillNames[] names = { SkillNames.Photography, SkillNames.Athletic, SkillNames.MartialArts };
            foreach (SkillNames n in names) if (sd.SkillManager.GetElement(n) == null) sd.SkillManager.AddElement(n);
            sd.SkillManager.AddElement(SkillNames.Logic).ForceSkillLevelUp(5);
            float[] clean = RsfSpeeds(sd, names);
            sd.CreatedSim.BuffManager.AddElement(BuffNames.Pumped, Origin.None);
            sd.CreatedSim.BuffManager.AddElement(BuffNames.Zen, Origin.None);
            float[] before = RsfSpeeds(sd, names);
            reset.GetMethod("Perform", new Type[] { typeof(Sim), typeof(bool) }).Invoke(null, new object[] { sd.CreatedSim, true });
            float[] after = RsfSpeeds(sd, names);
            bool back = sd.CreatedSim.BuffManager.HasElement(BuffNames.Pumped) && sd.CreatedSim.BuffManager.HasElement(BuffNames.Zen);
            sd.CreatedSim.BuffManager.RemoveElement(BuffNames.Pumped);
            sd.CreatedSim.BuffManager.RemoveElement(BuffNames.Zen);
            float[] end = RsfSpeeds(sd, names);
            bool same = true;
            string line = "resetskills: " + sd.FullName + ", moodlets " + (back ? "came back" : "LOST") + ";";
            for (int i = 0; i < names.Length; i++)
            {
                line += " " + names[i] + " " + clean[i].ToString("0.000") + ", with moodlets " + before[i].ToString("0.000") + ", after the reset " + after[i].ToString("0.000") + ", moodlets over " + end[i].ToString("0.000") + ";";
                if (Math.Abs(before[i] - after[i]) > 0.001f || Math.Abs(clean[i] - end[i]) > 0.001f) same = false;
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = line;
            r["verdict"] = !back || clean[0] < 0.1f ? "verdict: NOSETUP" : same ? "verdict: FIXED" : "verdict: BROKEN";
            return r;
        }

        static float[] RsfSpeeds(SimDescription sd, SkillNames[] names)
        {
            float[] r = new float[names.Length];
            for (int i = 0; i < names.Length; i++) r[i] = sd.SkillManager.GetSkillGainModifier(names[i]);
            return r;
        }
    }
}
