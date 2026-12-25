using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // cavesurfaceshow_force (repro cavesurfaceshow-forced, docs/2152): the Sim is still hidden when EA's Explore.Run ends at a
    // surface marker. SIMULATED, one command: EA's Explore of a cave gets the state in which its Run ends after an accepted tunnel to
    // the surface (destination = a surface marker, the Sim's model hidden, as HideSimCallback does), then its Run is called for the
    // active Sim, who stands on land: the way to the cave cannot be planned, so Run ends in its first lines without showing the Sim,
    // and our hook sees that end. Nobody walks, dives or answers a dialog. Afterwards the Sim is visible again.
    // Answer: "cavesurfaceshow force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas of this one call.
    public static partial class Handlers
    {
        static void RegisterForceCaveSurface() { Dispatcher.Register("cavesurfaceshow_force", ForceCaveSurface); }

        const BindingFlags kFcvsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        delegate bool FcvsRunFn();

        static object ForceCaveSurface(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null) throw new McpException("cavesurfaceshow_force: no active Sim");
            if (sim.GetHiddenFlags() != HiddenFlags.Nothing) throw new McpException("cavesurfaceshow_force: the active Sim is hidden already");
            if (sim.Posture is ScubaDiving) throw new McpException("cavesurfaceshow_force: the active Sim is diving; he has to be on land");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 10903) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            Type explore = typeof(UnderwaterCave).GetNestedType("Explore", kFcvsAll);
            FieldInfo listed = typeof(UnderwaterCave).GetField("mActorsReferencingMe", kFcvsAll);
            UnderwaterCave cave = null;
            foreach (UnderwaterCave u in Sims3.Gameplay.Queries.GetObjects<UnderwaterCave>()) if (u != null && u.InWorld && !u.InUse) { cave = u; break; }
            if (cave == null) throw new McpException("cavesurfaceshow_force: no free cave (Isla Paradiso needed)");
            IUnderwaterCaveDestination up = null;
            foreach (UnderwaterCaveSurfaceDestinationMarker m in Sims3.Gameplay.Queries.GetObjects<UnderwaterCaveSurfaceDestinationMarker>()) { up = m; break; }
            bool real = up != null;
            if (!real) up = new UnderwaterCaveSurfaceDestinationMarker();  // only its IsCave (false) is read
            InteractionDefinition def = (InteractionDefinition)explore.GetField("Singleton", kFcvsAll | BindingFlags.DeclaredOnly).GetValue(null);
            InteractionInstance i = def.CreateInstance(cave, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            explore.GetField("mDestinationToWarpTo", kFcvsAll).SetValue(i, up);
            List<Sim> list = (List<Sim>)listed.GetValue(cave);
            int[] was = (int[])c.Clone();
            Sim.RouteFailFrequency fail = sim.PlayRouteFailFrequency;
            bool explored;
            HiddenFlags after;
            try
            {
                sim.PlayRouteFailFrequency = Sim.RouteFailFrequency.NeverPlayRouteFail;
                sim.SetHiddenFlags(HiddenFlags.Model);
                explored = ((FcvsRunFn)Delegate.CreateDelegate(typeof(FcvsRunFn), i, explore.GetMethod("Run", kFcvsAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)))();  // bind-ok: EA's concrete method, hooked
                after = sim.GetHiddenFlags();
            }
            finally
            {
                sim.SetHiddenFlags(HiddenFlags.Nothing);
                sim.PlayRouteFailFrequency = fail;
                sim.RemoveExitReason(ExitReason.RouteFailed);
                while (list.Remove(sim)) { }
            }
            if (explored) throw new McpException("cavesurfaceshow_force: EA's Run did not end at the way to the cave");
            int shown = c[10900] - was[10900], would = c[10901] - was[10901], err = c[10903] - was[10903];
            bool hidden = after == HiddenFlags.Model;
            string verdict = err > 0 ? "NOBUG" : hidden && would > 0 && shown == 0 ? "BROKEN" : after == HiddenFlags.Nothing && shown > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "cavesurfaceshow force (switch " + (ModOn("cavesurfaceshow") == true ? "on" : "off") + "): SIMULATED, at the end of the cave tunnel to the surface the Sim stays hidden " + hidden
                + "; would " + would + ", shown " + shown + ", errors " + err + "; verdict: " + verdict;
            r["real_marker"] = real;
            return r;
        }
    }
}
