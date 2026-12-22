using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // carrydrive_force (repro carrydrive-force, docs/2744): Sim.GetVehicle skips every owned vehicle for a household Sim
    // with something in the right hand and hires a taxi. One call per arm, for the switch state it finds:
    //   the active Sim (throws for an NPC or a Sim that already carries something); its queue cleared; a usable car of its
    //   own (EA's GetOwnedAndUsableVehicle without pending mark and without bikes; when the household has none, a
    //   catalogue CarUsed1 is put into the Sim's inventory for the call); a catalogue Newspaper parented to the Sim's
    //   right-hand slot (the slot EA's GetObjectInRightHand reads); then EA's real sim.GetVehicle(lot, false).
    //   Afterwards everything is undone: a hired car and its driver destroyed, the own car's pending mark cleared, the
    //   newspaper and the lent car destroyed.
    //   Line "carrydrive force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = a hired car came back with a
    //   usable own car there and would (29941) is up; FIXED = an own car came back and fixed (29940) is up.
    //   UNWIRED = the call ran with the Sim holding the newspaper but seen (29943) did not move: the package's
    //   VlGetVehicleHook.GetHook has no CydBefore call. The first run (2026-12-22) was this: its test merge took
    //   celeblimoworld's side of the expected conflict in that method and dropped carrydrive's lines.
    public static partial class Handlers
    {
        const int kCdfFixed = 29940, kCdfWould = 29941, kCdfErr = 29942, kCdfSeen = 29943;

        static void RegisterForceCarryDrive() { Dispatcher.Register("carrydrive_force", ForceCarryDrive); }

        static object ForceCarryDrive(Args a)
        {
            RequireLive();
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null) throw new McpException("carrydrive_force: no active Sim in the world");
            if (sim.IsNPC) throw new McpException("carrydrive_force: the active Sim counts as an NPC");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCdfSeen) throw new McpException("carrydrive_force: ts3fixes counters too short (this ts3fixes build has no carrydrive)");
            if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions();
            if (sim.GetObjectInRightHand() != null) throw new McpException("carrydrive_force: the Sim already carries something");
            Lot lot = sim.LotCurrent;
            GameObject lent = null, paper = null;
            string got = "null", ownName = "none";
            bool hired = false, gotOwn = false;
            int fixd0 = c[kCdfFixed], would0 = c[kCdfWould], err0 = c[kCdfErr], seen0 = c[kCdfSeen];
            try
            {
                Vehicle own = sim.GetOwnedAndUsableVehicle(lot, false, false, false, false);
                if (!(own is Car))
                {
                    lent = GlobalFunctions.CreateObjectOutOfWorld("CarUsed1") as GameObject;
                    if (lent == null || !sim.Inventory.TryToAdd(lent)) throw new McpException("carrydrive_force: the household has no usable car and a CarUsed1 could not be lent to the Sim's inventory");
                    own = sim.GetOwnedAndUsableVehicle(lot, false, false, false, false);
                    if (!(own is Car)) throw new McpException("carrydrive_force: EA finds no usable car for the Sim even with a CarUsed1 in the inventory: the case cannot be shown");
                }
                ownName = own.GetType().Name + (lent != null ? " (lent)" : "");
                paper = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject;
                if (paper == null) throw new McpException("carrydrive_force: no Newspaper product");
                paper.ParentToSlot(sim, Sim.ContainmentSlots.RightHand);
                if (sim.GetObjectInRightHand() != paper) throw new McpException("carrydrive_force: the newspaper did not end up in the Sim's right hand");
                Vehicle v = sim.GetVehicle(lot, false);
                if (v != null)
                {
                    got = v.GetType().Name;
                    CarNpcWithNpcDriver cab = v as CarNpcWithNpcDriver;
                    hired = cab != null;
                    gotOwn = !hired && v is IOwnableVehicle;
                    if (hired)
                    {
                        Sim driver = cab.Driver;
                        if (driver != null && !driver.HasBeenDestroyed)
                        {
                            NpcDriversManager dm = CarNpcManager.Singleton == null ? null : CarNpcManager.Singleton.NpcDriversManager;
                            if (dm != null && dm.IsNpcDriver(driver)) dm.ReleaseNpcDriver(driver);
                            driver.Destroy();
                        }
                        if (!v.HasBeenDestroyed) v.Destroy();
                    }
                    else if (v is IOwnableVehicle) ((IOwnableVehicle)v).PendingUse = false;
                }
            }
            finally
            {
                if (paper != null && !paper.HasBeenDestroyed) { paper.UnParent(); paper.Destroy(); }
                if (lent != null && !lent.HasBeenDestroyed) { sim.Inventory.RemoveByForce(lent); lent.Destroy(); }
            }
            int fixd = c[kCdfFixed] - fixd0, would = c[kCdfWould] - would0, err = c[kCdfErr] - err0, seen = c[kCdfSeen] - seen0;
            bool? on = ModOn("carrydrive");
            string verdict = err > 0 ? "NOBUG" : seen == 0 ? "UNWIRED" : on == true ? (gotOwn && fixd > 0 ? "FIXED" : "NOBUG") : (hired && would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "carrydrive force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + " holding a Newspaper, usable own car " + ownName + ", GetVehicle gave " + got + (hired ? " (hired)" : gotOwn ? " (own)" : "")
                + "; seen " + seen + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["seen_" + kCdfSeen] = seen; res["would_" + kCdfWould] = would; res["fixed_" + kCdfFixed] = fixd; res["errors_" + kCdfErr] = err;
            return res;
        }
    }
}
