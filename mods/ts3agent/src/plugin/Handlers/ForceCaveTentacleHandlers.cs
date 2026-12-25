using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Agent
{
    // cavetentacle_force (repro cavetentacle-forced, docs/2153): a declined cave tunnel leaves the Sim on the far cave's list.
    // SIMULATED, one command: EA's Explore.AttemptToWarpDestinations of a free cave whose tunnel leads to another free cave is
    // called for the active Sim, who stays where he is. EA's dialogs are switched off for the call (ModalDialog.EnableModalDialogs):
    // the tunnel question then answers itself with No, EA's own path. A far cave whose tentacle waves just now counts as quiet for the
    // call: EA would let the Sim idle until it stops, which only the Sim's own task can do (r44-newip01). Afterwards the Sim is taken off the far cave's list.
    // Answer: "cavetentacle force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of this one call.
    public static partial class Handlers
    {
        static void RegisterForceCaveTentacle() { Dispatcher.Register("cavetentacle_force", ForceCaveTentacle); }

        const BindingFlags kFcvtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        delegate bool FcvtWarpFn();
        delegate IUnderwaterCaveDestination FcvtFarFn();

        static object ForceCaveTentacle(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null) throw new McpException("cavetentacle_force: no active Sim");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 10913) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Type explore = typeof(UnderwaterCave).GetNestedType("Explore", kFcvtAll);
            FieldInfo to = explore.GetField("mDestinationToWarpTo", kFcvtAll), listed = typeof(UnderwaterCave).GetField("mActorsReferencingMe", kFcvtAll), waves = typeof(UnderwaterCave).GetField("mIsTentacleWaving", kFcvtAll);
            MethodInfo linked = typeof(UnderwaterCave).GetMethod("GetNamedDestination", kFcvtAll);
            UnderwaterCave here = null, far = null;
            int caves = 0;
            foreach (UnderwaterCave u in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>())
            {
                if (u == null || !u.InWorld || u.InUse) continue;
                caves++;
                UnderwaterCave d = ((FcvtFarFn)Delegate.CreateDelegate(typeof(FcvtFarFn), u, linked))() as UnderwaterCave;  // bind-ok: EA's concrete method
                if (d == null || d == u || d.InUse || ((List<Sim>)listed.GetValue(d)).Contains(sim)) continue;
                here = u; far = d;
                break;
            }
            if (far == null) throw new McpException("cavetentacle_force: no free cave with a tunnel to another free cave among " + caves + " (Isla Paradiso needed)");
            InteractionDefinition def = (InteractionDefinition)explore.GetField("Singleton", kFcvtAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance i = def.CreateInstance(here, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            to.SetValue(i, far);
            List<Sim> list = (List<Sim>)listed.GetValue(far);
            int[] was = (int[])c.Clone();
            object waving = waves.GetValue(far);
            bool dialogs = ModalDialog.EnableModalDialogs, asked, declined, still;
            try
            {
                ModalDialog.EnableModalDialogs = false;
                waves.SetValue(far, false);
                asked = ((FcvtWarpFn)Delegate.CreateDelegate(typeof(FcvtWarpFn), i, explore.GetMethod("AttemptToWarpDestinations", kFcvtAll)))();  // bind-ok: EA's concrete method, hooked
                declined = to.GetValue(i) == null;
                still = list.Contains(sim);
            }
            finally
            {
                ModalDialog.EnableModalDialogs = dialogs;
                waves.SetValue(far, waving);
                to.SetValue(i, null);
                while (list.Remove(sim)) { }
            }
            if (!asked || !declined) throw new McpException("cavetentacle_force: EA did not come to the tunnel question (the far end was blocked)");
            int would = c[10912] - was[10912], dropped = c[10911] - was[10911], err = c[10913] - was[10913];
            string verdict = err > 0 ? "NOBUG" : still && would > 0 && dropped == 0 ? "BROKEN" : !still && dropped > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "cavetentacle force (switch " + (ModOn("cavetentacle") == true ? "on" : "off") + "): SIMULATED, tunnel declined, the far cave still lists the Sim " + still
                + "; would " + would + ", dropped " + dropped + ", errors " + err + "; verdict: " + verdict;
            r["would_10912"] = would; r["dropped_10911"] = dropped; r["errors_10913"] = err;
            return r;
        }
    }
}
