using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // bindghost_force (repros bindghostalarm-force, bindghostcap-force; docs/5800). Real EA methods only; the switches are flipped
    // by the repro's patches steps. Each call uses an urn it has not used before, so the OFF and the ON arm get fresh ones.
    //   {op: "alarm"} an urnstone in the world with a dead human out of the world spawns its NPC ghost with EA's
    //                 Urnstone.GhostSpawn(false) (CreateAlarmReturnToGrave puts the Return To Grave alarm on the ghost), then
    //                 EA's Urnstone.GhostToPlayableGhost (hooked) binds that ghost, as the Philosopher's Stone does, into an NPC
    //                 household with a home lot and room for a human. The held handle is read before and the global manager
    //                 asked after; a handle EA left is then removed by the step. Line
    //                 "bindghost alarm: <name> bound=<b> alarm_before=<b> alarm_left=<b>".
    //   {op: "cap"}   a new household (EA's Household.Create) gets six adult dogs (EA's GeneticsPet.MakeRandomPet: EA's pet cap
    //                 full) and a seventh dog gets an urn (EA's Urnstone.CreateGrave); EA's GhostToPlayableGhost (hooked) binds
    //                 that dog into the household at the active Sim's spot. EA's body tests the human cap only. Line
    //                 "bindghost cap: pets_before=6 bound=<b> pets_after=<n>".
    public static partial class Handlers
    {
        static void RegisterForceBindGhost() { Dispatcher.Register("bindghost_force", ForceBindGhost); }

        static readonly List<ulong> sBgfUsed1629 = new List<ulong>();

        static int BgfPets(Household h)
        {
            int n = 0;
            foreach (SimDescription d in h.AllSimDescriptions) if (d != null && !d.IsHuman) n++;
            return n;
        }

        static object ForceBindGhost(Args a)
        {
            RequireLive();
            string op = a.Str("op", "");
            Dictionary<string, object> r = Util.Obj();
            if (op == "alarm")
            {
                FieldInfo alarm = typeof(Urnstone).GetField("mGhostAlarm", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (alarm == null) throw new McpException("bindghost_force alarm: Urnstone.mGhostAlarm not found");
                Urnstone urn = null;
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                {
                    SimDescription d = u != null ? u.DeadSimsDescription : null;
                    if (d == null || !d.IsHuman || d.CreatedSim != null || u.MyGhost != null || u.InInventory || sBgfUsed1629.Contains(d.SimDescriptionId)) continue;
                    urn = u;
                    break;
                }
                if (urn == null) throw new McpException("bindghost_force alarm: no in-world urnstone with a dead human out of the world (kill_sim first)");
                Household hh = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h == Household.ActiveHousehold || h == Household.NpcHousehold || h.LotHome == null) continue;
                    if (h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) { hh = h; break; }
                }
                if (hh == null) throw new McpException("bindghost_force alarm: no NPC household with a home lot and room for a human");
                SimDescription dead = urn.DeadSimsDescription;
                sBgfUsed1629.Add(dead.SimDescriptionId);
                if (!urn.GhostSpawn(false) || urn.MyGhost == null) throw new McpException("bindghost_force alarm: EA's GhostSpawn refused " + dead.FullName);
                Sim ghost = urn.MyGhost;
                AlarmHandle h0 = (AlarmHandle)alarm.GetValue(urn);
                bool before = h0 != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h0, TimeUnit.Minutes) > 0f;
                bool bound = urn.GhostToPlayableGhost(hh, ghost.Position);
                bool left = h0 != AlarmHandle.kInvalidHandle && AlarmManager.Global.GetTimeLeft(h0, TimeUnit.Minutes) > 0f;
                if (left) { try { AlarmManager.Global.RemoveAlarm(h0); } catch (Exception) { } }
                r["sim"] = dead.FullName; r["bound"] = bound; r["alarm_before"] = before; r["alarm_left"] = left;
                r["line"] = "bindghost alarm: " + dead.FullName + " bound=" + (bound ? "true" : "false") + " alarm_before=" + (before ? "true" : "false")
                    + " alarm_left=" + (left ? "true" : "false");
                return r;
            }
            if (op == "cap")
            {
                Sim me = Sim.ActiveActor;
                if (me == null) throw new McpException("bindghost_force cap: no active Sim");
                Household hh = Household.Create();
                for (int i = 0; i < 6; i++)
                {
                    SimDescription p = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, i % 2 == 0 ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female, CASAgeGenderFlags.Dog);
                    if (p == null) throw new McpException("bindghost_force cap: EA's MakeRandomPet returned null");
                    hh.Add(p);
                }
                int before = BgfPets(hh);
                SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                Urnstone urn = dog != null ? Urnstone.CreateGrave(dog, false, false) : null;
                if (urn == null) throw new McpException("bindghost_force cap: EA's CreateGrave made no dog urn (Pets not installed?)");
                bool bound = urn.GhostToPlayableGhost(hh, me.Position);
                int after = BgfPets(hh);
                r["pets_before"] = before; r["bound"] = bound; r["pets_after"] = after;
                r["line"] = "bindghost cap: pets_before=" + before + " bound=" + (bound ? "true" : "false") + " pets_after=" + after;
                return r;
            }
            throw new McpException("bindghost_force: op must be alarm or cap");
        }
    }
}
