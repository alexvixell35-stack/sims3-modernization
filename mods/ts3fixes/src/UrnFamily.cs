using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.GameEntry;

namespace Ts3Fixes
{
    // Graves and the family tree after a move or a merge (docs/12384). Two switches, ON by default. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   urnfamilylink  [119061-119063] graves in the family inventory are put on EA's list of old and new ids before the family is linked
    //   mergeurnlink   [119064-119066] a merge makes the inventories before the family is linked, as EA's normal placing does
    //
    // Nothing is deleted. The id of a living Sim is never changed; a dead Sim gets a new id only when EA's own test says his is taken.
    public static partial class Fixes
    {
        const int kUflMove = 119061, kUflMerge = 119064;
        const BindingFlags kUflAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        delegate void UflFixup(Dictionary<ulong, SimDescription> ids);
        delegate void UflCreate(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap);
        static readonly Type sUflBin = typeof(ExportBinContents).Assembly.GetType("Sims3.Gameplay.BinCommon");  // internal class
        static readonly FieldInfo sUflData = typeof(Genealogy).GetField("mImportData", kUflAll);
        static readonly MethodInfo sUflFixup = typeof(Genealogy).GetMethod("PostHouseholdImportFixup", kUflAll);
        static readonly MethodInfo sUflCreate = sUflBin == null ? null : sUflBin.GetMethod("CreateSimInventories", kUflAll);

        static bool UflFound() { return sUflBin != null && sUflData != null && sUflFixup != null && sUflCreate != null && sUflSpouse != null && sUflPartner != null && sUflSibs != null && sUflClear != null; }

        static void ApplyUrnFamily()
        {
            if (!UflFound()) { AppliedLog().Add("urnfamilylink: not found: a member of BinCommon or Genealogy"); return; }
            Patch(sUflBin, "UpdateImportedUrnstones", new Type[] { typeof(Household), typeof(Lot) }, typeof(UflPlaceHook), "PlaceHook", "PlaceOrig");
            Patch(sUflBin, "MergeHouseholdFromExportBin", new Type[] { typeof(ExportBinContents), typeof(Lot), typeof(bool) }, typeof(UflMergeHook), "MergeHook", "MergeOrig");
            Patch(sUflBin, "MoveInventoryInto", new Type[] { typeof(Household), typeof(Household) }, typeof(UflChestHook), "ChestHook", "ChestOrig");
            Patch(sUflBin, "CreateSimInventories", new Type[] { typeof(List<SimDescription>), typeof(HouseholdContents), typeof(List<ulong>) }, typeof(UflPocketHook), "PocketHook", "PocketOrig");
            Patch(typeof(Household), "PostImport", Type.EmptyTypes, typeof(UflLinkHook), "LinkHook", "LinkOrig");
        }

        // ---- both ----------------------------------------------------------------------------------------------------------

        // The dead still carries the ids of his relatives as they were read from the file: nobody has linked him yet.
        static bool UflPending(SimDescription d) { return d != null && d.Genealogy != null && sUflData.GetValue(d.Genealogy) != null; }

        static int UflCount(List<Urnstone> l)
        {
            int n = 0;
            foreach (Urnstone u in l) if (u != null && !u.HasBeenDestroyed && UflPending(u.DeadSimsDescription)) n++;
            return n;
        }

        // Graves in an inventory and in the containers lying in it (a chest).
        static void UflCollect(Inventory inv, List<Urnstone> l)
        {
            if (inv == null) return;
            foreach (GameObject o in inv.FindAll<GameObject>(false))
            {
                Urnstone u = o as Urnstone;
                if (u != null) l.Add(u);
                else if (o != null && o.Inventory != null && o.Inventory != inv) l.AddRange(o.Inventory.FindAll<Urnstone>(false));
            }
        }

        // EA's rules in UpdateImportedUrnstones: a ghost's own grave gets the ghost; every other dead gets an id nobody else has, and
        // the old one is noted. The ghost is looked for in the whole household, because a family inventory has no carrier.
        static void UflIds(List<SimDescription> members, List<Urnstone> l)
        {
            foreach (Urnstone u in l)
            {
                SimDescription dead = u == null || u.HasBeenDestroyed ? null : u.DeadSimsDescription;
                if (dead == null || members.Contains(dead)) continue;
                SimDescription own = null;
                foreach (SimDescription m in members)
                    if (m != null && m.DeathStyle != SimDescription.DeathType.None && dead.SimDescriptionId != 0 && (dead.SimDescriptionId == m.OldSimDescriptionId || dead.SimDescriptionId == m.SimDescriptionId)) own = m;
                if (own != null) { u.DeadSimsDescription = own; continue; }
                ulong old = dead.SimDescriptionId;
                dead.MakeUniqueId();
                Household.AddOldIdToDescription(old, dead);
            }
        }

        // EA's own linking step for the dead on the list, with a list that also knows the members who kept their id: EA notes only
        // changed ids, so a dead Sim would lose exactly those children. EA's later call finds these dead done and leaves them alone.
        static void UflLink(List<SimDescription> members)
        {
            Dictionary<ulong, SimDescription> map = Household.sOldIdToNewSimDescriptionMap;
            if (map == null) return;
            Dictionary<ulong, SimDescription> all = new Dictionary<ulong, SimDescription>(map);
            foreach (SimDescription m in members) if (m != null && !all.ContainsKey(m.SimDescriptionId)) all.Add(m.SimDescriptionId, m);
            foreach (SimDescription d in new List<SimDescription>(map.Values))
            {
                if (members.Contains(d) || !UflPending(d)) continue;
                UflFixup f = (UflFixup)Bind(typeof(UflFixup), d.Genealogy, sUflFixup);
                f(all);
            }
            sUflDead = new List<SimDescription>();
            foreach (SimDescription d in map.Values) if (d != null && !members.Contains(d)) sUflDead.Add(d);
        }

        static List<SimDescription> sUflDead;  // the dead just linked; used once, right after EA has linked the living, then dropped
        static readonly FieldInfo sUflSpouse = typeof(Genealogy).GetField("mSpouse", kUflAll), sUflPartner = typeof(Genealogy).GetField("mPartnerType", kUflAll), sUflSibs = typeof(Genealogy).GetField("mSiblings", kUflAll);
        static readonly MethodInfo sUflClear = typeof(Genealogy).GetMethod("ClearDerivedData", kUflAll, null, Type.EmptyTypes, null);
        delegate void UflVoid();

        // The dead knows his relatives now, but a living one can have missed him: EA lets a living Sim who kept his id look for the OLD
        // id of the dead, which is gone or belongs to somebody else. What the dead has from the file goes to the living side too.
        static void UflMirror(Household h, List<SimDescription> dead)
        {
            foreach (SimDescription d in dead)
            {
                Genealogy g = d.Genealogy;
                if (g == null) continue;
                foreach (SimDescription m in h.AllSimDescriptions)
                {
                    Genealogy k = m == null ? null : m.Genealogy;
                    if (k == null || k == g || UflPending(m)) continue;
                    bool put = false;
                    if (UflHas(g.Children, k)) put = UflPut(k.Parents, g, d.OldSimDescriptionId, 2);
                    if (UflHas(g.Parents, k)) put |= UflPut(k.Children, g, d.OldSimDescriptionId, int.MaxValue);
                    if (UflHas(sUflSibs.GetValue(g) as List<Genealogy>, k)) put |= UflPut(sUflSibs.GetValue(k) as List<Genealogy>, g, d.OldSimDescriptionId, int.MaxValue);
                    object s = sUflSpouse.GetValue(k);
                    if (sUflSpouse.GetValue(g) == k && s != g && (s == null || UflIsOld((Genealogy)s, d.OldSimDescriptionId)))
                    {
                        sUflSpouse.SetValue(k, g);
                        sUflPartner.SetValue(k, sUflPartner.GetValue(g));
                        put = true;
                    }
                    if (put) ((UflVoid)Bind(typeof(UflVoid), k, sUflClear))();
                }
            }
        }

        static bool UflHas(List<Genealogy> l, Genealogy g) { return l != null && l.Contains(g); }
        static bool UflIsOld(Genealogy g, ulong old) { return g != null && old != 0 && g.IMiniSimDescription != null && g.IMiniSimDescription.SimDescriptionId == old; }

        // In the place of the one who only has the old id, else added while there is room.
        static bool UflPut(List<Genealogy> l, Genealogy g, ulong old, int room)
        {
            if (l == null || l.Contains(g)) return false;
            for (int i = 0; i < l.Count; i++) if (UflIsOld(l[i], old)) { l[i] = g; return true; }
            if (l.Count >= room) return false;
            l.Add(g);
            return true;
        }

        // ---- urnfamilylink ---------------------------------------------------------------------------------------------------

        static void UflPlaced(Household h)
        {
            if (h == null) return;
            List<Urnstone> l = new List<Urnstone>();
            if (h.SharedFamilyInventory != null) UflCollect(h.SharedFamilyInventory.Inventory, l);
            int n = UflCount(l);
            if (!ShortcutOn("urnfamilylink")) { PatchCounters()[kUflMove] += n; return; }
            List<SimDescription> members = new List<SimDescription>(h.AllSimDescriptions);
            UflIds(members, l);
            UflLink(members);
            PatchCounters()[kUflMove + 1] += n;
        }

        public class UflPlaceHook
        {
            public static void PlaceHook(Household household, Lot lot)
            {
                sUflDead = null;
                PlaceOrig(household, lot);
                try { UflPlaced(household); } catch (Exception) { PatchCounters()[kUflMove + 2]++; }
            }
            public static void PlaceOrig(Household household, Lot lot) { }
        }

        // ---- mergeurnlink ----------------------------------------------------------------------------------------------------

        // The running merge; set and cleared by the hook around EA's method, so nothing outlives it.
        static ExportBinContents sUflNow;
        static List<Urnstone> sUflChest;  // graves from the family inventory of the household that is merged in
        static int sUflStep;              // 0 = EA's order, 1 = we make the inventories now, 2 = they are made

        static void UflPockets(List<SimDescription> sims, List<Urnstone> l)
        {
            foreach (SimDescription s in sims)
            {
                Sim a = s == null ? null : s.CreatedSim;
                if (a != null && a.Inventory != null) l.AddRange(a.Inventory.FindAll<Urnstone>(false));
            }
        }

        // EA's order when a household is placed: inventories, graves, family. When something goes wrong before the end, EA's own call follows as usual.
        static void UflBefore(Household h)
        {
            try
            {
                List<SimDescription> sims = new List<SimDescription>(h.AllSimDescriptions);
                UflCreate make = (UflCreate)Bind(typeof(UflCreate), null, sUflCreate);
                sUflStep = 1;
                make(sims, sUflNow.HouseholdContents, sUflNow.IndexMap);
                sUflStep = 2;
                List<Urnstone> l = new List<Urnstone>();
                if (sUflChest != null) l.AddRange(sUflChest);
                UflPockets(sims, l);
                int n = UflCount(l);
                UflIds(sims, l);
                UflLink(sims);
                PatchCounters()[kUflMerge + 1] += n;
            }
            catch (ResetException) { throw; }
            catch (Exception)
            {
                if (sUflStep == 1) sUflStep = 0;
                PatchCounters()[kUflMerge + 2]++;
            }
        }

        public class UflMergeHook
        {
            public static PlaceResult MergeHook(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog)
            {
                sUflNow = exportBinItem; sUflChest = null; sUflStep = 0; sUflDead = null;
                try { return MergeOrig(exportBinItem, lot, showConfirmDialog); }
                finally { sUflNow = null; sUflChest = null; sUflStep = 0; sUflDead = null; }
            }
            public static PlaceResult MergeOrig(ExportBinContents exportBinItem, Lot lot, bool showConfirmDialog) { return PlaceResult.ContentFailure; }
        }

        public class UflChestHook
        {
            public static void ChestHook(Household source, Household target)
            {
                try
                {
                    if (sUflNow != null && source != null && source == sUflNow.Household && source.SharedFamilyInventory != null)
                    {
                        List<Urnstone> l = new List<Urnstone>();
                        UflCollect(source.SharedFamilyInventory.Inventory, l);
                        sUflChest = l;
                    }
                }
                catch (Exception) { PatchCounters()[kUflMerge + 2]++; }
                ChestOrig(source, target);
            }
            public static void ChestOrig(Household source, Household target) { }
        }

        public class UflLinkHook
        {
            public void LinkHook()
            {
                object self = this;
                Household h = self as Household;
                if (sUflNow != null && h != null && sUflStep == 0 && h == sUflNow.Household && ShortcutOn("mergeurnlink")) UflBefore(h);
                List<SimDescription> dead = sUflDead;
                sUflDead = null;
                LinkOrig();
                if (dead == null || h == null) return;
                try { UflMirror(h, dead); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[(sUflNow != null ? kUflMerge : kUflMove) + 2]++; }
            }
            public void LinkOrig() { }
        }

        public class UflPocketHook
        {
            public static void PocketHook(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap)
            {
                bool mine = sUflNow != null && contents != null && contents == sUflNow.HouseholdContents;
                if (mine && sUflStep == 2) return;  // made already, before the family was linked
                PocketOrig(sims, contents, indexMap);
                if (!mine || sUflStep != 0 || ShortcutOn("mergeurnlink")) return;
                try
                {
                    List<Urnstone> l = new List<Urnstone>();
                    if (sUflChest != null) l.AddRange(sUflChest);
                    UflPockets(sims, l);
                    PatchCounters()[kUflMerge] += UflCount(l);
                }
                catch (Exception) { PatchCounters()[kUflMerge + 2]++; }
            }
            public static void PocketOrig(List<SimDescription> sims, HouseholdContents contents, List<ulong> indexMap) { }
        }

        // ---- harness checks: "run" the hooks and EA's members, "result" the counters (also to ts3native.log) -------------------

        public static object UrnfamilylinkCheck(string what) { return UflCheck("urnfamilylink", what, kUflMove, UflFound() && EpSwapCount(typeof(UflPlaceHook)) == 1); }
        public static object MergeurnlinkCheck(string what)
        {
            return UflCheck("mergeurnlink", what, kUflMerge, UflFound() && EpSwapCount(typeof(UflMergeHook)) == 1 && EpSwapCount(typeof(UflChestHook)) == 1 && EpSwapCount(typeof(UflPocketHook)) == 1 && EpSwapCount(typeof(UflLinkHook)) == 1);
        }

        static object UflCheck(string sw, string what, int w, bool rows)
        {
            int[] c = PatchCounters();
            string on = "(switch " + (ShortcutOn(sw) ? "on" : "off") + ")", line = sw + " result " + on + ": would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1] + ", errors " + (w + 2) + "=" + c[w + 2];
            if (what != "result") return sw + " check " + on + ": rows " + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            DiagLine(line);
            return line;
        }
    }
}
