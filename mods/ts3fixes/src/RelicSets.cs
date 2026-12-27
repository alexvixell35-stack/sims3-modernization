using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // relicsets (kRelicSets, docs/2085). Seven EA bugs of the relic collections, all [verified, decompiled].
    //
    // 1. A whole set in one room gives the Wondrous Collection moodlet through a broadcaster on one of its pieces. Only the hand tool
    //    (OnHandToolPickup) ends it. A piece that a Sim picks up, or that is stolen, sold or destroyed, leaves the moodlet running
    //    with an incomplete set, and StartBroadcasterIfNecessary returns before it stops an old one. Now a piece that goes into an
    //    inventory or is destroyed, and a placed piece that completes nothing, checks the sets of its kind and ends the unfinished ones.
    // 2. A relic without its data (made without init parameters, or not yet read while a lot is placed) has type 0 = canopic jars and
    //    guid 0, and counts as one more kind of jar: four jars and it "complete" the set. Guid 0 no longer counts, neither for the
    //    moodlet nor in the journal (RegisterCollectableFound: a blank entry, "collection completed" too early, 6 of 5 later).
    // 3. StartBroadcasterIfNecessary reads LotCurrent without a check; in ImportContent an exception makes the caller destroy the relic.
    // 4. The Historical Hoarder reward (relics found are worth more) is applied where TreasureComponent knows the Sim. The relics that
    //    lie in tombs come from TreasureSpawnPoint, which passes no Sim, so they never got it. Now they get it when they are collected.
    // 5. The treasure rows GenericDigSite, RelicTombLoot* and GoldFigurinesCollection name no culture: the current world's is used, and
    //    a home world has none. The relic is null, the digging Sim gets nothing, and for a Historical Hoarder the pick throws (it
    //    raises the value of the null). In a world without a culture the relic is now Egyptian, Chinese or French, by the day, so that
    //    the calls of one pick agree. A magic gnome keeps EA's home world version.
    // 6. The moodlet's broadcaster starts only when a piece is placed by hand (or a house is). A set whose broadcaster was lost (lot
    //    clean-up disposes it; a placement that threw on a dead entry never made the new one, docs/2083) stands there without the
    //    moodlet for good. Now a world load starts it for every room with a whole set and no live broadcaster.
    // 7. A piece counts as found only when it goes into a Sim's inventory. One that went straight into the family inventory or a
    //    chest at home is owned and never counted ("7 / 9 discovered" on a stack of nine). Now it counts there, for the whole
    //    household as EA does it, and a world load counts the ones that lie there already.
    public static partial class Fixes
    {
        static readonly int kSwRelicSets = SwSlot("relicsets");

        static void ApplyRelicSets()
        {
            Patch(typeof(CollectableRelic), "StartBroadcasterIfNecessary", Type.EmptyTypes, typeof(RlsHook), "StartHook", "StartOrig");
            Patch(typeof(CollectableRelic), "Dispose", Type.EmptyTypes, typeof(RlsHook), "DisposeHook", "DisposeOrig");
            Patch(typeof(RelicItemComponent), "OnAddToInventory", new Type[] { typeof(Inventory) }, typeof(RlsItemHook), "AddHook", "AddOrig");
            Patch(typeof(Relic), "OnTreasureCollected", new Type[] { typeof(Sim), typeof(bool) }, typeof(RlsRelicHook), "CollectHook", "CollectOrig");
            Patch(typeof(RelicStatTracking), "RegisterCollectableFound", new Type[] { typeof(ICollectableRelic), typeof(bool) }, typeof(RlsStatHook), "FoundHook", "FoundOrig");
            Patch(typeof(Relic), "GetCultureForCurrentWorld", Type.EmptyTypes, typeof(RlsCultureHook), "CultureHook", "CultureOrig");
            Patch(typeof(RelicFactory), "GetCultureForCurrentWorld", Type.EmptyTypes, typeof(RlsFactoryHook), "WorldHook", "WorldOrig");
            World.OnWorldLoadFinishedEventHandler -= RlsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RlsWorldLoaded;
        }

        static void RlsWorldLoaded(object sender, EventArgs e)
        {
            try { if (SwOn(kSwRelicSets)) DiagLine("relicsets: " + RlsRooms(true) + ", pieces counted " + RlsCountOwned()); }
            catch (Exception x) { DiagLine("relicsets: at load: " + x); }
        }

        static int RlsCountOwned()
        {
            int n = 0;
            foreach (CollectableRelic r in Sims3.Gameplay.Queries.GetObjects<CollectableRelic>()) if (RlsCount(r, Inventory.ParentInventory(r))) n++;
            return n;
        }

        // While a lot or a traveller is read in, a piece has no guid yet: that is no find.
        static bool RlsCount(CollectableRelic r, Inventory inv)
        {
            if (inv == null || r.HasBeenAddedToInventory || (uint)r.RelicGuid == 0u || inv.Owner is Sim) return false;
            SharedFamilyInventory family = inv.Owner as SharedFamilyInventory;
            Household h = family != null ? family.OwnerHousehold : inv.Owner.LotCurrent == null ? null : inv.Owner.LotCurrent.Household;
            if (h == null || h.Sims.Count == 0) return false;
            r.HasBeenAddedToInventory = true;
            h.Sims[0].SimDescription.RelicStats.RelicCollected(r);  // counts for every Sim of the household
            return true;
        }

        delegate void RlsStartFn();
        // Every room with a whole set: does its broadcaster live? restart: starts the missing ones.
        static string RlsRooms(bool restart)
        {
            HtgDropDead(sHtgRelics.GetValue(null) as IList);
            MethodInfo has = typeof(CollectableRelic).GetMethod("HasBroadcasterInRoom", kStaticAll), start = typeof(CollectableRelic).GetMethod("StartBroadcasterIfNecessary", kInstAll);
            List<string> seen = new List<string>();
            int whole = 0, live = 0;
            foreach (CollectableRelic r in Sims3.Gameplay.Queries.GetObjects<CollectableRelic>())
            {
                Lot lot = r.InInventory ? null : r.LotCurrent;
                if (lot == null || lot.IsWorldLot) continue;
                string room = lot.LotId + " " + r.RoomId;
                if (seen.Contains(room)) continue;
                seen.Add(room);
                if (!RlsAnyComplete(lot, r.RoomId)) continue;
                whole++;
                object[] at = new object[] { lot, r.RoomId };
                if ((bool)has.Invoke(null, at)) { live++; continue; }
                if (restart) ((RlsStartFn)Bind(typeof(RlsStartFn), r, start))();  // swapped: MethodInfo.Invoke would refuse the target
            }
            return "rooms with a whole set " + whole + ", moodlet running " + live + (restart ? ", started " + (whole - live) : "");
        }

        public class RlsHook
        {
            public void StartHook()
            {
                if (SwOn(kSwRelicSets))
                {
                    CollectableRelic r = (CollectableRelic)(object)this;
                    if (r.LotCurrent == null) return;
                    if (!RlsAnyComplete(r.LotCurrent, r.RoomId)) { RlsRecheck(r, null); return; }
                }
                StartOrig();
            }
            public void StartOrig() { }  // receives CollectableRelic.StartBroadcasterIfNecessary's original body

            public void DisposeHook()
            {
                DisposeOrig();
                if (SwOn(kSwRelicSets)) RlsRecheck((CollectableRelic)(object)this, this);
            }
            public void DisposeOrig() { }  // receives CollectableRelic.Dispose's original body
        }

        public class RlsItemHook
        {
            public void AddHook(Inventory inventory)
            {
                AddOrig(inventory);
                if (!SwOn(kSwRelicSets)) return;
                CollectableRelic r = ((RelicItemComponent)(object)this).Owner as CollectableRelic;
                if (r == null) return;
                RlsRecheck(r, r);
                RlsCount(r, inventory);
            }
            public void AddOrig(Inventory inventory) { }  // receives RelicItemComponent.OnAddToInventory's original body
        }

        public class RlsRelicHook
        {
            public void CollectHook(Sim s, bool playCollectionBehavior)
            {
                Relic r = (Relic)(object)this;
                if (SwOn(kSwRelicSets) && playCollectionBehavior && !r.HasBeenAddedToInventory && s != null && s.SimDescription.RelicStats.IsHistoricalHoarder)
                    r.ApplyHistoricalHoarderBonus();
                CollectOrig(s, playCollectionBehavior);
            }
            public void CollectOrig(Sim s, bool playCollectionBehavior) { }  // receives Relic.OnTreasureCollected's original body
        }

        public class RlsStatHook
        {
            public void FoundHook(ICollectableRelic r, bool bShowTNS)
            {
                if (SwOn(kSwRelicSets) && (uint)r.RelicGuid == 0u) return;
                FoundOrig(r, bShowTNS);
            }
            public void FoundOrig(ICollectableRelic r, bool bShowTNS) { }  // receives RelicStatTracking.RegisterCollectableFound's original body
        }

        public class RlsCultureHook
        {
            public static RelicCultureType CultureHook()
            {
                RelicCultureType c = CultureOrig();
                if (c != RelicCultureType.InvalidWorld || !SwOn(kSwRelicSets)) return c;
                int day = SimClock.ElapsedCalendarDays() % 3;
                return day == 0 ? RelicCultureType.Egypt : day == 1 ? RelicCultureType.China : RelicCultureType.France;
            }
            public static RelicCultureType CultureOrig() { return RelicCultureType.InvalidWorld; }  // receives Relic.GetCultureForCurrentWorld's original body
        }

        public class RlsFactoryHook  // TreasureComponent.PickMagicGnome is its only caller
        {
            public RelicCultureType WorldHook() { return SwOn(kSwRelicSets) ? RlsCultureHook.CultureOrig() : WorldOrig(); }
            public RelicCultureType WorldOrig() { return RelicCultureType.InvalidWorld; }  // receives RelicFactory.GetCultureForCurrentWorld's original body
        }

        // Does this room hold every piece of the set? gone: a piece that is on its way out.
        static bool RlsComplete(Lot lot, int room, CollectableRelicType type, object gone)
        {
            if (lot == null) return false;
            List<CollectableRelicGuid> seen = new List<CollectableRelicGuid>();
            foreach (CollectableRelic r in lot.GetObjectsInRoom<CollectableRelic>(room))
                if (!ReferenceEquals(r, gone) && r.CollectionType == type && !r.InInventory && (uint)r.RelicGuid != 0u && !seen.Contains(r.RelicGuid)) seen.Add(r.RelicGuid);
            return seen.Count == Relic.sCollectionToRelicDataMap[(uint)type].Relics.Count;
        }

        static bool RlsAnyComplete(Lot lot, int room)
        {
            List<CollectableRelicType> done = new List<CollectableRelicType>();
            foreach (CollectableRelic r in lot.GetObjectsInRoom<CollectableRelic>(room))
            {
                if (done.Contains(r.CollectionType)) continue;
                done.Add(r.CollectionType);
                if (RlsComplete(lot, room, r.CollectionType, null)) return true;
            }
            return false;
        }

        // Ends the moodlets of this relic's kind whose set is no longer whole.
        static void RlsRecheck(CollectableRelic relic, object gone)
        {
            IList list = sHtgRelics == null ? null : sHtgRelics.GetValue(null) as IList;
            if (list == null || list.Count == 0 || !GameStates.IsInWorld()) return;
            try
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    ReactionBroadcaster b = (ReactionBroadcaster)list[i];
                    CollectableRelic at = b.BroadcastingObject as CollectableRelic;
                    if (at != null && (at.CollectionType != relic.CollectionType || RlsComplete(at.LotCurrent, at.RoomId, at.CollectionType, gone))) continue;
                    list.RemoveAt(i);
                    if (at != null) b.Dispose();
                }
            }
            catch (Exception e) { ShortcutLog("relicsets: " + e.GetType().Name + ": " + e.Message); }
        }

        // Harness (reflect_call) after HandToolGuardCheck "place" (a set of jars around the selected Sim) and some seconds:
        //   blank   the last jar loses its guid, the first is placed: a set of four may not count
        //   start   the last jar has its guid again and is placed: the set counts
        //   take    the last jar goes into the selected Sim's inventory: the set no longer counts
        //   hoard   the selected Sim as a Historical Hoarder collects a relic that lies in a tomb: its value
        //   lose    the set's broadcaster is disposed as lot clean-up does it: its entry stays in the list, dead
        //   own     the last jar is a new find and goes into the family inventory, then the same for one that lies there at a load
        //   go      needs no jars: the selected Sim stands beside the first relic of a whole set (after a load)
        //   rooms   needs no jars: rooms with a whole set, and how many have a live broadcaster (after a load)
        //   dig     needs no jars: 60 finds of a generic dig site for the selected Sim as a Historical Hoarder
        static uint sRlsGuid;
        static string RlsDig(Sim a)
        {
            RelicStatTracking st = a.SimDescription.RelicStats;
            Array t = (Array)typeof(RelicStatTracking).GetField("mNumTrashRelicsFoundPerCulture", kInstAll).GetValue(st), was = (Array)t.Clone();
            int threw = 0, none = 0, relics = 0, other = 0;
            string first = "";
            try
            {
                for (int i = 0; i < t.Length; i++) t.SetValue(Convert.ChangeType(1000, t.GetType().GetElementType()), i);
                for (int i = 0; i < 60; i++)
                {
                    try
                    {
                        string name;
                        List<IGameObject> got = TreasureComponent.GetTreasureForAdventures(a, "GenericDigSite", 1, out name, false);
                        if (got == null || got.Count == 0) none++;
                        foreach (IGameObject o in got) { if (o is Relic) relics++; else other++; o.Destroy(); }
                    }
                    catch (Exception e) { threw++; if (first == "") first = " " + e.GetType().Name + " " + (e.StackTrace ?? "").Trim().Split('\n')[0].Trim(); }
                }
            }
            finally { Array.Copy(was, t, t.Length); }
            return "60 finds, threw " + threw + first + ", nothing " + none + ", relics " + relics + ", other " + other;
        }
        static void RlsForget(Sim s, CollectableRelic r, bool forget)
        {
            Dictionary<CollectableRelicGuid, CollectableRelicJournalData> found;
            Dictionary<CollectableRelicType, Dictionary<CollectableRelicGuid, CollectableRelicJournalData>> all = s.SimDescription.RelicStats.mRelicTypeToRelicGuidMap;
            if (!all.TryGetValue(r.CollectionType, out found)) all[r.CollectionType] = found = new Dictionary<CollectableRelicGuid, CollectableRelicJournalData>();
            if (forget) found.Remove(r.RelicGuid);
            else if (!found.ContainsKey(r.RelicGuid)) found[r.RelicGuid] = new CollectableRelicJournalData(r.RelicGuid);
        }
        public static string RelicSetsCheck(string what)
        {
            Sim a = Sim.ActiveActor;
            FieldInfo fG = typeof(CollectableRelic).GetField("mGuid", kInstAll);
            if (a != null && what == "dig") return "switch " + (SwOn(kSwRelicSets) ? "on" : "off") + ", dig: " + RlsDig(a);
            if (what == "rooms") return "switch " + (SwOn(kSwRelicSets) ? "on" : "off") + ", " + RlsRooms(false) + ", active Sim has it " + (a != null && a.BuffManager.HasElement(Sims3.Gameplay.ActorSystems.BuffNames.WonderousCollection));
            if (what == "go")
            {
                foreach (CollectableRelic r in Sims3.Gameplay.Queries.GetObjects<CollectableRelic>())
                {
                    if (a == null || r.InInventory || r.LotCurrent == null || r.LotCurrent.IsWorldLot || !RlsAnyComplete(r.LotCurrent, r.RoomId)) continue;
                    string was = a.LotCurrent == r.LotCurrent && a.RoomId == r.RoomId ? "in the room" : "in room " + a.RoomId + ", set in room " + r.RoomId;
                    a.InteractionQueue.CancelAllInteractions();
                    a.Autonomy.IncrementAutonomyDisabled();  // stays there until the next load
                    // between the pieces: beside one of them can be the other side of a wall
                    Vector3 mid = Vector3.Zero;
                    int pieces = 0;
                    foreach (CollectableRelic p in r.LotCurrent.GetObjectsInRoom<CollectableRelic>(r.RoomId)) if (!p.InInventory) { mid += p.Position; pieces++; }
                    a.SetPosition(mid * (1f / pieces));
                    return "active Sim was " + was + ", now beside the set";
                }
                return "ran: no whole set";
            }
            if (what == "lose")
            {
                int lost = 0;
                foreach (ReactionBroadcaster b in (IList)sHtgRelics.GetValue(null)) { b.Dispose(); lost++; }
                return "broadcasters disposed " + lost;
            }
            if (a == null || sHtgJars.Count == 0) return "ran: no active Sim or no jars, place first";
            CollectableRelic last = sHtgJars[sHtgJars.Count - 1], first = sHtgJars[0];
            string head = "switch " + (SwOn(kSwRelicSets) ? "on" : "off") + ", " + what + ": ", tail = "";
            if (what == "blank") { sRlsGuid = (uint)last.RelicGuid; fG.SetValue(last, (CollectableRelicGuid)0u); first.OnHandToolPlacement(); }
            else if (what == "start") { if (sRlsGuid != 0u) fG.SetValue(last, (CollectableRelicGuid)sRlsGuid); last.OnHandToolPlacement(); }
            else if (what == "take") tail = ", taken " + a.Inventory.TryToAdd(last);
            else if (what == "hoard")
            {
                RelicStatTracking st = a.SimDescription.RelicStats;
                FieldInfo fT = typeof(RelicStatTracking).GetField("mNumTrashRelicsFoundPerCulture", kInstAll);
                Array t = (Array)fT.GetValue(st), was = (Array)t.Clone();
                bool had = first.HasBeenAddedToInventory;
                int v = first.Value;
                try
                {
                    for (int i = 0; i < t.Length; i++) t.SetValue(Convert.ChangeType(1000, t.GetType().GetElementType()), i);
                    first.HasBeenAddedToInventory = false;
                    first.OnTreasureCollected(a, true);
                    return head + "hoarder " + st.IsHistoricalHoarder + ", value " + v + " to " + first.Value;
                }
                finally { Array.Copy(was, t, t.Length); first.HasBeenAddedToInventory = had; }
            }
            else if (what == "own")
            {
                RelicStatTracking st = a.SimDescription.RelicStats;
                Inventory family = a.Household.SharedFamilyInventory.Inventory;
                foreach (CollectableRelic r in sHtgJars) foreach (Sim s in a.Household.Sims) RlsForget(s, r, r == last);
                int was = st.GetNumFoundInCollection(last.CollectionType);
                last.HasBeenAddedToInventory = false;
                Inventory now = Inventory.ParentInventory(last);  // a second run finds it in the family inventory
                if (now != null) now.TryToRemove(last);
                bool there = family.TryToAdd(last);
                int added = st.GetNumFoundInCollection(last.CollectionType);
                RlsForget(a, last, true);
                last.HasBeenAddedToInventory = false;
                if (SwOn(kSwRelicSets)) RlsCountOwned();
                return head + "in the family inventory " + there + ", kinds found " + was + ", then " + added + ", at a load " + st.GetNumFoundInCollection(last.CollectionType);
            }
            else return "relicsets <blank|start|take|hoard|own|lose|go|rooms|dig>";
            int n = 0;
            IList list = sHtgRelics.GetValue(null) as IList;
            if (list != null) foreach (ReactionBroadcaster b in list) if (b.BroadcastingObject is CollectableRelic && sHtgJars.Contains((CollectableRelic)b.BroadcastingObject)) n++;
            int here = 0;
            foreach (CollectableRelic r in first.LotCurrent.GetObjectsInRoom<CollectableRelic>(first.RoomId)) if (sHtgJars.Contains(r) && (uint)r.RelicGuid != 0u) here++;
            return head + "whole jars in room " + here + ", set counts " + (n > 0) + tail;
        }
    }
}
