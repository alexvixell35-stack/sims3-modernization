using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // discskillthrow_force (repro discskillthrow-force, docs/2746): the step EA's PlayCatchLoop takes after its roll,
    // SetParameter("IsSkilledThrow", <roll>) on a FlyingDisc+PlayCatchWithFlyingDiscInteraction, called `throws` times
    // (default 40) with EA's result for a thrower below the top Athletic level (false).
    //   The disc is EA's own CreateObjectOutOfWorld("flyingDisc", EP9), never added to the world and destroyed at the end;
    //   the active Sim is its CurThrower; the interaction is made for the call and never queued. Its state machine is
    //   EA's "FlyingDisc" acquired without a yield; when that is refused the call still reaches the swapped body, and
    //   EA's body then ends at its null state machine (caught here, named in the line).
    //   answer: line "discskillthrow force (switch on|off): <sim>, Athletic <level> of <max>, <n> throws, state machine
    //   <yes|none>; would <n>, fixed <n>, errors <n>; verdict: BROKEN|FIXED|NOBUG" and the deltas.
    //   BROKEN = every throw counted would (28504); FIXED = every throw rolled with the float chance (28505).
    //   Needs a thrower below the top level: the repro sets Athletic 5 first.
    public static partial class Handlers
    {
        const int kDsfWould = 28504, kDsfFixed = 28505, kDsfErr = 28506;

        static void RegisterForceDiscSkillThrow() { Dispatcher.Register("discskillthrow_force", ForceDiscSkillThrow); }

        static object ForceDiscSkillThrow(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || sim.SkillManager == null) throw new McpException("discskillthrow_force: no active Sim");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without DiscSkillThrow.cs counters)");
            int throws = (int)a.Long("throws", 40);
            if (throws < 1 || throws > 1000) throw new McpException("discskillthrow_force: throws 1..1000");
            Skill st = SkillManager.GetStaticSkill(SkillNames.Athletic);
            int level = sim.SkillManager.GetSkillLevel(SkillNames.Athletic), max = st == null ? -1 : st.MaxSkillLevel;
            FlyingDisc disc = GlobalFunctions.CreateObjectOutOfWorld("flyingDisc", ProductVersion.EP9) as FlyingDisc;
            if (disc == null) throw new McpException("discskillthrow_force: the game could not create a flyingDisc (University Life missing?)");
            StateMachineClient smc = null;
            int would, fixd, err, nulls = 0;
            try
            {
                disc.CurThrower = sim;
                FlyingDisc.PlayCatchWithFlyingDiscInteraction ii = new FlyingDisc.PlayCatchWithFlyingDiscInteraction();
                ii.InstanceActor = sim;
                ii.Actor = sim;  // EA reads the typed Actor field, which InstanceActor does not set
                ii.InteractionObjectPair = new InteractionObjectPair(FlyingDisc.PlayCatchWithFlyingDiscInteraction.Singleton, disc);
                try { smc = StateMachineClient.Acquire(sim.ObjectId, "FlyingDisc", AnimationPriority.kAPDefault, false); } catch (Exception) { smc = null; }
                ii.mCurrentStateMachine = smc;
                int w0 = c[kDsfWould], f0 = c[kDsfFixed], e0 = c[kDsfErr];
                for (int i = 0; i < throws; i++)
                {
                    try { ii.SetParameter("IsSkilledThrow", false); }
                    catch (NullReferenceException) { if (smc != null) throw; nulls++; }  // EA's body at its null state machine, after the hook
                }
                would = c[kDsfWould] - w0; fixd = c[kDsfFixed] - f0; err = c[kDsfErr] - e0;
            }
            finally
            {
                if (smc != null) try { smc.Dispose(); } catch (Exception) { }
                try { disc.Destroy(); } catch (Exception) { }
            }
            bool? on = ModOn("discskillthrow");
            string verdict = err > 0 ? "NOBUG" : would == throws && fixd == 0 ? "BROKEN" : fixd == throws && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "discskillthrow force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", Athletic " + level + " of " + max + ", " + throws + " throws, state machine "
                + (smc != null ? "yes" : "none") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would_" + kDsfWould] = would; r["fixed_" + kDsfFixed] = fixd; r["errors_" + kDsfErr] = err; r["null_state_machine_calls"] = nulls; r["verdict"] = verdict;
            return r;
        }
    }
}
