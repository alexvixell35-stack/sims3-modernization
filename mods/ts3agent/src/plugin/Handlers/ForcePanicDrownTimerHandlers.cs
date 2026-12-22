using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // panicdrowntimer_force (repro panicdrowntimer-force, docs/2747): EA's Lifeguard+PanicAttack.DrownDelegate called three
    // times on an interaction made for the call (never queued), all in one synchronous call:
    //   the active Sim is both the drowning Sim and the lifeguard (mLifeguardID). For call 1 a Rescue instance is put at
    //   the head of the Sim's interaction queue and marked active, so EA's own test (CurrentInteraction is Rescue) holds;
    //   it is taken out again before call 2 and the queue's head flag restored.
    //   call 1: lifetime kDrownTimeout + 1, lifeguard rescuing: EA's reset point.
    //   call 2: lifetime kDrownTimeout + 2, not rescuing: EA as shipped ends the wait (exit reason Finished); with the
    //   reset honoured the wait goes on.
    //   call 3 (only when call 2 did not end it): lifetime 2 * kDrownTimeout + 2: the restarted timeout has run out.
    //   The Finished exit reason is removed from the Sim at the end. Refused when the Sim already has it.
    //   answer: line "panicdrowntimer force (switch on|off): <sim>, timeout <n>; after the reset: ended <yes|no>; after the
    //   restarted timeout: ended <yes|no|->; would <n>, fixed <n>, errors <n>; verdict: BROKEN|FIXED|NOBUG" and the deltas.
    public static partial class Handlers
    {
        const int kPdfWould = 28516, kPdfFixed = 28517, kPdfErr = 28518;

        static void RegisterForcePanicDrownTimer() { Dispatcher.Register("panicdrowntimer_force", ForcePanicDrownTimer); }

        static object ForcePanicDrownTimer(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || sim.InteractionQueue == null) throw new McpException("panicdrowntimer_force: no active Sim");
            if (sim.HasExitReason(ExitReason.Finished)) throw new McpException("panicdrowntimer_force: the active Sim already has the Finished exit reason; try again");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPdfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without PanicDrownTimer.cs counters)");
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            Type t = typeof(Lifeguard.PanicAttack);
            MethodInfo m = t.GetMethod("DrownDelegate", any);
            FieldInfo ft = t.GetField("kDrownTimeout", any), fl = typeof(InteractionQueue).GetField("mInteractionList", any), fh = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", any);
            if (m == null || ft == null || fl == null || fh == null) throw new McpException("panicdrowntimer_force: Lifeguard+PanicAttack.DrownDelegate / kDrownTimeout or the queue fields not found (Island Paradise missing?)");
            float timeout = (float)ft.GetValue(null);
            Lifeguard.PanicAttack pa = (Lifeguard.PanicAttack)Activator.CreateInstance(t, true);
            pa.InstanceActor = sim;
            pa.Actor = sim;  // EA reads the typed Actor field, which InstanceActor does not set
            pa.mLifeguardID = sim.SimDescription.SimDescriptionId;
            InteractionInstance rescue = (InteractionInstance)Activator.CreateInstance(typeof(Lifeguard.Rescue), true);
            InteractionInstance.InsideLoopFunction fn = (InteractionInstance.InsideLoopFunction)Delegate.CreateDelegate(typeof(InteractionInstance.InsideLoopFunction), pa, m);  // bind-ok: the class's own (DeclaredOnly) method; Invoke on the swapped body throws TargetException
            List<InteractionInstance> list = fl.GetValue(sim.InteractionQueue) as List<InteractionInstance>;
            if (list == null) throw new McpException("panicdrowntimer_force: the interaction queue's list is missing");
            bool head = (bool)fh.GetValue(sim.InteractionQueue);
            int w0 = c[kPdfWould], f0 = c[kPdfFixed], e0 = c[kPdfErr];
            bool end1, end2, end3 = false, ran3 = false;
            InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
            try
            {
                list.Insert(0, rescue);
                fh.SetValue(sim.InteractionQueue, true);
                try { ld.mLifeTime = timeout + 1f; fn(null, ld); }
                finally { list.Remove(rescue); fh.SetValue(sim.InteractionQueue, head); }
                end1 = sim.HasExitReason(ExitReason.Finished);
                ld.mLifeTime = timeout + 2f; fn(null, ld);
                end2 = sim.HasExitReason(ExitReason.Finished);
                if (!end2) { ran3 = true; ld.mLifeTime = timeout * 2f + 2f; fn(null, ld); end3 = sim.HasExitReason(ExitReason.Finished); }
            }
            finally { sim.RemoveExitReason(ExitReason.Finished); }
            int would = c[kPdfWould] - w0, fixd = c[kPdfFixed] - f0, err = c[kPdfErr] - e0;
            bool? on = ModOn("panicdrowntimer");
            string verdict = err > 0 || end1 ? "NOBUG" : end2 && would == 1 && fixd == 0 ? "BROKEN" : !end2 && end3 && fixd == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "panicdrowntimer force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", timeout " + timeout + "; after the reset: ended " + (end2 ? "yes" : "no")
                + "; after the restarted timeout: ended " + (ran3 ? (end3 ? "yes" : "no") : "-") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["ended_at_reset_call"] = end1; r["ended_after_reset"] = end2; r["ended_after_restarted_timeout"] = end3;
            r["would_" + kPdfWould] = would; r["fixed_" + kPdfFixed] = fixd; r["errors_" + kPdfErr] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
