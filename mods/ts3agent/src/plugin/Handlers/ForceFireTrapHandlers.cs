using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/2082 (repro firetrapdoors-force; ops setup|leave|read|undo; read prints "firetrapdoors force
    // (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since setup).
    //   setup  a townie stands in a room of the home lot, a large-fire job made for the test holds him as its trapped Sim, and
    //          EA's LockDoorsInRoom shuts the room
    //   leave  he stands at the mailbox, where EA's own reset puts a Sim that has no way out
    //   undo   the doors get their locks back
    public static partial class Handlers
    {
        delegate void FftLock(int roomId, List<int> traversedRooms);
        static readonly List<Door> sFftDoors = new List<Door>();
        static Sim sFftSim;
        static int[] sFftBase;

        static void RegisterForceFireTrap() { Dispatcher.Register("firetrapdoors_force", FireTrapForce); }

        static object FireTrapForce(Args a)
        {
            RequireLive();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 9935) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "undo") { FftUndo(); r["undone"] = true; return r; }
            if (op == "setup")
            {
                FftUndo();
                Lot lot = Sim.ActiveActor.LotHome;
                int room = 0;
                foreach (Door d in lot.GetObjects<Door>())
                    if (!d.IsLocked && !(d is IAmNotAFrontDoor))
                        foreach (int n in d.GetRoomConnections()) if (n != 0 && room == 0) room = n;
                if (room == 0) throw new McpException("no room with an open door on the home lot");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && s.Service == null && s.SimDescription.AssignedRole == null && !s.IsSleeping && s.Parent == null) { sFftSim = s; break; }
                if (sFftSim == null) throw new McpException("no townie in the world");
                sFftSim.Autonomy.IncrementAutonomyDisabled();
                sFftSim.InteractionQueue.CancelAllInteractions();
                Vector3 at = Vector3.Invalid;
                for (int k = 0; k < 400 && at == Vector3.Invalid; k++)
                {
                    Vector3 p = lot.GetRandomPosition(true, false);
                    if (World.GetRoomId(p) == room) at = p;
                }
                if (at == Vector3.Invalid) throw new McpException("no point found in room " + room);
                sFftSim.SetPosition(at);
                FireFightingJob job = (FireFightingJob)typeof(FireFightingJob).GetConstructor(f, null, Type.EmptyTypes, null).Invoke(null);
                FftJobLot(job, lot);
                List<Sim> trapped = new List<Sim>();
                trapped.Add(sFftSim);
                typeof(FireFightingJob).GetField("mTrappedSims", f).SetValue(job, trapped);
                foreach (Door d in lot.GetObjects<Door>()) if (d.LockType != CommonDoor.tLock.Nobody) sFftDoors.Add(d);
                sFftBase = (int[])c.Clone();
                ((FftLock)Delegate.CreateDelegate(typeof(FftLock), job, typeof(FireFightingJob).GetMethod("LockDoorsInRoom", f)))(room, new List<int>());  // bind-ok: EA's concrete method
                sFftDoors.RemoveAll(delegate (Door d) { return d.LockType != CommonDoor.tLock.Nobody; });
                if (sFftDoors.Count == 0) throw new McpException("EA locked no door of room " + room);
                r["room"] = room; r["doors_locked"] = sFftDoors.Count; r["sim"] = sFftSim.FullName;
                return r;
            }
            if (sFftBase == null || sFftSim == null) throw new McpException("firetrapdoors_force: run op setup first");
            if (op == "leave")
            {
                if (!GlobalFunctions.PlaceAtGoodLocation(sFftSim, new World.FindGoodLocationParams(Sims3.Gameplay.Core.Mailbox.GetMailboxOnLot(Sim.ActiveActor.LotHome).Position), false)) throw new McpException("no room at the mailbox");
                r["room"] = World.GetRoomId(sFftSim.Position);
                return r;
            }
            if (op != "read") throw new McpException("firetrapdoors_force: op setup|leave|read|undo");
            int shut = 0;
            foreach (Door d in sFftDoors) if (!d.HasBeenDestroyed && d.LockType == CommonDoor.tLock.Nobody) shut++;
            int caught = c[9930] - sFftBase[9930], back = c[9932] - sFftBase[9932], would = c[9934] - sFftBase[9934], err = c[9935] - sFftBase[9935];
            if (caught > 0 && err == 0 && would == 0 && c[9931] == sFftBase[9931]) throw new McpException("firetrapdoors_force: the fix has not looked at the trap twice yet");  // it looks every 5 sim minutes
            string verdict = err > 0 || caught == 0 ? "NOBUG" : would > 0 && back == 0 && shut == sFftDoors.Count ? "BROKEN" : back > 0 && would == 0 && shut == 0 ? "FIXED" : "NOBUG";
            r["line"] = "firetrapdoors force (switch " + (ModOn("firetrapdoors") == true ? "on" : "off") + "): the trapped Sim is out of the room, doors nobody may pass " + shut + " of " + sFftDoors.Count
                + "; traps recorded " + caught + ", would open " + would + ", doors opened " + back + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = back; r["errors"] = err;
            return r;
        }

        // Job.Lot reads the lot of the job's specification.
        static void FftJobLot(FireFightingJob job, Lot lot)
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo spec = typeof(Sims3.Gameplay.Careers.Job).GetField("Specification", f);
            object s = spec.FieldType.GetConstructor(f, null, Type.EmptyTypes, null).Invoke(null);
            spec.FieldType.GetField("mLot", f).SetValue(s, lot);
            spec.SetValue(job, s);
        }

        static void FftUndo()
        {
            foreach (Door d in sFftDoors)
                if (d != null && !d.HasBeenDestroyed && d.LockType == CommonDoor.tLock.Nobody) { d.SetLockType(CommonDoor.tLock.Anybody); d.StopEffect(); }
            sFftDoors.Clear();
            if (sFftSim != null && !sFftSim.HasBeenDestroyed) sFftSim.Autonomy.DecrementAutonomyDisabled();
            sFftSim = null; sFftBase = null;
        }
    }
}
