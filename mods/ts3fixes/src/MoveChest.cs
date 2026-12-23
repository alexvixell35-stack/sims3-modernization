using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // docs/12366. Things that vanish when a household moves or merges. The hooks always go in; the switches are read per call. [verified, decompiled]
    // Counters are would (switch off, the loss happens) / fixed (switch on) / errors.
    //
    //   packchestshare [118501-118503] ON: a thing that moved into the packed chest is no longer on the list of the old one, which destroys all it lists
    //   mergecoins     [118504-118506] ON: ancient coins and the marks of a household that is wholly merged go to the household that takes the Sims
    //   starmapkeep    [118507-118509] ON: the reward "Map to the Stars" works after a move to a new town, from the library, on a trip and after a merge
    //   breedkeep      [118510-118512] ON: a bred pet keeps the name of its breed in a new town and in the library
    public static partial class Fixes
    {
        const int kMchChest = 118501, kMchCoins = 118504, kMchStar = 118507, kMchBreed = 118510;
        const BindingFlags kMchAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sMchItems = typeof(Inventory).GetField("mItems", kMchAll), sMchOpps = typeof(Household).GetField("mCompletedHouseholdOpportunities", kMchAll),
            sMchLoadList = typeof(Inventory).GetField("sInventoryList", kMchAll);
        static uint sMchBreedKey;
        static int sMchNamed;  // of the last load repair: things in the world that named the container (MchNamedOnly)

        static void ApplyMoveChest()
        {
            if (sMchItems == null || sMchOpps == null || sMchLoadList == null) AppliedLog().Add("movechest: a field was not found: Inventory.mItems " + (sMchItems != null) + ", Household.mCompletedHouseholdOpportunities " + (sMchOpps != null) + ", Inventory.sInventoryList " + (sMchLoadList != null));
            sMchBreedKey = ResourceUtils.HashString32("ts3fixes.Pet.BreedName");
            Patch(typeof(GameplayMovingModel), "PackFurniture", new Type[] { typeof(Lot), typeof(Household), typeof(Dictionary<ObjectGuid, ObjectGuid>).MakeByRefType() }, typeof(MchPackHook), "PackHook", "PackOrig");
            Patch(typeof(Household), "HandleLastSimsDeath", Type.EmptyTypes, typeof(MchHouseHook), "LastHook", "LastOrig");
            Patch(typeof(GameEntryMovingModel), "Apply", Type.EmptyTypes, typeof(MchTownHook), "ApplyHook", "MchOrig");
            Patch(typeof(Household), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(MchHouseHook), "ImportHook", "ImportOrig");
            Patch(typeof(Household), "MergeTravelData", new Type[] { typeof(Household) }, typeof(MchHouseHook), "TripHook", "TripOrig");
            // the reader first: data nobody reads is harmless, but it would be useless
            if (Patch(typeof(PetManager), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(MchPetHook), "ImportHook", "ImportOrig"))
                Patch(typeof(PetManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(MchPetHook), "ExportHook", "ExportOrig");
            Patch(typeof(LotManager), "CleanupObjectsNotOnLot", Type.EmptyTypes, typeof(MchLoadHook), "CleanupHook", "CleanupOrig");
            World.OnWorldLoadFinishedEventHandler -= MchLoaded;
            World.OnWorldLoadFinishedEventHandler += MchLoaded;
        }

        static bool MchCase(string sw, int slot)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[slot]++;
            return false;
        }

        static void MchError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- packchestshare
        // PackFurniture makes a new chest, but a thing marked IDoNotDuplicateOnClone (gem, metal, insect, fish, nectar, relic ...) comes along itself
        // (GameObject.Copy returns it). Inventory.AddInternal puts it on the new list and sets InventoryParent; the old list is never told. Inventory.Dispose of
        // the old chest then destroys all it lists, wherever it is by now.

        static bool MchLists(Inventory inv, GameObject o)
        {
            foreach (InventoryStack s in ((Dictionary<uint, InventoryStack>)sMchItems.GetValue(inv)).Values)
                if (s != null && s.List != null)
                    foreach (InventoryItem i in s.List) if (i != null && i.Object == o) return true;
            return false;
        }

        // The other inventory that certainly holds `o`: the thing names it, its owner is there and it lists the thing. Null = not certain, or `inv` itself.
        static Inventory MchHolder(Inventory inv, GameObject o)
        {
            if (o == null || o.HasBeenDestroyed || o.ItemComp == null) return null;
            Inventory p = o.ItemComp.InventoryParent;
            if (p == null || p == inv) return null;
            GameObject owner = p.Owner as GameObject;
            if (owner == null || owner.HasBeenDestroyed || owner.Inventory != p) return null;
            return MchLists(p, o) ? p : null;
        }

        // Who has the container (or what it lies in): 2 the played family, 1 another household, 0 nobody (an empty house).
        static int MchRank(Inventory inv)
        {
            GameObject g = null;
            for (int i = 0; i < 8 && inv != null; i++)
            {
                g = inv.Owner as GameObject;
                if (g == null || g.HasBeenDestroyed) return 0;
                inv = g.ItemComp == null ? null : g.ItemComp.InventoryParent;
            }
            if (g == null) return 0;
            Household h = g is Sim ? ((Sim)g).Household : g is SharedFamilyInventory ? ((SharedFamilyInventory)g).OwnerHousehold : g.LotCurrent == null ? null : g.LotCurrent.Household;
            return h == null ? 0 : h == Household.ActiveHousehold ? 2 : 1;
        }

        // EA's Inventory.RemoveInternal without the steps that act on the thing itself (flag, scene, InventoryParent, "taken out" event): it is somewhere
        // else and stays as it is there.
        static void MchDrop(Inventory inv, uint key, InventoryStack stack, InventoryItem i, GameObject o)
        {
            InventoryEvent ev = stack.RemoveItem(i);
            if (ev == InventoryEvent.kStackDeleted) ((Dictionary<uint, InventoryStack>)sMchItems.GetValue(inv)).Remove(key);
            if (inv.CommodityInteractionMap != null && o.ItemComp.InteractionsInventory != null)
                foreach (InteractionObjectPair p in o.ItemComp.InteractionsInventory) inv.CommodityInteractionMap.RemoveInteractionForObject(p);
            inv.UpdateBuffCounters(o.ItemComp.InventoryBuffs, o.ItemComp.Reaction, -1, o);  // only for the pocket of a Sim
            // A fish tank takes its picture of the fish away, open windows are redrawn. A treasure chest listens only while a Sim opens it, and then it
            // hands him the find (OnTreasureCollected): not for a thing that is somewhere else already.
            if (inv.EventCallback != null && !(inv.Owner is ITreasureChest)) inv.EventCallback(key, ev, o);
        }

        // At a load only: the thing stands in the world, yet it names `inv`, which lists it, as its container. EA's AddInternal sets the InInventory flag and takes
        // the thing out of the world, so no container of EA holds a thing like that. NRaas ErrorTrap and Overwatch (Inventories.CheckInventory) write
        // this name for a listed thing that names nobody. Not for the pocket of a Sim: what he uses may stand in the world.
        static bool MchNamedOnly(Inventory inv, GameObject o)
        {
            return o.ItemComp.InventoryParent == inv && o.InWorld && !o.InInventory && !(inv.Owner is Sim) && !(o.Parent is Sim) && o.Position != Vector3.OutOfWorld;
        }

        // Returns how many things on the list of `inv` are certainly somewhere else: in another container, or standing in the world (EA empties
        // InventoryParent only when a thing leaves a container). With `act` they leave this list. `load`: a load without this fix may have named the
        // container of an empty house as the holder (UpdateInventoryDataStructure); then the household's container keeps the thing.
        static int MchLetGo(Inventory inv, bool act, bool load)
        {
            Dictionary<uint, InventoryStack> stacks = (Dictionary<uint, InventoryStack>)sMchItems.GetValue(inv);
            if (stacks == null || stacks.Count == 0) return 0;
            int n = 0;
            foreach (KeyValuePair<uint, InventoryStack> kv in new List<KeyValuePair<uint, InventoryStack>>(stacks))
            {
                if (kv.Value == null || kv.Value.List == null) continue;
                foreach (InventoryItem i in new List<InventoryItem>(kv.Value.List))
                {
                    GameObject o = i == null ? null : i.Object as GameObject;
                    if (o == null || o.HasBeenDestroyed || o.ItemComp == null) continue;
                    Inventory holder = MchHolder(inv, o);
                    bool named = load && holder == null && MchNamedOnly(inv, o);
                    if (holder == null && !named && (o.ItemComp.InventoryParent != null || o.InInventory || !o.InWorld)) continue;
                    n++;
                    if (named) sMchNamed++;
                    if (!act) continue;
                    if (named) o.ItemComp.InventoryParent = null;
                    if (holder != null && load && MchRank(inv) > MchRank(holder)) MchTakeOver(inv, holder, o);
                    else MchDrop(inv, kv.Key, kv.Value, i, o);
                }
            }
            return n;
        }

        // Both list the thing: `inv` becomes its container, `holder` lets go.
        static void MchTakeOver(Inventory inv, Inventory holder, GameObject o)
        {
            o.ItemComp.InventoryParent = inv;
            foreach (KeyValuePair<uint, InventoryStack> kv in new List<KeyValuePair<uint, InventoryStack>>((Dictionary<uint, InventoryStack>)sMchItems.GetValue(holder)))
                if (kv.Value != null && kv.Value.List != null)
                    foreach (InventoryItem i in new List<InventoryItem>(kv.Value.List))
                        if (i != null && i.Object == o) MchDrop(holder, kv.Key, kv.Value, i, o);
        }

        static void MchPacked(Dictionary<ObjectGuid, ObjectGuid> map)
        {
            if (map == null || sMchItems == null) return;
            bool on = ShortcutOn("packchestshare");
            foreach (KeyValuePair<ObjectGuid, ObjectGuid> kv in map)
            {
                if (kv.Key == kv.Value) continue;  // the thing itself came along
                GameObject old = GameObject.GetObject<GameObject>(kv.Key);
                if (old == null || old.HasBeenDestroyed || old.Inventory == null) continue;
                PatchCounters()[on ? kMchChest + 1 : kMchChest] += MchLetGo(old.Inventory, on, false);
            }
        }

        // Saves from before: once per load, right before EA's LotManager.CleanupObjectsNotOnLot, one of the PostWorldInitializers (every container is
        // loaded, the tuning file is read). Two later steps of EA put a gem on a table back into the old chest: this one takes everything that names a container out
        // of the world and flags it as lying in one (with ErrorTrap the gem names the old chest by now, MchNamedOnly); after it nothing tells the gem from
        // one that was left in the chest. Inventory.UpdateInventoryDataStructure then puts each listed thing that names another container, or none, into
        // the list it reads; of two chests the one read last becomes the holder.
        static void MchRepair()
        {
            try
            {
                if (sMchItems == null) return;
                bool on = ShortcutOn("packchestshare");
                int n = 0, boxes = 0;
                sMchNamed = 0;
                List<Inventory> all = sMchLoadList == null ? null : (List<Inventory>)sMchLoadList.GetValue(null);  // EA's list of what was loaded
                if (all != null) all = new List<Inventory>(all);
                else
                {
                    all = new List<Inventory>();
                    foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (g != null && !g.HasBeenDestroyed && g.Inventory != null) all.Add(g.Inventory);
                }
                foreach (Inventory inv in all)
                {
                    GameObject g = inv == null ? null : inv.Owner as GameObject;
                    if (g == null || g.HasBeenDestroyed || g.Inventory != inv) continue;
                    int k = MchLetGo(inv, on, true);
                    if (k == 0) continue;
                    n += k; boxes++;
                }
                if (n == 0) return;
                PatchCounters()[on ? kMchChest + 1 : kMchChest] += n;
                DiagLine("packchestshare load: " + n + " things on the lists of " + boxes + " containers are somewhere else (" + sMchNamed + " stood in the world and named the container)" + (on ? ", cleared" : ", switch off"));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { MchError("packchestshare", kMchChest, e); }
        }

        // No move of an earlier save goes on in this one.
        static void MchLoaded(object sender, EventArgs e) { sMchA = null; sMchB = null; sMchMovers = null; }

        public static class MchLoadHook
        {
            public static void CleanupHook() { MchRepair(); CleanupOrig(); }
            public static void CleanupOrig() { }
        }

        public static class MchPackHook
        {
            public static void PackHook(Lot oldLot, Household household, ref Dictionary<ObjectGuid, ObjectGuid> originalsToClones)
            {
                PackOrig(oldLot, household, ref originalsToClones);
                try { MchPacked(originalsToClones); }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("packchestshare", kMchChest, e); }
            }
            public static void PackOrig(Lot oldLot, Household household, ref Dictionary<ObjectGuid, ObjectGuid> originalsToClones) { }
        }

        // ---- mergecoins, and the merge part of starmapkeep

        static Household sMchA, sMchB;  // the two households of the Edit Town move that runs; null outside it
        static Dictionary<ISimDescription, bool> sMchMovers;  // who goes to sMchB

        // The receiving household is made during the move (an empty lot, the clipboard): the one a mover is in already.
        static Household MchNew(Household emptied, Dictionary<ISimDescription, bool> movers)
        {
            if (movers != null)
                foreach (ISimDescription d in movers.Keys)
                {
                    SimDescription s = d as SimDescription;
                    if (s != null && s.Household != null && s.Household != emptied) return s.Household;
                }
            return null;
        }

        // `emptied` is destroyed next. A death or a removal outside a move has no other household; a split leaves nobody empty and never comes here.
        static void MchLast(Household emptied)
        {
            Household other = emptied == null ? null : emptied == sMchA ? sMchB : emptied == sMchB ? sMchA : null;
            MvfCtx c = sMvfCtx;  // the live move (MoveFix.cs)
            if (other == null && c != null) other = MoveFixCore.OtherHousehold(emptied, c.Src, c.Pre, c.Recv);
            if (other == null && c != null && emptied == c.Src) other = c.TgtLot != null && c.TgtLot.Household != null ? c.TgtLot.Household : MchNew(emptied, c.TgtList);
            if (other == null && emptied == sMchA) other = MchNew(emptied, sMchMovers);
            if (other == null || other == emptied || emptied.IsSpecialHousehold || other.IsSpecialHousehold) return;
            try { MchCoins(emptied, other); }
            catch (ResetException) { throw; }
            catch (Exception e) { MchError("mergecoins", kMchCoins, e); }
            if (emptied.OwnedMapToTheStars && !other.OwnedMapToTheStars && MchCase("starmapkeep", kMchStar))
            {
                other.SetOwnedMapToTheStars();
                PatchCounters()[kMchStar + 1]++;
            }
        }

        static void MchCoins(Household from, Household to)
        {
            if (sMchOpps == null) return;
            Dictionary<ulong, bool> theirs = (Dictionary<ulong, bool>)sMchOpps.GetValue(from), ours = (Dictionary<ulong, bool>)sMchOpps.GetValue(to);
            bool keys = false;
            if (from.mKeystonePanelsUsed != null)
                foreach (WorldName w in from.mKeystonePanelsUsed.Keys) if (from.mKeystonePanelsUsed[w] != null && from.mKeystonePanelsUsed[w].Count > 0) keys = true;
            if (from.AncientCoinCount == 0 && (ulong)from.UniqueObjectsObtained == 0 && !keys && (theirs == null || theirs.Count == 0)) return;
            if (!MchCase("mergecoins", kMchCoins)) return;
            int coins = from.AncientCoinCount;
            from.SetAncientCoinCount(0);  // never twice
            to.SetAncientCoinCount(to.AncientCoinCount + coins);  // EA's own step: upper limit, display; not FoundCoins, nobody found any
            to.UniqueObjectsObtained |= from.UniqueObjectsObtained;
            if (keys)
            {
                if (to.mKeystonePanelsUsed == null) to.mKeystonePanelsUsed = new PairedListDictionary<WorldName, List<string>>();
                foreach (WorldName w in from.mKeystonePanelsUsed.Keys)
                {
                    if (from.mKeystonePanelsUsed[w] == null) continue;
                    if (!to.mKeystonePanelsUsed.ContainsKey(w) || to.mKeystonePanelsUsed[w] == null) to.mKeystonePanelsUsed[w] = new List<string>();
                    foreach (string s in from.mKeystonePanelsUsed[w]) if (!to.mKeystonePanelsUsed[w].Contains(s)) to.mKeystonePanelsUsed[w].Add(s);
                }
            }
            if (theirs != null)
            {
                if (ours == null) sMchOpps.SetValue(to, ours = new Dictionary<ulong, bool>());
                foreach (KeyValuePair<ulong, bool> o in theirs) if (!ours.ContainsKey(o.Key)) ours.Add(o.Key, o.Value);
            }
            PatchCounters()[kMchCoins + 1]++;
        }

        // Edit Town. GameplayMovingModel has an Apply of its own; its context is MoveFix.cs's.
        public class MchTownHook : GameEntryMovingModel
        {
            public void ApplyHook()
            {
                sMchA = mSourceHousehold;
                sMchB = mTargetLot != null ? mTargetLot.Household : null;
                sMchMovers = mTargetSimList;
                try { MchOrig(); }
                finally { sMchA = null; sMchB = null; sMchMovers = null; }
            }
            public void MchOrig() { }
        }

        // ---- starmapkeep: only Household.mOwnedMapToTheStars is read by the map, and no export writes it. The reward itself is a trait of the buyer
        // (TraitManager.AddElement puts a reward into the list that SimDescription exports) and arrives with him.
        static void MchStar(Household h)
        {
            if (h.OwnedMapToTheStars || h.AllSimDescriptions == null) return;
            foreach (SimDescription d in h.AllSimDescriptions)
            {
                if (d == null || d.TraitManager == null || !d.TraitManager.HasElement(TraitNames.MapToTheStars)) continue;
                if (!MchCase("starmapkeep", kMchStar)) return;
                h.SetOwnedMapToTheStars();
                PatchCounters()[kMchStar + 1]++;
                return;
            }
        }

        public class MchHouseHook
        {
            public void LastHook()
            {
                try { MchLast((Household)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("starmapkeep", kMchStar, e); }
                LastOrig();
            }
            public void LastOrig() { }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try { MchStar((Household)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("starmapkeep", kMchStar, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }

            // the way home from a trip: bought abroad
            public void TripHook(Household travelHouse)
            {
                TripOrig(travelHouse);
                try
                {
                    Household h = (Household)(object)this;
                    if (travelHouse != null && travelHouse.OwnedMapToTheStars && !h.OwnedMapToTheStars && MchCase("starmapkeep", kMchStar))
                    {
                        h.SetOwnedMapToTheStars();
                        PatchCounters()[kMchStar + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("starmapkeep", kMchStar, e); }
            }
            public void TripOrig(Household travelHouse) { }
        }

        // ---- breedkeep: one string under a key of ours. EA's reader looks keys up and never sees it.
        public class MchPetHook
        {
            public bool ExportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = ExportOrig(resKeyTable, objIdTable, writer);
                try
                {
                    string s = ((PetManager)(object)this).BreedName;
                    if (!string.IsNullOrEmpty(s) && MchCase("breedkeep", kMchBreed)) writer.WriteString(sMchBreedKey, s);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("breedkeep", kMchBreed, e); }
                return r;
            }
            public bool ExportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; }

            public bool ImportHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = ImportOrig(resKeyTable, objIdTable, reader);
                try
                {
                    string s;
                    if (ShortcutOn("breedkeep") && reader.ReadString(sMchBreedKey, out s, "") && !string.IsNullOrEmpty(s))
                    {
                        ((PetManager)(object)this).BreedName = s;
                        PatchCounters()[kMchBreed + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { MchError("breedkeep", kMchBreed, e); }
                return r;
            }
            public bool ImportOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; }
        }

        // ---- Ts3Fixes.Fixes.MoveChestCheck run: every hook is in and every field was found. result: one counter line per switch (also to ts3native.log).
        public static object MoveChestCheck(string what)
        {
            if (what == "repair") { MchRepair(); return MchLine("packchestshare", kMchChest); }
            if (what == "result") return MchLine("packchestshare", kMchChest) + "\n" + MchLine("mergecoins", kMchCoins) + "\n" + MchLine("starmapkeep", kMchStar) + "\n" + MchLine("breedkeep", kMchBreed);
            if (what != "run") return "movechest <run|result|repair>";
            int hooks = EpSwapCount(typeof(MchPackHook)) + EpSwapCount(typeof(MchHouseHook)) + EpSwapCount(typeof(MchTownHook)) + EpSwapCount(typeof(MchPetHook)) + EpSwapCount(typeof(MchLoadHook));
            bool ok = hooks == 8 && sMchItems != null && sMchOpps != null && sMchLoadList != null;
            return "movechest check: hooks " + hooks + " of 8; fields " + (sMchItems != null && sMchOpps != null && sMchLoadList != null) + "; verdict: " + (ok ? "OK" : "UNEXPECTED");
        }

        static string MchLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
