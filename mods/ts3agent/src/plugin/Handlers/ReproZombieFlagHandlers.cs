using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Agent
{
    // repro_zombieflagsync (repro zombieflagsync-forced, docs/2097): SimDescription.IsZombie left true with no Zombie /
    // PermaZombie buff, the state a zombie Sim keeps when it is destroyed (buffs dropped without OnRemoval).
    //   {op: "flag", who: "npc"|"active"} picks a Sim (npc: an instantiated human young adult or older outside the active
    //       household, not selectable, not a zombie; active: the selected Sim), sets IsZombie = true with no buff (the broken
    //       state) and runs EA's OccultManager.SetupForInstantiatedSim on it, the call SimDescription.Instantiate makes for a
    //       new Sim (the ts3fixes hook sits there). Answer line "zombieflagsync repro (<who>): <name> buff=False
    //       iszombie_after=True|False". The switches are set by the repro's patches steps, never here.
    //   {op: "clear"} IsZombie back to false on the Sims this step flagged that have no zombie buff (repro cleanup).
    public static partial class Handlers
    {
        static void RegisterReproZombieFlag() { Dispatcher.Register("repro_zombieflagsync", ReproZombieFlag); }

        static readonly List<ulong> sRzfTouched = new List<ulong>();

        static bool RzfBuff(Sim s)
        {
            return s != null && s.BuffManager != null && s.BuffManager.HasAnyElement(BuffNames.Zombie, BuffNames.PermaZombie);
        }

        static object ReproZombieFlag(Args a)
        {
            RequireLive();
            string op = a.Str("op", "flag");
            Dictionary<string, object> r = Util.Obj();
            if (op == "clear")
            {
                int cleared = 0;
                foreach (ulong id in sRzfTouched)
                {
                    SimDescription d0 = SimDescription.Find(id);
                    if (d0 == null || !d0.IsZombie || RzfBuff(d0.CreatedSim)) continue;
                    d0.IsZombie = false;
                    cleared++;
                }
                sRzfTouched.Clear();
                r["line"] = "zombieflagsync repro clear: " + cleared + " flag(s) reset";
                return r;
            }
            if (op != "flag") throw new McpException("repro_zombieflagsync: op must be flag or clear");
            string who = a.Str("who", "npc");
            Sim sim = null;
            if (who == "active") sim = PlumbBob.SelectedActor;
            else if (who == "npc")
            {
                Household active = Household.ActiveHousehold;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null) continue;
                    SimDescription sd = s.SimDescription;
                    if (!sd.IsHuman || !sd.YoungAdultOrAbove || sd.IsZombie || RzfBuff(s) || sRzfTouched.Contains(sd.SimDescriptionId)) continue;
                    if (active != null && s.Household == active) continue;
                    sim = s;
                    break;
                }
            }
            else throw new McpException("repro_zombieflagsync: who must be npc or active");
            if (sim == null || sim.SimDescription == null) throw new McpException("repro_zombieflagsync: no " + who + " Sim to flag");
            SimDescription d = sim.SimDescription;
            if (RzfBuff(sim)) throw new McpException("repro_zombieflagsync: " + sim.FullName + " is a real zombie (buff present)");
            if (d.OccultManager == null) throw new McpException("repro_zombieflagsync: " + sim.FullName + " has no OccultManager");
            d.IsZombie = true;
            if (!sRzfTouched.Contains(d.SimDescriptionId)) sRzfTouched.Add(d.SimDescriptionId);
            d.OccultManager.SetupForInstantiatedSim();
            r["line"] = "zombieflagsync repro (" + who + "): " + sim.FullName + " buff=" + RzfBuff(sim) + " iszombie_after=" + d.IsZombie;
            r["iszombie_after"] = d.IsZombie;
            return r;
        }
    }
}
