using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // inventorybuffsweep / inventorybuffsweephh (kInventoryBuffSweep / kInventoryBuffSweepHh, both ON since v0.3.5; docs/793).
    // Forced repro invbuff1211 passed in game on a household Sim (docs/793 §6).
    // [verified, decompiled] EA adds some buffs PAUSED while an item sits in a Sim's inventory and lets them time out only
    // from that item's remove handler: Tiberium.OnAddToIventory -> AddElementPaused(TiberiumNausea) (DelayTimer 480: a
    // pending delayed add, paused), OnRemoveFromInventory -> RemoveElement (pending) or UnpauseBuff (live). Same shape in
    // Inventory.UpdateBuffCounters (FlameFruit CozyFire / DryingUp, TrashPile and spoiled-food Disgusted, ref-counted per
    // object id with inventory: true) and the store GoldenEgg (Eggstatic) and PvZSun (Here Comes the Sun). A remove that
    // skips the handler (Inventory.RemoveDeadItems drops dead entries with no event; a removal while the owner is not a
    // Sim; travel) leaves the buff paused for good, and the paused flag is saved. Nothing in EA re-checks it.
    // Same shape with a RUNNING buff: the store LuckyCoin (WishingWell) adds Seeing Aces with a plain AddElement on the add
    // event and only its remove event takes it off (tools/static/inventory-held-state-add / -undo .astgrep.yml, docs/793 §2b).
    // Fix: no swap. Installed only when inventorybuffsweep is on at load: one NeverPersisted alarm, first one sim-minute
    // after the world load, then hourly. For each instantiated Sim and each row of kIbsRows, when the buff is held paused
    // (or pending) and NO item of the row's type is in any inventory the Sim carries (its own, one level of nested
    // inventories) or in its hands, the pass makes EA's own handler call for that row. A per-object source is released
    // only when its object is not there and no item of the type is there under another id. Never touches a buff of the
    // same guid from another origin; never anything while an item is there.
    // Scope: inventorybuffsweep = NPCs; inventorybuffsweephh = household and selected Sims too (acts only with the base).
    // Counters: [9400] unpaused (live buff or source unpaused) / [9401] dropped (pending add dropped or buff/source removed)
    // / [9402] kept (item still there) / [9403] out of scope (household, hh off) / [9404] errors / [9405] passes /
    // [9406] log lines / [9407] removed a running buff held by an item (Seeing Aces) (9408-9419 spare). Log "inventorybuffsweep: ..." (50 lines a session, no names).
    // Check: InvBuffSweepCheck (repro inventory-buff-sweep). Self-check: tools/selftest/invbuffsweep.
    public static partial class Fixes
    {
        const int kIbs = 9400;
        const ulong kIbsEggstatic = 11132721365296021576uL;    // ChickenCoopClassic.kGuidEggstatic
        const ulong kIbsHereComesSun = 11132721365296021548uL; // PvZSunFlower.kGuidHereComesSun
        const ulong kIbsSeeingAces = 11132721365296021518uL;   // WishingWell.LuckyCoin.kGuidSeeingAcesStore
        const float kIbsSunNearM = 15f;                         // a sunflower this close may hold the buff through its broadcaster

        sealed class IbsRow
        {
            public string Name; public ulong Buff; public Origin Origin; public bool AnyOrigin; public int Mode;
            public Predicate<IGameObject> Item;   // an item that holds the buff (EA's own add test, widened to "any")
            public bool NearSunflower;
            public IbsRow(string n, ulong b, Origin o, bool any, int m, Predicate<IGameObject> item) { Name = n; Buff = b; Origin = o; AnyOrigin = any; Mode = m; Item = item; }
        }

        // One table: every buff EA adds paused (or as an inventory source) from an inventory add path
        // (tools/static/inventory-paused-buff.astgrep.yml lists the 7 sites; all 7 are here), and every buff EA adds running
        // on an inventory add and takes off only on the remove (inventory-held-state-add.astgrep.yml: Seeing Aces).
        static readonly IbsRow[] kIbsRows = {
            new IbsRow("TiberiumNausea", (ulong)BuffNames.TiberiumNausea, Origin.FromTiberiumInInventory, false, InvBuffSweepCore.kModeLatch,
                delegate(IGameObject o) { Tiberium t = o as Tiberium; return t != null && t.CutName != null; }),
            new IbsRow("DryingUp", (ulong)BuffNames.DryingUp, Origin.FromFlameFruit, false, InvBuffSweepCore.kModeUnpause, delegate(IGameObject o) { return o is FlameFruit; }),
            new IbsRow("CozyFire", (ulong)BuffNames.CozyFire, Origin.FromFlameFruit, false, InvBuffSweepCore.kModeSrcRemove, delegate(IGameObject o) { return o is FlameFruit; }),
            new IbsRow("Disgusted/TrashPile", (ulong)BuffNames.Disgusted, Origin.FromTrashPile, false, InvBuffSweepCore.kModeSrcUnpause, delegate(IGameObject o) { return o is TrashPile; }),
            new IbsRow("Disgusted/food", (ulong)BuffNames.Disgusted, Origin.FromDisgustingFood, false, InvBuffSweepCore.kModeSrcUnpause,
                delegate(IGameObject o) { ISpoilable f = o as ISpoilable; return f != null && f.IsSpoiled; }),
            new IbsRow("Eggstatic", kIbsEggstatic, Origin.None, true, InvBuffSweepCore.kModeRemove, delegate(IGameObject o) { return o is ChickenCoopClassic.GoldenEgg; }),
            new IbsRow("HereComesTheSun", kIbsHereComesSun, Origin.None, true, InvBuffSweepCore.kModeRemove, delegate(IGameObject o) { return o is PvZSunFlower.PvZSun; }) { NearSunflower = true },
            new IbsRow("SeeingAces", kIbsSeeingAces, Origin.None, true, InvBuffSweepCore.kModeHeldRemove, delegate(IGameObject o) { return o is WishingWell.LuckyCoin; }),
        };

        static bool sIbsArmed;
        static AlarmHandle sIbsAlarm = AlarmHandle.kInvalidHandle;

        static void ApplyInvBuffSweep()
        {
            sIbsArmed = ShortcutOn("inventorybuffsweep");
            AppliedLog().Add(sIbsArmed ? "inventorybuffsweep: on at load, sweep alarm started at each world load" : "inventorybuffsweep: off at load, no alarm");
        }

        // every world load (Instantiator), after ApplyTuned
        public static void InvBuffSweepWorldLoad()
        {
            if (!sIbsArmed || AlarmManager.Global == null) return;
            if (sIbsAlarm != AlarmHandle.kInvalidHandle) AlarmManager.Global.RemoveAlarm(sIbsAlarm);
            sIbsAlarm = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, InvBuffSweepAlarm, 60f, TimeUnit.Minutes, "Ts3Fixes.InvBuffSweep", AlarmType.NeverPersisted, null);
        }

        // AlarmManager removes a repeating alarm whose callback throws: nothing may escape.
        static void InvBuffSweepAlarm()
        {
            try { InvBuffSweepPass(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kIbs + 4]++; }
        }

        static void InvBuffSweepPass()
        {
            if (!sIbsArmed || !ShortcutOn("inventorybuffsweep")) return;
            PatchCounters()[kIbs + 5]++;
            bool hh = ShortcutOn("inventorybuffsweephh");
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try { IbsSim(s, hh); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kIbs + 4]++; }
            }
        }

        // Every item the Sim carries: its inventory, one level of inventories inside those items, and its hands.
        static List<IGameObject> IbsCarried(Sim s)
        {
            List<IGameObject> res = new List<IGameObject>();
            if (s.Inventory != null)
                foreach (IGameObject o in s.Inventory.FindAll<IGameObject>(false))
                {
                    if (o == null) continue;
                    res.Add(o);
                    GameObject g = o as GameObject;
                    Inventory inner = g == null ? null : g.Inventory;
                    if (inner != null && inner != s.Inventory)
                        foreach (IGameObject x in inner.FindAll<IGameObject>(false)) if (x != null) res.Add(x);
                }
            GameObject r = s.GetObjectInRightHand(), l = s.GetObjectInLeftHand();
            if (r != null) res.Add(r);
            if (l != null && l != r) res.Add(l);
            return res;
        }

        static bool IbsPending(BuffManager bm, IbsRow row)
        {
            return bm.HasDelayedElement((BuffNames)row.Buff, row.AnyOrigin ? Origin.None : row.Origin);
        }

        static void IbsSim(Sim s, bool hh)
        {
            if (s == null || s.HasBeenDestroyed || s.BuffManager == null) return;
            BuffManager bm = s.BuffManager;
            int[] c = PatchCounters();
            List<IGameObject> carried = null;
            bool scoped = InvBuffSweepCore.Scope(IsPlayerSim(s), true, hh) == InvBuffSweepCore.kScopeGo;
            foreach (IbsRow row in kIbsRows)
            {
                BuffNames guid = (BuffNames)row.Buff;
                if (InvBuffSweepCore.PerSource(row.Mode))
                {
                    List<BuffManager.BuffSourceInfo> src = bm.GetBuffSourceList(guid);  // a copy (EA: GetSources)
                    if (src == null || src.Count == 0) continue;
                    bool any = false;
                    foreach (BuffManager.BuffSourceInfo i in src) if (i.InInventory && i.SourceOrigin == row.Origin) { any = true; break; }
                    if (!any) continue;
                    if (carried == null) carried = IbsCarried(s);
                    Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>(), srcIds = new Dictionary<ulong, bool>();
                    bool unaccounted = false;
                    foreach (BuffManager.BuffSourceInfo i in src) srcIds[i.Id] = true;
                    foreach (IGameObject o in carried)
                    {
                        if (!row.Item(o)) continue;
                        ulong id = o.ObjectId.Value;
                        ids[id] = true;
                        if (!srcIds.ContainsKey(id)) unaccounted = true;
                    }
                    foreach (BuffManager.BuffSourceInfo i in src)
                    {
                        int d = InvBuffSweepCore.DecideSource(row.Mode, i.InInventory, i.SourceOrigin == row.Origin, ids.ContainsKey(i.Id), unaccounted);
                        if (d == InvBuffSweepCore.kNone) continue;
                        if (d == InvBuffSweepCore.kKeep) { c[kIbs + 2]++; continue; }
                        if (!scoped) { c[kIbs + 3]++; continue; }
                        if (d == InvBuffSweepCore.kDrop) { bm.RemoveElement(guid, i.Id, true); c[kIbs + 1]++; }   // EA: UpdateBuffCounters, CozyFire, -1
                        else { bm.UnpauseBuff(guid, i.Id, true); c[kIbs]++; }                                    // EA: UpdateBuffCounters, -1
                        IbsLog((d == InvBuffSweepCore.kDrop ? "removed" : "unpaused") + " a " + row.Name + " inventory source whose item is gone");
                    }
                    continue;
                }
                BuffInstance live = bm.GetElement(guid);
                bool pending = live == null && IbsPending(bm, row);
                if (live == null && !pending) continue;
                if (live != null && !InvBuffSweepCore.HoldsLive(row.Mode, live.mTimeoutPaused)) continue;
                if (carried == null) carried = IbsCarried(s);
                bool present = false;
                foreach (IGameObject o in carried) if (row.Item(o)) { present = true; break; }
                bool near = false;
                if (row.NearSunflower && !present)
                {
                    PvZSunFlower[] fl = Sims3.Gameplay.Queries.GetObjects<PvZSunFlower>(s.Position, kIbsSunNearM);
                    near = fl != null && fl.Length > 0;
                }
                int dw = InvBuffSweepCore.Decide(row.Mode, live != null, live != null && (row.AnyOrigin || live.mBuffOrigin == row.Origin),
                    live != null && live.mTimeoutPaused, pending, present, near);
                if (dw == InvBuffSweepCore.kNone) continue;
                if (dw == InvBuffSweepCore.kKeep) { c[kIbs + 2]++; continue; }
                if (!scoped) { c[kIbs + 3]++; continue; }
                if (dw == InvBuffSweepCore.kUnpause) { bm.UnpauseBuff(guid); c[kIbs]++; }   // EA's handler: the tuned timeout runs
                else { bm.RemoveElement(guid); c[row.Mode == InvBuffSweepCore.kModeHeldRemove && live != null ? kIbs + 7 : kIbs + 1]++; } // EA's handler: pending add dropped / buff removed
                IbsLog((dw == InvBuffSweepCore.kUnpause ? "unpaused " : pending ? "dropped the pending add of " : "removed ") + row.Name + ": no item left in the Sim's inventories");
            }
        }

        static void IbsLog(string s) { int[] c = PatchCounters(); if (c[kIbs + 6] < 50) { c[kIbs + 6]++; DiagLine("inventorybuffsweep: " + s); } }
    }
}
