using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // takeallrefused (tuning kTakeAllRefused, ON by default; docs/3701).
    //
    // [verified, decompiled UI InventoryPanel.OnTakeAllButtonClick] Take All removes each stack from the open container
    // (TryRemoveStackFromInventory) and then calls TryAddNewStackToInventory on the Sim's inventory, ignoring its result.
    // [verified, Sims3GameplaySystems InventoryModel.TryAddNewStackToInventory -> Inventory.TryToAddStack / CanAdd /
    // ValidForThisInventory] the Sim's inventory refuses items whose ItemComponent does not list Sim as a valid inventory
    // (FamilyInventoryItem items such as bunk beds or group stations stored in a chest or display case) and items whose
    // CanAddToInventory refuses (DataDisc for another lot's inventory). [verified, Inventory.TryToRemoveStack -> RemoveInternal]
    // a removed stack's objects are put back in the scene out of world: a refused stack is lost from both inventories.
    //
    // Fix: a swap of OnTakeAllButtonClick (UI.dll, made only when the switch is on at load). Each stack is first tested with
    // EA's CanAddNewStackToInventory on the Sim's inventory; a refused stack stays in the container. If the add still fails
    // after the remove, the stack is put back into the container with EA's TryAddNewStackToInventory. Every stack the Sim can
    // take moves as in EA.
    //
    // Counters: [35808] would (stacks EA's Take All would lose, switch off at runtime), [35809] fixed (refused stacks left in
    // the container), [35810] put back after a failed add, [35811] errors (a stack lost anyway), [35812] Take All clicks seen.
    // Check: TakeAllRefusedChecks.cs.
    public static partial class Fixes
    {
        const int kTarWould = 35808, kTarFixed = 35809, kTarBack = 35810, kTarErrors = 35811, kTarClicks = 35812;
        static FieldInfo sTarSim, sTarSec;

        static void ApplyTakeAllRefused()
        {
            if (!ShortcutOn("takeallrefused")) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            Type panel = typeof(WindowBase).Assembly.GetType("Sims3.UI.Hud.InventoryPanel");  // internal class of UI.dll
            if (panel == null) { AppliedLog().Add("takeallrefused: not found: Sims3.UI.Hud.InventoryPanel"); return; }
            sTarSim = panel.GetField("mCurrentSimInventory", f);
            sTarSec = panel.GetField("mSecondaryInventory", f);
            if (sTarSim == null || sTarSec == null) { AppliedLog().Add("takeallrefused: not found: InventoryPanel inventory fields"); return; }
            Patch(panel, "OnTakeAllButtonClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) }, typeof(TarHook), "TakeHook", "TakeOrig");
        }

        // Pure: what happens to one stack. canAdd = the Sim's inventory takes it; on = switch. 0 = moved, 1 = lost (EA),
        // 2 = left in the container.
        internal static int TarPlan(bool canAdd, bool on)
        {
            if (canAdd) return 0;
            return on ? 2 : 1;
        }

        public class TarHook
        {
            public void TakeHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                int[] c = PatchCounters();
                c[kTarClicks]++;
                IInventory sim = null, sec = null;
                try { sim = sTarSim.GetValue(this) as IInventory; sec = sTarSec.GetValue(this) as IInventory; }
                catch (Exception) { }
                if (sim == null || sec == null) { TakeOrig(sender, eventArgs); return; }
                bool on = ShortcutOn("takeallrefused");
                if (!on)
                {
                    List<IInventoryItemStack> seen = sec.InventoryItems;
                    for (int i = 0; i < seen.Count; i++)
                        if (TarPlan(sim.CanAddNewStackToInventory(new List<ObjectGuid>(seen[i].StackObjects)), false) == 1) c[kTarWould]++;
                    TakeOrig(sender, eventArgs);
                    return;
                }
                List<IInventoryItemStack> stacks = sec.InventoryItems;  // by index: no enumerator in a frame that can be saved asleep
                for (int i = 0; i < stacks.Count; i++)
                {
                    IInventoryItemStack st = stacks[i];
                    List<ObjectGuid> guids = new List<ObjectGuid>(st.StackObjects);
                    if (TarPlan(sim.CanAddNewStackToInventory(new List<ObjectGuid>(guids)), true) == 2) { c[kTarFixed]++; continue; }
                    if (!sec.TryRemoveStackFromInventory(st)) continue;
                    if (sim.TryAddNewStackToInventory(new List<ObjectGuid>(guids))) continue;
                    if (sec.TryAddNewStackToInventory(new List<ObjectGuid>(guids))) c[kTarBack]++;
                    else c[kTarErrors]++;
                }
            }
            public void TakeOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { }  // the original
        }
    }
}
