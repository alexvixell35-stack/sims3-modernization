using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // repro_lifeoppnotice (repro-1221; forced repro lifeoppnotice-forced). No args.
    //   Drives one of the six skills that never call EA's Skill.TestForNewLifetimeOpp, with EA's own methods only, on a
    //   fresh NPC (no household change):
    //   1. Sim.MakeRandomSim (young adult) 6 m from the active Sim.
    //   2. SkillManager.AddElement(SkillNames.SocialNetworking) (EA's skill clone; University Life content).
    //   3. SocialNetworkingSkill.AddBlogSold(false): EA's counter update (mNumberOfBaronBlogs + 1, no five-star side path).
    //      ts3fixes' hook runs after it: switch off counts would-fix, switch on calls EA's TestForNewLifetimeOpp (tested).
    //   Answer: {"sim":..,"skill":true,"called":true}. skill false means the content is missing and the
    //   repro is hollow. The switch itself is flipped by the repro's `patches` steps, never here. The NPC is destroyed at the end.
    public static partial class Handlers
    {
        static void RegisterReproLifeOpp() { Dispatcher.Register("repro_lifeoppnotice", ReproLifeOpp); }

        static object ReproLifeOpp(Args a)
        {
            RequireLive();
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("repro_lifeoppnotice: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            Sim s = Sim.MakeRandomSim(me.Position + new Vector3(6f, 0f, 6f), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            if (s == null) throw new McpException("repro_lifeoppnotice: the game made no Sim");
            r["sim"] = s.FullName;
            try
            {
                SocialNetworkingSkill sk = s.SkillManager != null ? s.SkillManager.AddElement(SkillNames.SocialNetworking) as SocialNetworkingSkill : null;
                r["skill"] = sk != null;
                if (sk == null) throw new McpException("repro_lifeoppnotice: no Social Networking skill (University Life needed)");
                sk.AddBlogSold(false);
                r["called"] = true;
                return r;
            }
            finally
            {
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
            }
        }
    }
}
