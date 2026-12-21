using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repro for ts3fixes adoptexit, protest half (docs/2093, repro adoptexit-forced).
    // repro_adoptexit {}: builds a real ImprovedProtestSituation on the organizer's home lot (else the active lot) with EA's own
    //   constructor (organizer = a Sim in the world, cause 1, starts now), then clears its organizer id (mProtestOrganizer = 0) so
    //   OrganizerAsSim() is null, the state EA's step meets when the organizer is gone. Then EA's real state change
    //   SetState(new ProtestOutcomeBrokenUpByPolice(parent)) runs, which calls ProtestOutcomeBrokenUpByPolice.Init (the hooked
    //   method). EA's Init exits the situation and then calls ShowTNSIfSelectable on the null Sim: switch off it throws
    //   NullReferenceException (caught here and reported, adoptexit_would +1); switch on the step stops after Exit
    //   (adoptexit_protest +1). The situation is exited at the end in any case.
    // Answer: {"line":"adoptexit force: police step with no organizer, ea_threw=<type|none>, exited=<bool>", ...}
    public static partial class Handlers
    {
        static void RegisterReproAdoptExit() { Dispatcher.Register("repro_adoptexit", ReproAdoptExit); }

        static object ReproAdoptExit(Args a)
        {
            RequireLive();
            Dictionary<string, object> r = Util.Obj();
            Sim organizer = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                organizer = s;
                if (s.LotHome != null && !s.IsSelectable) break;
            }
            if (organizer == null) throw new McpException("repro_adoptexit: no Sim in the world");
            Lot lot = organizer.LotHome ?? LotManager.ActiveLot;
            if (lot == null) throw new McpException("repro_adoptexit: no lot");
            Type t = typeof(ImprovedProtestSituation);
            ConstructorInfo ctor = null;
            foreach (ConstructorInfo ci in t.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
                if (ci.GetParameters().Length == 6) ctor = ci;
            FieldInfo org = t.GetField("mProtestOrganizer", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (ctor == null || org == null) throw new McpException("repro_adoptexit: ImprovedProtestSituation constructor or mProtestOrganizer not found");
            ParameterInfo[] ps = ctor.GetParameters();
            ImprovedProtestSituation parent = (ImprovedProtestSituation)ctor.Invoke(new object[] { organizer, lot, SimClock.CurrentTime(), 0,
                Enum.ToObject(ps[4].ParameterType, 0), Enum.ToObject(ps[5].ParameterType, 1) });
            org.SetValue(parent, 0UL);
            string threw = "none";
            try
            {
                parent.SetState(new ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice(parent));
            }
            catch (Exception x)
            {
                Exception inner = x is TargetInvocationException && x.InnerException != null ? x.InnerException : x;
                threw = inner.GetType().Name;
            }
            bool exited = parent.SituationExited;
            if (!exited) { try { parent.Exit(); } catch (Exception) { } }
            r["organizer"] = organizer.FullName;
            r["lot"] = lot.Name;
            r["ea_threw"] = threw;
            r["exited"] = exited;
            r["line"] = "adoptexit force: police step with no organizer, ea_threw=" + threw + ", exited=" + (exited ? "true" : "false");
            return r;
        }
    }
}
