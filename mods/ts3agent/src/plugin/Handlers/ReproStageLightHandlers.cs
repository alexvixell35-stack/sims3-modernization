using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro-1221 step for stagelightstuck (docs/2365): runs EA's StageLightObject.StartSequence() (the public parameterless
    // override, which calls StartSequence(false), the method ts3fixes swaps) on a one-shot script task of its own, the way
    // the stage's show events call it. With a stale mTransitioning and the fix off, EA's `while (mTransitioning) Sleep(1)`
    // spins on that task, not on the agent's; a later reflect_set of mTransitioning false lets it finish.
    //   repro_stagelightstuck {target}   target: a path to the light, e.g. "@label:stl"
    // Answer: {"scheduled":true,"light":"<class>","transitioning":<flag before the call>}
    public static partial class Handlers
    {
        static void RegisterReproStageLight()
        {
            Dispatcher.Register("repro_stagelightstuck", ReproStageLightStuck);
        }

        static object ReproStageLightStuck(Args a)
        {
            object light = Resolve(a.Str("target"));
            if (light == null) throw new McpException("no light at " + a.Str("target"));
            MethodInfo seq = light.GetType().GetMethod("StartSequence", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            FieldInfo trans = null;
            for (Type t = light.GetType(); t != null && trans == null; t = t.BaseType)
                trans = t.GetField("mTransitioning", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (seq == null || trans == null) throw new McpException(light.GetType().Name + " is not a stage light (no StartSequence / mTransitioning)");
            bool before = (bool)trans.GetValue(light);
            Simulator.AddObject(new OneShotFunctionTask(delegate { seq.Invoke(light, null); }));
            Dictionary<string, object> r = Util.Obj();
            r["scheduled"] = true;
            r["light"] = light.GetType().Name;
            r["transitioning"] = before;
            return r;
        }
    }
}
