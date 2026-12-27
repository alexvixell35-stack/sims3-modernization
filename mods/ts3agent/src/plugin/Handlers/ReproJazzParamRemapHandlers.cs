using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Agent
{
    // repro_jazzparamremap {machine?, param?} (repro jazzparamremap-forced, docs/2211). Test step: acquires EA's state machine
    // (default "PoolTableTricks", the pool PerformForTips machine) on the selected Sim without a yield and sets the parameter
    // name EA's interaction sets (default "TrickSuccess", which the machine does not define) to no, a compiled
    // StateMachineClient.SetParameter(string, YesOrNo) call, the overload every bool SetParameter ends in, so the swapped
    // method runs as in PerformForTips. The client is disposed after. Answer: {machine, param, acquired}. Switch off: EA's
    // name goes through (would 11951); on: the machine's own name (swapped 11950).
    public static partial class Handlers
    {
        static void RegisterReproJazzParamRemap() { Dispatcher.Register("repro_jazzparamremap", ReproJazzParamRemap); }

        static object ReproJazzParamRemap(Args a)
        {
            RequireLive();
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null) throw new McpException("repro_jazzparamremap: no selected Sim");
            string machine = a.Str("machine", "PoolTableTricks"), param = a.Str("param", "TrickSuccess");
            StateMachineClient smc = StateMachineClient.Acquire(sim.ObjectId, machine, AnimationPriority.kAPDefault, false);
            if (smc == null) throw new McpException("repro_jazzparamremap: " + machine + " not acquired (busy driver)");
            try { smc.SetParameter(param, YesOrNo.no); }
            finally { smc.Dispose(); }
            Dictionary<string, object> r = Util.Obj();
            r["machine"] = smc.Name;
            r["param"] = param;
            r["acquired"] = true;
            return r;
        }
    }
}
