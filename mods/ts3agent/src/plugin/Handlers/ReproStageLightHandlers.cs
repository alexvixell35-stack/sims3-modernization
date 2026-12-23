using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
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
        delegate bool MvwRunFn();
        static void RegisterReproStageLight()
        {
            Dispatcher.Register("repro_stagelightstuck", ReproStageLightStuck);
            Dispatcher.Register("repro_magicvolunteerwait", ReproMagicVolunteerWait);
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
        // repro-1221 step for magicvolunteerwait (docs/2365): EA's MagicianCareer+MagicianStageTricks.Run with a volunteer that
        // is gone. A townie of another household is made next to the selected Sim and destroyed (its SimDescription stays),
        // the trick is made from EA's own Singleton definition (actor and target: the selected Sim) with that VolunteerSim
        // set, and EA's Run is called on a one-shot script task of its own. EA's wait reads VolunteerSim.InteractionQueue
        // (null once destroyed) and throws; the fix returns false at its first frame (volunteer gone).
        //   repro_magicvolunteerwait {phase: "run" | "result"}
        // Answer (run): {"scheduled":true,"volunteerGone":<bool>}; (result): {"done":<bool>,"returned":<bool>,"threw":"<type or empty>"}
        static bool sMvwDone, sMvwReturned;
        static string sMvwThrew = "";

        static object ReproMagicVolunteerWait(Args a)
        {
            Dictionary<string, object> r = Util.Obj();
            if (a.Str("phase", "run") == "result")
            {
                r["done"] = sMvwDone;
                r["returned"] = sMvwReturned;
                r["threw"] = sMvwThrew;
                return r;
            }
            Sim actor = Util.ActiveSim();
            if (actor == null) throw new McpException("repro_magicvolunteerwait: no selected Sim");
            Type trick = typeof(Sim).Assembly.GetType("Sims3.Gameplay.ActiveCareer.ActiveCareers.MagicianCareer+MagicianStageTricks");
            if (trick == null) throw new McpException("repro_magicvolunteerwait: no MagicianStageTricks (Showtime not installed)");
            FieldInfo single = trick.GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
            FieldInfo vol = trick.GetField("VolunteerSim", BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo run = trick.GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
            if (def == null || vol == null || run == null) throw new McpException("repro_magicvolunteerwait: MagicianStageTricks has no Singleton / VolunteerSim / Run");
            Sim v = null;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h == actor.Household || h.LotHome == null) continue;
                foreach (SimDescription d in h.SimDescriptions)
                    if (d != null && d.CreatedSim == null && d.IsHuman && d.YoungAdultOrAbove) { v = d.Instantiate(actor.Position); break; }
                if (v != null) break;
            }
            if (v == null) throw new McpException("repro_magicvolunteerwait: no townie to make as the volunteer");
            v.Destroy();
            InteractionInstance ii = def.CreateInstance(actor, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null || !trick.IsInstanceOfType(ii)) throw new McpException("repro_magicvolunteerwait: the definition made no MagicianStageTricks");
            vol.SetValue(ii, v);
            sMvwDone = false; sMvwReturned = false; sMvwThrew = "";
            Simulator.AddObject(new OneShotFunctionTask(delegate
            {
                try { sMvwReturned = ((MvwRunFn)Delegate.CreateDelegate(typeof(MvwRunFn), ii, run))(); }  // bind-ok: concrete; hooked, so Invoke would throw
                catch (Exception e) { Exception x = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e; sMvwThrew = x.GetType().Name; }
                sMvwDone = true;
            }));
            r["scheduled"] = true;
            r["volunteerGone"] = v.HasBeenDestroyed;
            return r;
        }
    }
}
