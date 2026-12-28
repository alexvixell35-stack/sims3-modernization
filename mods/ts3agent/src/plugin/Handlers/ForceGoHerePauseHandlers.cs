using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // goherepause_force (repro goherepause-force, docs/2984). GoHereWithSituation.RunInteraction runs a step of a group trip and then its end
    // callback, which orders the next step and plans the leader's route again.
    //   {op: "run"}    three test steps: one that succeeds, one that fails, one that throws
    //   {op: "read"}   could the callback wait? BROKEN = no, a plan in it runs in one go. Each callback and each clean-up must come once.
    public static partial class Handlers
    {
        delegate bool GhpfAsk();
        static GhpfAsk sGhpfMayYield;
        static bool sGhpfThrows;
        static int sGhpfDone, sGhpfFailed, sGhpfWaited, sGhpfClean;
        static Dictionary<string, object> sGhpf;

        [DoesntRequireTuning]
        internal class GhpfStep : Interaction<Sim, Sim>
        {
            [DoesntRequireTuning]
            class Definition : InteractionDefinition<Sim, Sim, GhpfStep>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return true; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "ts3agent: a step of a trip"; }
            }
            internal static readonly InteractionDefinition Singleton = new Definition();
            internal int Way;
            protected override bool Run()
            {
                Simulator.Sleep(0u);
                if (Way == 2) throw new InvalidOperationException("ts3agent test: the step throws");
                return Way == 0;
            }
            public override void Cleanup() { sGhpfClean++; base.Cleanup(); }
        }

        static void RegisterForceGoHerePause() { Dispatcher.Register("goherepause_force", ForceGoHerePause); }

        static void GhpfEnd(bool ok)
        {
            if (ok) sGhpfDone++; else sGhpfFailed++;
            if (sGhpfThrows || !sGhpfMayYield()) return;  // after an error EA's order stays, inside the block
            Simulator.Sleep(0u);
            sGhpfWaited++;
        }

        static object ForceGoHerePause(Args a)
        {
            RequireLive();
            if (a.Str("op", "read") == "run")
            {
                if (sGhpf != null && !sGhpf.ContainsKey("done")) throw new McpException("still running");
                Sim sim = TbNpc(null);
                Dictionary<string, object> r = sGhpf = Util.Obj();
                RunAsync("goherepause_force", delegate
                {
                    try
                    {
                        if (sim == null) throw new McpException("setup: no Sim for the test");
                        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                        {
                            Type t = asm.GetType("Ts3Fixes.Fixes", false);
                            if (t != null) sGhpfMayYield = (GhpfAsk)Delegate.CreateDelegate(typeof(GhpfAsk), t.GetMethod("MayYield", BindingFlags.Static | BindingFlags.NonPublic));  // bind-ok: our own question
                        }
                        if (!sGhpfMayYield()) throw new McpException("setup: the test itself may not sleep");
                        bool ok = true;
                        for (int way = 0; way < 3; way++)
                        {
                            sGhpfDone = sGhpfFailed = sGhpfWaited = sGhpfClean = 0;
                            GhpfStep step = (GhpfStep)GhpfStep.Singleton.CreateInstanceWithCallbacks(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true,
                                null, delegate { GhpfEnd(true); }, delegate { GhpfEnd(false); });
                            step.Way = way;
                            sGhpfThrows = way == 2;
                            r["step"] = way;
                            bool threw = false;
                            try { GoHereWithSituation.RunInteraction(step, sim); }
                            catch (InvalidOperationException) { threw = true; }
                            r[way == 0 ? "step that succeeds" : way == 1 ? "step that fails" : "step that throws"] = "end callback " + sGhpfDone + "+" + sGhpfFailed + ", clean-up " + sGhpfClean
                                + (sGhpfWaited > 0 ? ", the callback slept and went on" : ", the callback may not sleep") + (threw ? ", the error went on" : "");
                            if (sGhpfDone != (way == 0 ? 1 : 0) || sGhpfFailed != (way == 0 ? 0 : 1) || sGhpfClean != 1 || threw != (way == 2)) throw new McpException("order of the calls: " + way + ": " + sGhpfDone + ", " + sGhpfFailed + ", " + sGhpfClean + ", " + threw);
                            if (way < 2 && sGhpfWaited != 1) ok = false;
                        }
                        r["ok"] = ok;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { r["error"] = DescribeError(e); }
                    r["done"] = true;
                });
                return "started";
            }
            if (sGhpf == null) throw new McpException("not started");
            if (!sGhpf.ContainsKey("done")) throw new McpException("still running");
            if (sGhpf.ContainsKey("error")) throw new McpException("step " + sGhpf["step"] + ", callbacks " + sGhpfDone + "+" + sGhpfFailed + ", slept " + sGhpfWaited + ": " + (string)sGhpf["error"]);
            Dictionary<string, object> o = Util.Obj();
            foreach (KeyValuePair<string, object> k in sGhpf) if (k.Key != "ok" && k.Key != "done" && k.Key != "step") o[k.Key] = k.Value;
            o["line"] = "goherepause force (switch " + (ModOn("goherepause") == true ? "on" : "off") + "); verdict: " + ((bool)sGhpf["ok"] ? "FIXED" : "BROKEN");
            return o;
        }
    }
}
