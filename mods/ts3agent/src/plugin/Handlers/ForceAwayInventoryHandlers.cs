using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // awayinventory_force (docs/2297): a genie lamp and three caught small pets made here go through EA's RestoreInventoryFromList into the pockets
    // of a Sim outside the played household. The Sim's own things are not touched, ours are destroyed at the end.
    public static partial class Handlers
    {
        static void RegisterForceAwayInventory() { Dispatcher.Register("awayinventory_force", AwyForce); }

        static object AwyForce(Args a)
        {
            RequireLive();
            Sim npc = null;
            foreach (Sim s in LotManager.Actors)
                if (s != null && !s.HasBeenDestroyed && s.IsNPC && s.IsHuman && s.Inventory != null && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove) { npc = s; break; }
            if (npc == null) throw new McpException("no grown Sim outside the played household is in the world");
            List<IGameObject> made = new List<IGameObject>();
            int kept = 0, carried = 0;
            try
            {
                GameObject lamp = GlobalFunctions.CreateObjectOutOfWorld("GenieLamp", ProductVersion.EP6) as GameObject;
                if (lamp != null) made.Add(lamp);
                foreach (MinorPetSpecies p in Enum.GetValues(typeof(MinorPetSpecies)))
                {
                    if (made.Count >= 4) break;
                    IGameObject pet = MinorPet.Make(p, true, false);
                    if (pet != null) made.Add(pet);
                }
                List<InventoryItem> list = new List<InventoryItem>();
                foreach (IGameObject o in made) if (npc.Inventory.CanAdd(o)) { list.Add(new InventoryItem(o, 0u)); carried++; }
                npc.Inventory.RestoreInventoryFromList(list);
                foreach (InventoryItem i in list) if (!i.Object.HasBeenDestroyed && npc.Inventory.Contains(i.Object)) kept++;
            }
            finally
            {
                foreach (IGameObject o in made)
                {
                    if (o.HasBeenDestroyed) continue;
                    if (npc.Inventory.Contains(o)) npc.Inventory.TryToRemove(o);
                    o.Destroy();
                }
            }
            Dictionary<string, object> d = new Dictionary<string, object>();
            string v = carried == 0 ? "NOT TESTED" : kept == carried ? "FIXED" : "BROKEN";
            d["verdict"] = "verdict: " + v + " (switch " + a.Str("sw", "unknown") + ")";
            d["line"] = "awayinventory: " + carried + " things given back to a Sim outside the played household, " + kept + " there; " + d["verdict"];
            return d;
        }

    }
}
