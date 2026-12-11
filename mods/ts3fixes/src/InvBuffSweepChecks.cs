using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // inventorybuffsweep harness check (docs/793 §6, repro inventory-buff-sweep). Production code: InvBuffSweep.cs.
    public static partial class Fixes
    {
        static Sim sIbsCheckSim;
        static Tiberium sIbsCheckKept;
        static string sIbsCheckArm = "none";

        // InvBuffSweepCheck (repro inventory-buff-sweep). Needs World Adventures (Tiberium).
        //   setup-live <arm>   a selectable household Sim (teen or older, no Tiberium, no TiberiumNausea) gets a cut Tiberium
        //                      through Inventory.TryToAdd (EA's add event: AddElementPaused, a pending 480-minute add); the
        //                      pending timer is cut to 0.01 min so EA's next UpdateBuffs makes it live and paused; then the
        //                      Tiberium leaves the inventory the way Inventory.RemoveDeadItems drops a dead entry (stack entry
        //                      removed, no remove event) and is destroyed.
        //   setup-pending      the same without the timer cut: the add stays pending.
        //   setup-keep         the same as setup-live but the Tiberium stays in the inventory (the source is there).
        //   sweep              one InvBuffSweepPass now (the hourly alarm's body; needs the package built with the switch on).
        //   result             the Sim's TiberiumNausea state and a verdict: STUCK (live, paused, no item: EA's bug),
        //                      RELEASED (live, timeout running), DROPPED (no live buff, no pending add), PENDING (add still
        //                      pending, no item), KEPT (paused, item there), ENDED (buff gone after it was released), WAITING.
        //   cleanup            the buff, the pending add and a kept Tiberium removed (EA's RemoveElement, Destroy).
        public static object InvBuffSweepCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "inventorybuffsweep " + (ShortcutOn("inventorybuffsweep") ? "on" : "off") + ", hh " + (ShortcutOn("inventorybuffsweephh") ? "on" : "off")
                + ", armed " + (sIbsArmed ? "yes" : "no") + "; unpaused " + c[kIbs] + ", dropped " + c[kIbs + 1] + ", kept " + c[kIbs + 2]
                + ", out of scope " + c[kIbs + 3] + ", errors " + c[kIbs + 4] + ", passes " + c[kIbs + 5];
            try
            {
                if (what == "sweep") { InvBuffSweepPass(); return "inventorybuffsweep check: swept; " + counters; }
                if (what == "result") return "inventorybuffsweep check (" + sIbsCheckArm + "): " + IbsCheckState() + "; " + counters;
                if (what == "cleanup") { IbsCheckCleanup(); return "inventorybuffsweep check: cleaned up; " + counters; }
                if (what != "setup-live" && what != "setup-pending" && what != "setup-keep") return "inventorybuffsweep <setup-live|setup-pending|setup-keep|sweep|result|cleanup>";
                IbsCheckCleanup();
                // A selectable Sim, as in the player's report: EA's Inventory.AddInternal destroys any object added through
                // TryToAdd to an NPC's inventory (testPurge, Owner is Sim { IsNPC }, IsNPC = !IsSelectable), so an NPC never
                // keeps a Tiberium that way (the 2026-12-11 run picked an NPC: the gem was destroyed, no buff, no case).
                // The repro flips inventorybuffsweephh with the base.
                Sim sim = null;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.Inventory == null || s.BuffManager == null || !s.SimDescription.TeenOrAbove) continue;
                    if (s.BuffManager.GetElement(BuffNames.TiberiumNausea) != null || s.BuffManager.HasDelayedElement(BuffNames.TiberiumNausea, Origin.None)) continue;
                    if (s.Inventory.FindAll<Tiberium>(false).Count > 0) continue;
                    sim = s; break;
                }
                if (sim == null) return "inventorybuffsweep check: no free selectable household Sim (N/A)";
                Tiberium t = Gem.MakeCutGem(RockGemMetal.Tiberium, "Tiberium", false) as Tiberium;
                if (t == null) return "inventorybuffsweep check: no Tiberium (World Adventures missing?) (N/A)";
                if (!sim.Inventory.TryToAdd(t)) { t.Destroy(); return "inventorybuffsweep check: TryToAdd refused (N/A)"; }
                bool inInv = !t.HasBeenDestroyed && sim.Inventory.Contains(t);  // EA's add event ran only if it is there
                if (!inInv) return "inventorybuffsweep check: setup " + what.Substring(6) + ", Tiberium not in the inventory after TryToAdd (purged or refused); " + counters;
                sIbsCheckSim = sim; sIbsCheckArm = what.Substring(6);
                bool pending = sim.BuffManager.HasDelayedElement(BuffNames.TiberiumNausea, Origin.FromTiberiumInInventory);
                if (what != "setup-pending")
                {
                    // EA's own UpdateBuffs makes the delayed add live (still paused) at its next tick
                    FieldInfo f = typeof(BuffManager).GetField("mDelayedBuffs", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                    System.Collections.IEnumerable list = f == null ? null : f.GetValue(sim.BuffManager) as System.Collections.IEnumerable;
                    if (list != null) foreach (object o in list) { BuffTimer bt = o as BuffTimer; if (bt != null && bt.Buff == BuffNames.TiberiumNausea) bt.TimeRemaining = 0.01f; }
                }
                if (what == "setup-keep") { sIbsCheckKept = t; return "inventorybuffsweep check: setup keep, pending add " + pending + ", Tiberium stays " + (!t.HasBeenDestroyed && sim.Inventory.Contains(t)) + "; " + counters; }
                bool gone = IbsCheckDropNoEvent(sim.Inventory, t);
                t.Destroy();
                return "inventorybuffsweep check: setup " + sIbsCheckArm + ", pending add " + pending + ", removed without the event " + gone + "; " + counters;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "inventorybuffsweep check: error " + e.GetType().Name + ": " + e.Message + "; " + counters; }
        }

        // Inventory.RemoveDeadItems' shape: the stack entry goes, no UpdateBuffCounters, no remove event.
        static bool IbsCheckDropNoEvent(Inventory inv, GameObject obj)
        {
            foreach (KeyValuePair<uint, InventoryStack> kv in inv.InventoryItems)
            {
                if (kv.Value == null || kv.Value.List == null) continue;
                foreach (InventoryItem item in kv.Value.List)
                {
                    if (item == null || item.Object != obj) continue;
                    if (kv.Value.RemoveItem(item) == InventoryEvent.kStackDeleted) inv.InventoryItems.Remove(kv.Key);
                    obj.RemoveFlags(GameObject.FlagField.InInventory);
                    if (obj.ItemComp != null) obj.ItemComp.InventoryParent = null;  // else Dispose's RemoveByForce fires the event
                    return true;
                }
            }
            return false;
        }

        static string IbsCheckState()
        {
            Sim s = sIbsCheckSim;
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return "no Sim set up (N/A)";
            BuffInstance b = s.BuffManager.GetElement(BuffNames.TiberiumNausea);
            bool pending = s.BuffManager.HasDelayedElement(BuffNames.TiberiumNausea, Origin.None);
            bool item = false;
            if (s.Inventory != null) foreach (Tiberium t in s.Inventory.FindAll<Tiberium>(false)) if (t != null && t.CutName != null) item = true;
            string verdict = b == null ? (pending ? (item ? "KEPT" : "PENDING") : (sIbsCheckArm == "pending" ? "DROPPED" : "ENDED"))
                : b.mTimeoutPaused ? (item ? "KEPT" : "STUCK") : "RELEASED";
            if (b == null && !pending && sIbsCheckArm == "keep") verdict = "WAITING";
            return "buff " + (b == null ? "none" : (b.mTimeoutPaused ? "paused" : "running") + " " + (int)b.mTimeoutCount + " min left")
                + ", pending add " + pending + ", cut Tiberium in inventory " + item + "; verdict: " + verdict;
        }

        static void IbsCheckCleanup()
        {
            Sim s = sIbsCheckSim;
            if (s != null && !s.HasBeenDestroyed && s.BuffManager != null)
            {
                if (sIbsCheckKept != null && !sIbsCheckKept.HasBeenDestroyed)
                {
                    if (s.Inventory != null) s.Inventory.TryToRemove(sIbsCheckKept);  // EA's remove event
                    sIbsCheckKept.Destroy();
                }
                s.BuffManager.RemoveElement(BuffNames.TiberiumNausea);  // a pending add first (EA's RemoveElement)
                s.BuffManager.RemoveElement(BuffNames.TiberiumNausea);  // then a live one
            }
            sIbsCheckSim = null; sIbsCheckKept = null; sIbsCheckArm = "none";
        }
    }
}
