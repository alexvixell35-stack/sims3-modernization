using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedownedhold, part 2 (docs/2016): household things EA's owner lot does not show. EA writes the park itself as owner of a thing
    // made there, of a thing put down by a household without a home, and of a thing put into a container of the park (Inventory.SetLotOwner
    // copies the container's owner). So we remember them by object id, in memory:
    //   taken   everything that leaves the inventory of a household Sim (or a shared household inventory), wherever it goes next
    //   made    everything on a foreign lot when a household Sim leaves it that was not there when the first one came, spawner finds left out
    // After a save that returned true the ids of those standing on foreign lots go to this save's sidecar (ts3native played store), never
    // into the .sims3. The list carries a mark of the saved .nhd (its bytes). A load of any other file has no whole record: then a thing a Sim can carry that stands on
    // the lot it belongs to, not made by a spawner and not a book in a bookshelf, holds its lot too.
    public static partial class Fixes
    {
        static readonly Dictionary<ulong, ulong> sHmMine = new Dictionary<ulong, ulong>();   // object id: the household out of whose inventory it came, 0 = active household unknown then
        static readonly Dictionary<ulong, bool> sHmMade = new Dictionary<ulong, bool>();    // object id: new on a lot a household Sim was on
        static readonly Dictionary<ulong, bool> sHmAsked = new Dictionary<ulong, bool>();   // object id: the sidecar's answer
        static readonly Dictionary<ulong, Dictionary<ulong, bool>> sHmBase = new Dictionary<ulong, Dictionary<ulong, bool>>();   // visited lot: the ids there when the first household Sim came
        static bool sHmLoaded, sHmLooked, sHmStored, sHmWhole;
        static long sHmGen;   // changes with every new household thing: an owner answer taken before it is asked again

        static void HmRecord(ulong id)
        {
            Household ah = Household.ActiveHousehold;
            ulong was;
            ulong by = ah == null ? 0 : ah.HouseholdId;
            if (id == 0 || (sHmMine.TryGetValue(id, out was) && was == by)) return;
            sHmMine[id] = by; sHmGen++;
        }

        static void HmWorldQuit()
        {
            Sim.OnLotChangedEvent -= HmLotChanged;
            sHmMine.Clear(); sHmMade.Clear(); sCoTold.Clear(); sHmAsked.Clear(); sHmBase.Clear(); sHmLoaded = sHmLooked = sHmStored = sHmWhole = false; sHmGen++;
        }

        // EA writes a static field into the save only when it carries PersistableStatic, and Sim keeps our handler in such a field. Marked, or
        // not found: the handler could get into a save, so it is never attached, and without it the record is never whole.
        static bool HmHandlerStaysOut()
        {
            try
            {
                FieldInfo f = typeof(Sim).GetField("sOnLotChangedDelegates", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return f != null && f.GetCustomAttributes(typeof(PersistableStaticAttribute), true).Length == 0;
            }
            catch (Exception) { return false; }
        }

        // The household's Sims that stand on foreign lots at the load: their first look. Only with the household known, at the load mark or at
        // the world start (WbCompleteHook). Never later: things they put down since would count as already there.
        static void HmFirstLook()
        {
            if (!sHmLoaded || sHmLooked || Household.ActiveHousehold == null) return;
            sHmLooked = true;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && UdPlayer(s)) HmArrive(s.LotCurrent);
        }

        // at the load mark or the first use, whichever comes first
        static void HmLoad()
        {
            if (sHmLoaded) return;
            sHmLoaded = true;
            Sim.OnLotChangedEvent -= HmLotChanged;
            bool follow = HmHandlerStaysOut();
            if (follow) Sim.OnLotChangedEvent += HmLotChanged;
            string key = PlayedSaveKey();
            if (key.StartsWith("unsaved_")) sHmWhole = follow;   // a new game: nothing was put down before this session
            else if (DiagLine("played: open " + key + " " + GameUtils.GetCurrentWorld()) && DiagSend(6, 0)
                && DiagLine("played: ownhas 1") && !DiagSend(6, 0))   // an older ts3native leaves the answer of "open"
            {
                sHmStored = DiagLine("played: ownany") && DiagSend(6, 0);
                sHmWhole = DiagLine("played: ownsame") && DiagSend(6, 0) && follow;
            }
            if (!sCbWorldStarted) HmFirstLook();
            DiagLine("ownedhold: record whole=" + (sHmWhole ? 1 : 0) + " stored=" + (sHmStored ? 1 : 0) + " visited=" + sHmBase.Count + " handler=" + (follow ? "attached" : "REFUSED, its field may be saved"));
        }

        static bool HmRecorded(ulong id)
        {
            if (sRvQuiet && !sHmLoaded) return true;   // docs/12387: the counter loads no record; unknown = household
            HmLoad();
            ulong by;
            if (!CoOn() && sHmMade.ContainsKey(id)) return true;
            if (sHmMine.TryGetValue(id, out by)) return !CoOn() || CloudedLeftoversCore.Ours(by, Household.ActiveHousehold == null ? 0 : Household.ActiveHousehold.HouseholdId);
            if (!sHmStored) return false;
            bool r;
            if (!sHmAsked.TryGetValue(id, out r)) sHmAsked[id] = r = DiagLine("played: ownhas " + id) && DiagSend(6, 0);
            return r;
        }

        static bool HmForeign(Lot lot) { return lot != null && !lot.IsWorldLot && (lot.Household == null || lot.Household != Household.ActiveHousehold); }

        // every object of the lot and, in depth, what their inventories hold
        static List<GameObject> HmThings(Lot lot)
        {
            List<GameObject> r = new List<GameObject>();
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (g != null && !(g is Sim) && !(g is SocialJig)) r.Add(g);
            for (int i = 0; i < r.Count && i < 20000; i++) HmContents(r[i], r);
            return r;
        }
        static void HmContents(GameObject g, List<GameObject> to)
        {
            if (g.Inventory == null) return;
            foreach (InventoryStack s in g.Inventory.InventoryItems.Values)
                if (s != null && s.List != null) foreach (InventoryItem it in s.List) { GameObject o = it == null ? null : it.Object as GameObject; if (o != null) to.Add(o); }
        }

        static readonly FieldInfo sHmSpawned = typeof(ObjectSpawner).GetField("mObjectSet", BindingFlags.Instance | BindingFlags.NonPublic);
        static Dictionary<ulong, bool> HmSpawned(Lot lot)
        {
            Dictionary<ulong, bool> r = new Dictionary<ulong, bool>();
            foreach (ObjectSpawner s in lot.GetObjects<ObjectSpawner>())
                if (s != null) foreach (ulong id in CbSpawnSetIds(sHmSpawned.GetValue(s) as System.Collections.ICollection).Keys) r[id] = true;
            return r;
        }

        static void HmLotChanged(Sim s, Lot from, Lot to)
        {
            try
            {
                if (!UdPlayer(s)) return;
                if (HmForeign(to) && !HmPlayerOn(to, s)) HmArrive(to);   // one is there already without a first look: too late for one
                if (from == to || !HmForeign(from)) return;
                HmSettle(from);
                if (!HmPlayerOn(from, s)) sHmBase.Remove(from.LotId);
            }
            catch (Exception x) { sHmWhole = false; sHmGen++; DiagLine("ownedhold: visit threw " + x.GetType().Name + ", the record no longer counts as whole"); }
        }

        static bool HmPlayerOn(Lot lot, Sim except)
        {
            foreach (Sim o in lot.GetObjects<Sim>()) if (o != null && o != except && UdPlayer(o)) return true;
            return false;
        }

        static void HmArrive(Lot lot)
        {
            if (!HmForeign(lot) || sHmBase.ContainsKey(lot.LotId) || HpClouded(lot.LotId)) return;   // a lot still out: HmPagedIn
            Dictionary<ulong, bool> ids = new Dictionary<ulong, bool>();
            foreach (GameObject g in HmThings(lot)) ids[g.ObjectId.Value] = true;
            sHmBase[lot.LotId] = ids;
        }

        static void HmPagedIn(ulong id)
        {
            try
            {
                Lot lot = LotManager.GetLot(id);
                if (lot == null) return;
                if (HmPlayerOn(lot, null)) HmArrive(lot);
            }
            catch (Exception) { sHmWhole = false; sHmGen++; }
        }

        // records what came to the lot since the first household Sim did; without a first look: whatever a Sim can have put there
        static void HmSettle(Lot lot)
        {
            Dictionary<ulong, bool> was, spawned = null;
            bool seen = sHmBase.TryGetValue(lot.LotId, out was);
            foreach (GameObject g in HmThings(lot))
            {
                ulong id = g.ObjectId.Value;
                if (sHmMine.ContainsKey(id) || sHmMade.ContainsKey(id)) continue;
                Lot o = g.GetOwnerLot();
                if (o != null && o != lot) continue;   // EA names the owner: OwnedHold answers
                if (spawned == null) spawned = HmSpawned(lot);
                if (CloudedCore.MadeHere(seen, seen && was.ContainsKey(id), g.ItemComp != null, spawned.ContainsKey(id))) { sHmMade[id] = true; sHmGen++; }
            }
        }

        // ModGuard.cs RemHook, after EA took the item out: from a household Sim, or from a household's shared inventory
        static void HmTaken(IGameObject owner, IGameObject item)
        {
            Sim s = owner as Sim;
            Household ah = Household.ActiveHousehold;
            if (item == null) return;
            if (!CoOn() || ah == null)   // any household's takes count; active unknown counts as ours
            {
                if (s != null ? UdPlayer(s) : owner is IHouseholdInventory) HmRecord(item.ObjectId.Value);
                return;
            }
            if (s != null ? UdPlayer(s) && s.Household == ah : HmOurShared(ah, owner)) HmRecord(item.ObjectId.Value);
        }

        // the active household's own shared inventories: an NPC family's fridge is not ours
        static bool HmOurShared(Household ah, IGameObject owner)
        {
            return (ah.SharedFamilyInventory != null && ah.SharedFamilyInventory.Inventory != null && ah.SharedFamilyInventory.Inventory.Owner == owner)
                || (ah.SharedFridgeInventory != null && ah.SharedFridgeInventory.Inventory != null && ah.SharedFridgeInventory.Inventory.Owner == owner);
        }

        // no whole record: a thing of unknown origin. spawned is read at the first use and kept for the lot
        static bool HmUnknown(GameObject g, Lot lot, ref Dictionary<ulong, bool> spawned)
        {
            HmLoad();
            if (sHmWhole || g.ItemComp == null) return false;
            Inventory inv = g.ItemComp.InventoryParent;
            bool shelf = inv != null && inv.Owner is Bookshelf;
            if (spawned == null) spawned = HmSpawned(lot);
            return CloudedCore.UnknownOrigin(sHmWhole, true, shelf, spawned.ContainsKey(g.ObjectId.Value));
        }

        // CbSaveHook.SaveGameHook (CloudedBorn.cs), right after a write that worked. ts3native adds the mark of the file that save wrote
        static void HmSave()
        {
            HmLoad();
            int n = 0, lots = 0;
            DiagLine("played: ownbegin");   // drops what a save that threw midway had sent
            foreach (Lot lot in LotManager.AllLots)
            {
                if (!HmForeign(lot) || HpClouded(lot.LotId)) continue;   // a lot that is out holds none
                if (sHmBase.ContainsKey(lot.LotId) || HmPlayerOn(lot, null)) HmSettle(lot);   // also a visit without a first look
                int was = n;
                Dictionary<ulong, bool> spawned = null;
                foreach (GameObject g in HmThings(lot))
                    // every taken id, also another household's: the player may switch back
                    if (sHmMine.ContainsKey(g.ObjectId.Value) || HmRecorded(g.ObjectId.Value)
                        || (!CoOn() && (g.GetOwnerLot() ?? lot) == lot && HmUnknown(g, lot, ref spawned))) { n++; DiagLine("played: ownput " + g.ObjectId.Value); }
                if (n > was) lots++;
            }
            DiagLine("played: ownend");
            DiagLine("ownedhold: saved things=" + n + " lots=" + lots + " whole=" + (sHmWhole ? 1 : 0));
        }
    }
}
