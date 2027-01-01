using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // awayinventory (docs/2297, tuning kAwayInventory, on). The free vacation and the boarding school keep the pockets of a Sim who leaves town in a list and
    // give them back with Inventory.RestoreInventoryFromList. EA adds them there as if they were new: for a Sim outside the played household TryToAdd destroys
    // whatever is not INonPurgeableFromNPCInventory and still answers true. Switching the household is what ends a free vacation, so the loss is certain there.
    // The list holds only the Sim's own things: they go back with EA's own TryToAddTemporary, the same add without that purge.
    public static partial class Fixes
    {
        static void ApplyAwayInventory()
        {
            Patch(typeof(Inventory), "RestoreInventoryFromList", new System.Type[] { typeof(List<InventoryItem>) }, typeof(AwyRestoreHook), "RestoreHook", "RestoreOrig");
        }

        public class AwyRestoreHook
        {
            public void RestoreHook(List<InventoryItem> items)
            {
                Inventory inv = (Inventory)(object)this;
                Sim s = inv.Owner as Sim;
                if (items == null || s == null || !s.IsNPC || !ShortcutOn("awayinventory")) { RestoreOrig(items); return; }
                List<InventoryItem> refused = new List<InventoryItem>();
                foreach (InventoryItem item in items)
                    if (item != null && item.Object != null && !inv.TryToAddTemporary(item.Object)) refused.Add(item);
                RestoreOrig(refused);   // what the Sim cannot carry any more stays EA's case (or that of another hook on this method)
            }
            public void RestoreOrig(List<InventoryItem> items) { }
        }
    }
}
