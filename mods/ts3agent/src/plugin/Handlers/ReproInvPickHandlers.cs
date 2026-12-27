using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_invpickhide {op: "arm" | "check" | "cleanup"} (repro-1221; forced repro invpickhide-forced). Any world.
    //   arm: a fresh Newspaper (else Homework: ICarryable, not ICustomCarryable, has an ItemComp; the catalogue sells no such
    //     object) goes into the active Sim's inventory (EA's Inventory.TryToAdd); EA's PutDown.Singleton is
    //     queued on it (RunFromInventory -> CarrySystem.PickUpFromSimInventory(Sim, ICarryable, true): TryToRemove, AddToWorld,
    //     SetHiddenFlags(Everything), carry machine, "PickUp" clip, SetHiddenFlags(Nothing) only after the clip). A task polls
    //     every frame and resets the Sim (EA's SetObjectToReset) as soon as the object is out of the inventory and hidden,
    //     i.e. inside the clip; the ResetException at the clip's yield skips EA's SetHiddenFlags(Nothing).
    //     Answer: {"item":<type>,"in_inventory":true,"queued":true}.
    //   check: {"item":..,"reset_in_clip":1 (reset done) | 0 (waiting) | -1 (never saw the window),"hidden":..,
    //     "in_inventory":..,"parent":..,"lost":..}. hidden / lost true is EA's bug (switch off), both false with the fix.
    //   cleanup: the objects made here are destroyed.
    //   The switches themselves are flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproInvPick() { Dispatcher.Register("repro_invpickhide", ReproInvPick); }

        static GameObject sRihItem;
        static int sRihReset;
        static readonly List<GameObject> sRihMade = new List<GameObject>();

        static object ReproInvPick(Args a)
        {
            RequireLive();
            string op = a.Str("op", "arm");
            Sim me = Util.ActiveSim();
            if (me == null || me.Inventory == null) throw new McpException("repro_invpickhide: no active Sim with an inventory");
            Dictionary<string, object> r = Util.Obj();
            if (op == "cleanup")
            {
                int n = 0;
                foreach (GameObject go in sRihMade)
                {
                    try { if (go == null || go.HasBeenDestroyed) continue; if (go.InInventory) me.Inventory.TryToRemove(go); go.Destroy(); n++; } catch (Exception) { }
                }
                sRihMade.Clear(); sRihItem = null;
                r["destroyed"] = n;
                return r;
            }
            if (op == "check")
            {
                if (sRihItem == null) throw new McpException("repro_invpickhide: arm first");
                GameObject o = sRihItem;
                bool inInv = o.InInventory || (o.ItemComp != null && o.ItemComp.InventoryParent != null);
                r["item"] = o.GetType().Name;
                r["reset_in_clip"] = sRihReset;
                r["hidden"] = !o.HasBeenDestroyed && o.GetHiddenFlags() != HiddenFlags.Nothing;
                r["in_inventory"] = inInv;
                r["parent"] = o.Parent != null;
                r["lost"] = !o.HasBeenDestroyed && !inInv && o.Parent == null;
                return r;
            }
            if (op != "arm") throw new McpException("repro_invpickhide: op arm|check|cleanup");
            GameObject item = null;
            foreach (string name in new string[] { "Newspaper", "Homework" })  // EA's carry-and-put-down objects; the catalogue sells none
            {
                GameObject go = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
                if (go == null) continue;
                bool good = go is ICarryable && !(go is ICustomCarryable) && go.ItemComp != null;
                if (!good || !me.Inventory.TryToAdd(go)) { go.Destroy(); continue; }
                item = go;
                break;
            }
            if (item == null) throw new McpException("repro_invpickhide: neither Newspaper nor Homework went into the inventory");
            sRihMade.Add(item);
            sRihItem = item;
            sRihReset = 0;
            InteractionInstance ii = PutDown.Singleton.CreateInstance(item, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            r["item"] = item.GetType().Name;
            r["in_inventory"] = item.InInventory;
            r["queued"] = me.InteractionQueue.Add(ii);
            RunAsync("repro_invpickhide reset-in-clip", delegate
            {
                for (int i = 0; i < 3000; i++)
                {
                    if (!item.InInventory && item.GetHiddenFlags() != HiddenFlags.Nothing) { me.SetObjectToReset(); sRihReset = 1; return; }
                    Simulator.Sleep(0);
                }
                sRihReset = -1;
            });
            return r;
        }
    }
}
