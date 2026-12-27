using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // heirfamilyinv (tuning kHeirFamilyInv, ON by default; docs/2183). An improvement, not an EA bug fix, and a clear one.
    //
    // [verified, decompiled Sim] Sim.MoveInventoryItemsToAFamilyMember (death by the Grim Reaper, a playable ghost going back
    // to its grave; all three callers require an active household) picks the heir from Household.Sims. That list is built by
    // Household.Members.GetActorsOfType, which keeps only members whose SimDescription.CreatedSim is not null. With no other
    // human member in the world right now (the rest at boarding school, on the free vacation, away through the SimPort) the
    // heir is null, MoveInventoryItemsToSim(null) returns at once, and everything the Sim carried goes with the dead Sim.
    // Rule with the switch on: no heir found by EA's own test, but the household still has another living human member
    // (Household.SimDescriptions, EA's same death and roommate tests) -> the items go to the household's family inventory, in
    // EA's own order: INotTransferableOnDeath items destroyed, the Sim's own imaginary friend dolls kept with the Sim, the rest
    // through EA's Inventory.MoveObjectsTo (which destroys what the target refuses; the family inventory refuses only
    // ICanNotAddToFamilyInventory). EA does the same move for a sold Plumbot (ServoBotPedestal: the bot's inventory to
    // Household.SharedFamilyInventory). EA's original then runs as always and still finds no heir.
    // No notice: EA's "Urnstone:TransferredInventoryTNS" text names the heir Sim, and there is none here.
    // Not touched: the heir EA finds (EA's code runs unchanged), a household with no other living human member, the move-out
    // path (GameplayMovingModel calls MoveInventoryItemsToSim itself and only when it found a Sim; the leaver keeps its things).
    // The hook goes in only when the switch is on at load.
    //
    // Counters: [28816] would (no heir, another member, runtime switch off: EA's result kept), [28817] inventories moved to the
    // family inventory, [28818] items that arrived there, [28819] errors (EA's result kept). 28820-28823 spare.
    // Check: HeirFamilyInvChecks.cs.
    public static partial class Fixes
    {
        const int kHfiWould = 28816, kHfiFixed = 28817, kHfiItems = 28818, kHfiErrors = 28819;

        static void ApplyHeirFamilyInv()
        {
            if (!ShortcutOn("heirfamilyinv")) return;
            Patch(typeof(Sim), "MoveInventoryItemsToAFamilyMember", Type.EmptyTypes, typeof(HfiHook), "MoveHook", "MoveOrig");
        }

        // Pure (also used by the check): does the family inventory take over? Only where EA's code would do nothing although
        // the household lives on.
        internal static bool HfiTakesOver(bool inventoryEmpty, bool eaHeir, bool otherLivingMember, bool familyInventory)
        {
            return !inventoryEmpty && !eaHeir && otherLivingMember && familyInventory;
        }

        static bool HfiAlive(SimDescription d)
        {
            return d.DeathStyle == SimDescription.DeathType.None || d.IsPlayableGhost;
        }

        // EA's own heir test (Sim.MoveInventoryItemsToAFamilyMember): any other instantiated human member, alive or a playable
        // ghost, on the same side of the NPC roommate line.
        internal static bool HfiEaHeir(Sim s)
        {
            Household h = s.Household;
            RoommateManager rm = Household.RoommateManager;
            foreach (Sim o in h.Sims)
                if (o != s && HfiAlive(o.SimDescription) && (rm == null || rm.IsNPCRoommate(o) == rm.IsNPCRoommate(s))) return true;
            return false;
        }

        // The same test over the member list that also holds members who are not in the world right now.
        internal static bool HfiOtherMember(Sim s)
        {
            Household h = s.Household;
            RoommateManager rm = Household.RoommateManager;
            foreach (SimDescription d in h.SimDescriptions)
                if (d != null && d != s.SimDescription && HfiAlive(d) && (rm == null || rm.IsNPCRoommate(d) == rm.IsNPCRoommate(s))) return true;
            return false;
        }

        internal static bool HfiCase(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Inventory == null || s.Household == null || s.SimDescription == null) return false;
            Household h = s.Household;
            bool fam = h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null;
            return HfiTakesOver(s.Inventory.IsEmpty, HfiEaHeir(s), HfiOtherMember(s), fam);
        }

        // EA's MoveInventoryItemsToSim body with the family inventory as the target. Returns the items that arrived.
        static int HfiMove(Sim s)
        {
            Sims3.Gameplay.Inventory from = s.Inventory, to = s.Household.SharedFamilyInventory.Inventory;
            foreach (INotTransferableOnDeath x in from.FindAll<INotTransferableOnDeath>(false)) x.Destroy();
            List<IGameObject> dolls = new List<IGameObject>();
            if (GameUtils.IsInstalled(ProductVersion.EP4))
            {
                ulong id = s.SimDescription.SimDescriptionId;
                foreach (IImaginaryDoll doll in from.FindAll<IImaginaryDoll>(false))
                {
                    if (doll.GetOwnerSimDescriptionId() != id) continue;
                    if (from.TryToRemove(doll)) dolls.Add(doll); else doll.Destroy();
                }
            }
            int before = to.NumItemsStored;
            try { if (!from.IsEmpty) from.MoveObjectsTo(to); }
            finally // the dolls go back even when the move throws
            {
                foreach (IGameObject doll in dolls)
                    if (!from.TryToAdd(doll)) doll.Destroy();
            }
            int moved = to.NumItemsStored - before;
            return moved < 0 ? 0 : moved;
        }

        public class HfiHook
        {
            public void MoveHook()
            {
                int[] c = PatchCounters();
                try
                {
                    Sim s = (Sim)(object)this;
                    if (HfiCase(s))
                    {
                        if (!ShortcutOn("heirfamilyinv")) c[kHfiWould]++; // switch flipped off after load: EA's result kept
                        else { int n = HfiMove(s); c[kHfiFixed]++; c[kHfiItems] += n; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHfiErrors]++; }
                MoveOrig();
            }
            public void MoveOrig() { } // the original
        }
    }
}
