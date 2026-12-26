using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // ghostlife_force (repro ghostlife-force, docs/5801). Real EA interactions on real Sims; the switches (and the test aid
    // ghostspawncaptest, which makes EA's GhostsInWorld count read as full inside a resurrect caller) are flipped by patches steps.
    //   {op: "reaper"}   an in-world urnstone of a dead human out of the world (kill_sim first, none used before) gets EA's
    //                    GrimReaperSituation.DeathResurrectSim (the pet-save success interaction) pushed on an NPC near it.
    //                    EA's Run: RouteToObjectRadius, GhostSpawn(false), then the ghost's ResurrectSim.
    //   {op: "reaper_read"} line "ghostlife reaper: <name> spawned=<b> ghost=<b>" (spawned = the dead Sim has a Sim again).
    //   {op: "ageup"}    a new toddler (EA's Sim.MakeRandomSim at the active Sim) becomes a playable ghost (EA's
    //                    Urnstone.SimToPlayableGhost: urn in its inventory), the urn is taken out and destroyed (a sold urn), and
    //                    EA's AgeUp.Execute queues its age-up (a bare AgeUp instance is refused: its own Test needs NewAge, which
    //                    only Execute sets; 12-22 load, queued=false).
    //   {op: "ageup_read"} line "ghostlife ageup: <name> child=<b> ghost=<b> grave=<b>".
    //   {op: "resurrect"} an NPC adult becomes a playable ghost the same way, loses its urn, and gets EA's Urnstone.ResurrectSim.
    //   {op: "resurrect_read"} line "ghostlife resurrect: <name> ghost=<b>" (EA's GhostToSim needs the urn: still a ghost).
    public static partial class Handlers
    {
        static void RegisterForceGhostLife() { Dispatcher.Register("ghostlife_force", ForceGhostLife); }

        static readonly List<ulong> sGlfUsed = new List<ulong>();
        static Urnstone sGlfUrn;
        static SimDescription sGlfDead;
        static Sim sGlfAge, sGlfRes;

        static Sim GlfNpc(Sims3.SimIFace.Vector3 near)
        {
            Sim best = null; float bd = float.MaxValue;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || s.Service != null) continue;
                SimDescription d = s.SimDescription;
                if (!d.IsHuman || !(d.YoungAdult || d.Adult) || d.IsGhost || s.Household == Household.ActiveHousehold || sGlfUsed.Contains(d.SimDescriptionId)) continue;
                float dd = (s.Position - near).LengthSqr();
                if (dd < bd) { bd = dd; best = s; }
            }
            return best;
        }

        // The urn SimToPlayableGhost has just made is in the ghost's inventory. FindGhostsGrave (Queries.GetObjects) lists a new object only from the
        // next tick on: it found none here, so the urn stayed and EA resurrected the Sim (12-22 load: "ghost=true grave=false", then ghost=false).
        static Urnstone GlfUrnOf(Sim s)
        {
            if (s.Inventory != null)
                foreach (Urnstone u in s.Inventory.FindAll<Urnstone>(false)) if (u != null && !u.HasBeenDestroyed && u.DeadSimsDescription == s.SimDescription) return u;
            return Urnstone.FindGhostsGrave(s);
        }

        static void GlfDropUrn(Sim s)
        {
            Urnstone u = GlfUrnOf(s);
            if (u == null) throw new McpException("ghostlife_force: the urn of the new ghost was not found");
            if (s.Inventory != null && s.Inventory.Contains(u)) s.Inventory.TryToRemove(u);
            u.Destroy();
        }

        static InteractionInstance sGlfRun;
        static Sim sGlfRunner;

        // The interaction the step pushed is still in the queue.
        static bool GlfRunning()
        {
            if (sGlfRun == null || sGlfRunner == null || sGlfRunner.HasBeenDestroyed || sGlfRunner.InteractionQueue == null) return false;
            foreach (InteractionInstance q in sGlfRunner.InteractionQueue.InteractionList) if (q == sGlfRun) return true;
            return false;
        }

        static string GlfB(bool b) { return b ? "true" : "false"; }

        static object ForceGhostLife(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> r = Util.Obj();
            if (op == "reaper")
            {
                Urnstone urn = null;
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                {
                    SimDescription d = u != null ? u.DeadSimsDescription : null;
                    if (d == null || !d.IsHuman || d.CreatedSim != null || u.MyGhost != null || u.InInventory || !u.InWorld || sGlfUsed.Contains(d.SimDescriptionId)) continue;
                    urn = u; break;
                }
                if (urn == null) throw new McpException("ghostlife_force reaper: no in-world urnstone with a dead human out of the world (kill_sim first)");
                Sim actor = GlfNpc(urn.Position);
                if (actor == null) throw new McpException("ghostlife_force reaper: no NPC adult in the world to run DeathResurrectSim");
                Type dr = typeof(GrimReaperSituation).GetNestedType("DeathResurrectSim", BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo single = dr != null ? dr.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
                InteractionDefinition def = single != null ? single.GetValue(null) as InteractionDefinition : null;
                if (def == null) throw new McpException("ghostlife_force reaper: GrimReaperSituation.DeathResurrectSim.Singleton not found");
                sGlfUsed.Add(urn.DeadSimsDescription.SimDescriptionId);
                sGlfUrn = urn; sGlfDead = urn.DeadSimsDescription;
                InteractionInstance ii = def.CreateInstance(urn, actor, new InteractionPriority(InteractionPriorityLevel.MaxDeath), false, false);
                bool queued = actor.InteractionQueue.AddNext(ii);
                sGlfRun = ii; sGlfRunner = actor;
                r["line"] = "ghostlife reaper: " + sGlfDead.FullName + " actor=" + actor.FullName + " queued=" + GlfB(queued);
                return r;
            }
            if (op == "reaper_read")
            {
                if (sGlfDead == null) throw new McpException("ghostlife_force: run op reaper first");
                Sim s = sGlfDead.CreatedSim;
                r["line"] = "ghostlife reaper: " + sGlfDead.FullName + " spawned=" + GlfB(s != null) + " ghost=" + GlfB(sGlfDead.IsGhost) + " running=" + GlfB(GlfRunning());
                return r;
            }
            if (op == "ageup" || op == "resurrect")
            {
                Sim me = Sim.ActiveActor;
                if (me == null) throw new McpException("ghostlife_force: no active Sim");
                Sim s = op == "ageup" ? Sim.MakeRandomSim(me.Position, CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female) : GlfNpc(me.Position);
                if (s == null) throw new McpException("ghostlife_force " + op + ": no Sim (" + (op == "ageup" ? "MakeRandomSim refused: household full?" : "no NPC adult") + ")");
                sGlfUsed.Add(s.SimDescription.SimDescriptionId);
                Urnstone.SimToPlayableGhost(s);
                bool ghost = s.SimDescription.IsGhost;
                GlfDropUrn(s);
                bool grave = s.Inventory != null && s.Inventory.Find<Urnstone>() != null;
                bool queued;
                if (op == "ageup")
                {
                    sGlfAge = s;
                    Sims3.Gameplay.ActorSystems.AgeUp.Execute(s.SimDescription, false, true, null);
                    queued = s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.ActorSystems.AgeUp.Singleton);
                }
                else
                {
                    Urnstone.ResurrectSim rs = Urnstone.ResurrectSim.Singleton.CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.High), false, false) as Urnstone.ResurrectSim;
                    if (rs != null) { rs.ResetAge = true; rs.MustRun = true; }
                    sGlfRes = s;
                    queued = rs != null && s.InteractionQueue.AddNext(rs);
                    sGlfRun = rs; sGlfRunner = s;
                }
                r["line"] = "ghostlife " + op + ": " + s.FullName + " ghost=" + GlfB(ghost) + " grave=" + GlfB(grave) + " queued=" + GlfB(queued);
                return r;
            }
            if (op == "ageup_read")
            {
                if (sGlfAge == null) throw new McpException("ghostlife_force: run op ageup first");
                SimDescription d = sGlfAge.SimDescription;
                r["line"] = "ghostlife ageup: " + d.FullName + " child=" + GlfB(d.Child) + " ghost=" + GlfB(d.IsGhost) + " grave=" + GlfB(Urnstone.FindGhostsGrave(d) != null);
                return r;
            }
            if (op == "resurrect_read")
            {
                if (sGlfRes == null) throw new McpException("ghostlife_force: run op resurrect first");
                r["line"] = "ghostlife resurrect: " + sGlfRes.FullName + " ghost=" + GlfB(sGlfRes.SimDescription.IsGhost) + " grave=" + GlfB(Urnstone.FindGhostsGrave(sGlfRes.SimDescription) != null) + " running=" + GlfB(GlfRunning());
                return r;
            }
            throw new McpException("ghostlife_force: op reaper|reaper_read|ageup|ageup_read|resurrect|resurrect_read");
        }
    }
}
