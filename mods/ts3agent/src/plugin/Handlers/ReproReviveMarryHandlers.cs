using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;

namespace Ts3Agent
{
    // Forced repro for ts3fixes revivemarry (docs/2090, repro revivemarry-forced). The switch is flipped by the repro's
    // patches steps, never here.
    // repro_revivemarry {op: "setup"}: a spawn_sims human (young adult or older, not selectable, in the world, not used by an
    //   earlier setup) dies the way EA's death code leaves it: SetDeathStyle(Electrocution), IsGhost, then EA's
    //   Urnstone.FinalizeSimDeath(desc, household, false), which sets Contactable and Marryable false; EA's
    //   Urnstone.CreateGrave(desc, false, false) makes its grave. Answer: sim, dead, marryable (false: the bug state).
    // {op: "trigger"}: EA's grave.GhostToSim(sim, false, false) (the revive every resurrect path calls; the ts3fixes hook runs
    //   after it), then the grave is let go of the Sim and destroyed. Answer line "revivemarry force (switch off|on): <sim>
    //   marryable before false, after <bool>; verdict: BROKEN (still false) | FIXED (true)".
    public static partial class Handlers
    {
        static void RegisterReproReviveMarry() { Dispatcher.Register("repro_revivemarry", ReproReviveMarry); }

        static readonly List<ulong> sRrmUsed = new List<ulong>();
        static Sim sRrmSim;
        static Urnstone sRrmGrave;

        static object ReproReviveMarry(Args a)
        {
            RequireLive();
            string op = a.Str("op", "setup");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Sim pick = null;
                foreach (Sim s in SpawnedInWorld())
                {
                    SimDescription d = s.SimDescription;
                    if (d == null || !d.IsHuman || !d.YoungAdultOrAbove || s.IsSelectable || d.IsDead || d.IsGhost) continue;
                    if (sRrmUsed.Contains(d.SimDescriptionId)) continue;
                    pick = s;
                    break;
                }
                if (pick == null) throw new McpException("repro_revivemarry setup: no unused spawn_sims human young adult or older in the world (spawn_sims first)");
                SimDescription sd = pick.SimDescription;
                sRrmUsed.Add(sd.SimDescriptionId);
                sd.SetDeathStyle(SimDescription.DeathType.Electrocution, false);
                sd.IsGhost = true;
                Urnstone.FinalizeSimDeath(sd, sd.Household, false);
                Urnstone grave = Urnstone.CreateGrave(sd, false, false);
                if (grave == null) throw new McpException("repro_revivemarry setup: EA's CreateGrave made no grave for " + pick.FullName);
                sRrmSim = pick;
                sRrmGrave = grave;
                r["sim"] = pick.FullName;
                r["dead"] = sd.IsDead;
                r["marryable"] = sd.Marryable;
                r["line"] = "revivemarry force setup: " + pick.FullName + " dead " + sd.IsDead + ", marryable " + sd.Marryable;
                return r;
            }
            if (op != "trigger") throw new McpException("repro_revivemarry: op must be setup or trigger");
            if (sRrmSim == null || sRrmGrave == null) throw new McpException("repro_revivemarry trigger: run op setup first");
            Sim sim = sRrmSim;
            Urnstone g = sRrmGrave;
            sRrmSim = null;
            sRrmGrave = null;
            bool before = sim.SimDescription.Marryable;
            try { g.GhostToSim(sim, false, false); }
            finally
            {
                try { g.SetDeadSimDescription(null); g.Destroy(); } catch (Exception) { }
            }
            bool after = sim.SimDescription.Marryable;
            bool? on = ModOn("revivemarry");
            r["sim"] = sim.FullName;
            r["dead"] = sim.SimDescription.IsDead;
            r["marryable"] = after;
            r["line"] = "revivemarry force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + " marryable before " + before + ", after " + after
                + "; verdict: " + (before ? "NOBUG" : after ? "FIXED" : "BROKEN");
            return r;
        }
    }
}
