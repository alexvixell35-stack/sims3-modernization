using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System;
using GameObject = Sims3.Gameplay.Abstracts.GameObject;

namespace Ts3Agent
{
    // Forced repros for docs/12366. <switch>_force op run does the move, op read prints "<switch> force (switch off|on): ...; verdict:
    // BROKEN|FIXED|NOBUG", op undo clears up. "setup:" errors say nothing about the fix. movechest_save: op plant, op check, op drop, op after.
    public static partial class Handlers
    {
        static void RegisterForceMoveChest()
        {
            Dispatcher.Register("packchestshare_force", McfdbdChest);
            Dispatcher.Register("mergecoins_force", McfdbdCoins);
            Dispatcher.Register("starmapkeep_force", McfdbdStar);
            Dispatcher.Register("breedkeep_force", McfdbdBreed);
            Dispatcher.Register("movechest_save", McfdbdSave);
        }

        static readonly List<IGameObject> sMcfdbdMade = new List<IGameObject>();
        static readonly List<ulong> sMcfdbdSims = new List<ulong>();
        static GameObject sMcfdbdCase, sMcfdbdOld, sMcfdbdNew, sMcfdbdGem, sMcfdbdBook;
        static ulong sMcfdbdHost;
        static string sMcfdbdWhy;
        static int sMcfdbdHad, sMcfdbdSplit, sMcfdbdW, sMcfdbdF, sMcfdbdE;
        static bool sMcfdbdOn, sMcfdbdWorld;
        static string sMcfdbdTwice;
        const string kMcfdbdKey = "ts3agent keystone";
        const ulong kMcfdbdOpp = 0x7473336D6368UL;  // no goal of EA's

        static Dictionary<ulong, bool> McfdbdOpps(Household h) { return (Dictionary<ulong, bool>)typeof(Household).GetField("mCompletedHouseholdOpportunities", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(h); }
        static int McfdbdCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static void McfdbdStart(string sw, int slot) { sMcfdbdOn = ModOn(sw) == true; sMcfdbdW = McfdbdCount(slot); sMcfdbdF = McfdbdCount(slot + 1); sMcfdbdE = McfdbdCount(slot + 2); }

        static Dictionary<string, object> McfdbdEnd(string sw, int slot, string text, bool lost, bool kept, bool control)
        {
            int w = McfdbdCount(slot) - sMcfdbdW, f = McfdbdCount(slot + 1) - sMcfdbdF, e = McfdbdCount(slot + 2) - sMcfdbdE;
            string verdict = !control || e != 0 ? "NOBUG" : !sMcfdbdOn && lost && w > 0 && f == 0 ? "BROKEN" : sMcfdbdOn && kept && f > 0 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (sMcfdbdOn ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static Dictionary<string, object> McfdbdUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            foreach (IGameObject o in sMcfdbdMade) try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); } catch (Exception e) { sAsyncLog.Add("movechest undo: " + e.Message); }
            foreach (ulong id in sMcfdbdSims) try { SimDescription d = SimDescription.Find(id); if (d != null) d.Dispose(); } catch (Exception e) { sAsyncLog.Add("movechest undo: " + e.Message); }
            Household h = sMcfdbdHost == 0 ? null : Household.Find(sMcfdbdHost);
            if (h != null)
            {
                h.SetAncientCoinCount(sMcfdbdHad);
                McfdbdOpps(h).Remove(kMcfdbdOpp);
                foreach (WorldName w in new List<WorldName>(h.mKeystonePanelsUsed.Keys)) h.mKeystonePanelsUsed[w].Remove(kMcfdbdKey);
            }
            r["undone"] = sMcfdbdMade.Count + sMcfdbdSims.Count;
            sMcfdbdMade.Clear(); sMcfdbdSims.Clear(); sMcfdbdHost = 0; sMcfdbdCase = sMcfdbdOld = sMcfdbdNew = sMcfdbdGem = sMcfdbdBook = null;
            return r;
        }

        // ---- packchestshare: a display case on an empty lot, EA's own packing of that lot, then the old chest is destroyed

        static Lot McfdbdLot()
        {
            Lot best = null;
            foreach (Lot l in LotManager.AllLots)
                if (l.LotType == LotType.Residential && l.Household == null && !l.IsApartmentLot && (best == null || l.LotId < best.LotId) && l.GetObjects<GameObject>().Length < 60) best = l;
            if (best == null) throw new McpException("setup: no empty home lot");
            return best;
        }

        // Lot.CanObjBePackedOrSold, with the condition that refuses.
        static void McfdbdPackable(GameObject o, bool inside, string name)
        {
            if (Lot.CanObjBePackedOrSold(o, inside)) return;
            uint build, buy; ulong sub, sub2;
            string why = !inside && o.ItemComp != null && o.ItemComp.InventoryParent != null ? "it lies in a container"
                : !o.CanObjBePackedOrSold() ? "its own CanObjBePackedOrSold says no"
                : !o.GetBuildBuyCategoryFlags(out build, out buy, out sub, out sub2) ? "it is no product of the catalogue"
                : "build category 0x" + build.ToString("X") + ", buy category 0x" + buy.ToString("X") + ((buy & 0x40000000U) != 0 ? " (buydebug)" : "") + ", and its PackForMovingOverride says no";
            throw new McpException("setup: EA would not pack the " + name + ": " + why);
        }

        // First step: the case. EA's list of a lot's objects (Lot.GetObjects, which PackFurniture reads too) did not name the case in
        // the tick it was placed in (r22-mch1), so the packing is a step of its own, a little later.
        static object McfdbdPlace()
        {
            McfdbdUndo();
            Lot lot = McfdbdLot();
            // EA's own case for gems (Supernatural), two styles, by resource key. Not a treasure chest: that is a buydebug object, EA never packs it.
            GameObject c = null;
            foreach (ulong id in new ulong[] { 0x98D7BEUL, 0x98D8CBUL })
            {
                c = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(id, 0x319E4F1DU, 0x70000000U)) as GameObject;
                if (c is IMetalMineralPotionDisplayCase && c.Inventory != null) break;
                if (c != null) { c.Destroy(); c = null; }
            }
            if (c == null) throw new McpException("setup: no display case in this game (Supernatural)");
            sMcfdbdMade.Add(c);
            c.SetPosition(lot.GetCenterPosition()); c.AddToWorld();
            sMcfdbdCase = c;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "the display case is placed";
            return r;
        }

        static void McfdbdPack()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.SharedFamilyInventory == null) throw new McpException("setup: no family inventory");
            GameObject c = sMcfdbdCase;
            if (c == null || c.HasBeenDestroyed) throw new McpException("setup: no display case placed, op place comes first");
            Lot lot = c.LotCurrent;
            if (lot == null) throw new McpException("setup: the display case is on no lot");
            sMcfdbdGem = RockGemMetalBase.Make(RockGemMetal.Ruby, true) as GameObject;
            foreach (BookGeneralData d in BookData.BookGeneralDataList.Values) { sMcfdbdBook = BookGeneral.CreateOutOfWorld(d); if (sMcfdbdBook != null) break; }
            if (sMcfdbdGem == null || sMcfdbdBook == null) throw new McpException("setup: no gem or no book");
            sMcfdbdMade.Add(sMcfdbdGem); sMcfdbdMade.Add(sMcfdbdBook);
            if (!c.Inventory.TryToAddTemporary(sMcfdbdGem) || !c.Inventory.TryToAddTemporary(sMcfdbdBook)) throw new McpException("setup: the display case did not take the gem and the book");
            if (Array.IndexOf(lot.GetObjects<GameObject>(), c) < 0) throw new McpException("setup: the display case is not on the lot (in the world " + c.InWorld + ", its lot " + (c.LotCurrent == null ? "none" : c.LotCurrent == lot ? "the right one" : "another one") + ")");
            McfdbdPackable(c, false, "display case"); McfdbdPackable(sMcfdbdGem, true, "gem"); McfdbdPackable(sMcfdbdBook, true, "book");
            Dictionary<ObjectGuid, ObjectGuid> map = null;
            GameplayMovingModel.PackFurniture(lot, h, ref map);
            if (map != null) foreach (KeyValuePair<ObjectGuid, ObjectGuid> kv in map) if (kv.Key != kv.Value) sMcfdbdMade.Add(GameObject.GetObject<GameObject>(kv.Value));
            ObjectGuid to;
            if (map == null || !map.TryGetValue(c.ObjectId, out to)) throw new McpException("setup: EA packed the lot, but made no copy of the display case");
            sMcfdbdOld = c; sMcfdbdNew = GameObject.GetObject<GameObject>(to);
        }

        // Is it on the list? Inventory.Contains asks the thing instead, and the thing names only one container.
        static bool McfdbdIn(GameObject box, GameObject o)
        {
            if (box == null || box.HasBeenDestroyed || box.Inventory == null) return false;
            foreach (InventoryStack s in box.Inventory.InventoryItems.Values)
                if (s.List != null) foreach (InventoryItem i in s.List) if (i.Object == o) return true;
            return false;
        }

        // The gem leaves the new chest and stands on the lot, by EA's own removal.
        static void McfdbdStand()
        {
            if (!sMcfdbdNew.Inventory.TryToRemove(sMcfdbdGem)) throw new McpException("setup: the gem did not come out of the new chest");
            sMcfdbdGem.SetPosition(sMcfdbdOld.Position);  // there it is certainly on the lot
            sMcfdbdGem.AddToWorld();
            if (!McfdbdStands(sMcfdbdGem)) throw new McpException("setup: the gem does not stand on the lot");
        }
        static bool McfdbdStands(GameObject o) { return !o.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(o.ObjectId) && o.InWorld && !o.InInventory && o.ItemComp != null && o.ItemComp.InventoryParent == null; }

        static object McfdbdChest(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "undo") return McfdbdUndo();
            if (op == "place") return McfdbdPlace();
            Dictionary<string, object> r = Util.Obj();
            if (op == "run")
            {
                McfdbdStart("packchestshare", 118501);
                McfdbdPack();
                sMcfdbdTwice = "after the packing the gem is in the old one " + McfdbdIn(sMcfdbdOld, sMcfdbdGem) + ", in the new one " + McfdbdIn(sMcfdbdNew, sMcfdbdGem) + ", the old one keeps its book " + McfdbdIn(sMcfdbdOld, sMcfdbdBook);
                if (!McfdbdIn(sMcfdbdNew, sMcfdbdGem) || sMcfdbdNew.Inventory.AmountIn<BookGeneral>() != 1) throw new McpException("setup: the new one did not get the gem and a book: " + sMcfdbdTwice);
                sMcfdbdWorld = a.Str("place", "chest") == "world";
                if (sMcfdbdWorld) McfdbdStand();
                sMcfdbdOld.Destroy();  // as the lot does when a family moves in without furniture; it is gone at the end of the tick
                r["line"] = sMcfdbdTwice;
                return r;
            }
            if (sMcfdbdNew == null || !sMcfdbdOld.HasBeenDestroyed) throw new McpException("setup: the old one is still there, read again later");
            bool there = sMcfdbdWorld ? McfdbdStands(sMcfdbdGem) : !sMcfdbdGem.HasBeenDestroyed && Sims3.SimIFace.Objects.IsValid(sMcfdbdGem.ObjectId) && McfdbdIn(sMcfdbdNew, sMcfdbdGem) && sMcfdbdGem.ItemComp.InventoryParent == sMcfdbdNew.Inventory && sMcfdbdGem.InInventory;
            bool control = sMcfdbdNew.Inventory.AmountIn<BookGeneral>() == 1 && sMcfdbdBook.HasBeenDestroyed;  // copied by EA: the copy lives, the old one goes with its chest
            return McfdbdEnd("packchestshare", 118501, sMcfdbdTwice + (sMcfdbdWorld ? "; then set up in the world" : "") + "; with the old one destroyed the gem is there " + there, !there, there && sMcfdbdTwice.IndexOf("old one False") > 0, control);
        }

        // ---- mergecoins: Edit Town's own move, one of two Sims first (a split, control), then the other

        static void McfdbdMove(SimDescription who, Household host)
        {
            GameEntryMovingModel m = new GameEntryMovingModel(who.Household);
            m.SetTargetLot(host.LotHome.LotId);
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Dictionary<ISimDescription, bool> from = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mSourceSimList", f).GetValue(m), to = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mTargetSimList", f).GetValue(m);
            if (!from.Remove(who)) throw new McpException("setup: the Sim is not in EA's list");
            to.Add(who, true);
            m.Apply();
        }

        static Household McfdbdFamily(int n)
        {
            Household h = Household.Create();
            h.SetName("Mcfmaker");
            for (int i = 0; i < n; i++)
            {
                SimDescription d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult);
                d.FirstName = "Number" + i; d.LastName = "Mcfmaker";
                h.Add(d);
                sMcfdbdSims.Add(d.SimDescriptionId);
            }
            return h;
        }

        static object McfdbdCoins(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op == "undo") return McfdbdUndo();
            Household host = null;
            if (op == "run")
            {
                McfdbdUndo(); McfdbdStart("mergecoins", 118504); sMcfdbdWhy = null;
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && !h.IsSpecialHousehold && !h.IsActive && h.LotHome != null && h.AllSimDescriptions.Count > 0 && h.AllSimDescriptions.Count <= 4) { host = h; break; }
                if (host == null) throw new McpException("setup: no fitting household in town");
                sMcfdbdHost = host.HouseholdId; sMcfdbdHad = host.AncientCoinCount; sMcfdbdSplit = -1;
                Household fam = McfdbdFamily(2);
                fam.SetAncientCoinCount(500);
                fam.AddOpenedNamedKeystonePanel(kMcfdbdKey);
                McfdbdOpps(fam)[kMcfdbdOpp] = true;
                SimDescription one = SimDescription.Find(sMcfdbdSims[0]), two = SimDescription.Find(sMcfdbdSims[1]);
                foreach (SimDescription d in new SimDescription[] { one, two }) d.Instantiate(Vector3.OutOfWorld, d.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0).Key, false);
                Simulator.AddObject(new OneShotFunctionTask(delegate
                {
                    try
                    {
                        McfdbdMove(one, host);
                        sMcfdbdSplit = one.Household == host && host.AncientCoinCount == sMcfdbdHad && fam.AncientCoinCount == 500 ? 1 : 0;
                        McfdbdMove(two, host);
                    }
                    catch (Exception e) { sMcfdbdWhy = e.GetType().Name + ": " + e.Message; sAsyncLog.Add("mergecoins repro: " + e); }
                }));
                Dictionary<string, object> r = Util.Obj(); r["line"] = "moving"; return r;
            }
            host = Household.Find(sMcfdbdHost);
            if (host == null || sMcfdbdSims.Count < 2) throw new McpException("setup: run first");
            SimDescription last = SimDescription.Find(sMcfdbdSims[1]);
            if (sMcfdbdSplit < 0 || last == null || last.Household != host) throw new McpException("setup: the family has not moved in: the first Sim " + (sMcfdbdSplit < 0 ? "is still on the way" : "came") + ", the second belongs to " + (last == null || last.Household == null ? "nobody" : last.Household == host ? "the new household" : "the old household") + (sMcfdbdWhy == null ? "" : "; " + sMcfdbdWhy));
            bool key = false, opp = McfdbdOpps(host).ContainsKey(kMcfdbdOpp);
            foreach (WorldName w in host.mKeystonePanelsUsed.Keys) if (host.mKeystonePanelsUsed[w].Contains(kMcfdbdKey)) key = true;
            int got = host.AncientCoinCount - sMcfdbdHad;
            return McfdbdEnd("mergecoins", 118504, "of 500 coins " + got + " arrived, keystone " + key + ", household opportunity " + opp, got == 0 && !key && !opp, got == 500 && key && opp, sMcfdbdSplit == 1);
        }

        // ---- starmapkeep: a family is written, taken away and read into a new household, as a move to a new town does. Control: nobody has the reward

        static Household McfdbdNewTown(bool reward)
        {
            Household h = McfdbdFamily(1), n = Household.Create();
            SimDescription d = SimDescription.Find(sMcfdbdSims[sMcfdbdSims.Count - 1]);
            if (reward)
            {
                d.TraitManager.AddElement(TraitNames.MapToTheStars);
                if (!d.TraitManager.HasElement(TraitNames.MapToTheStars)) throw new McpException("setup: the Sim did not take the reward (Late Night?)");
                h.SetOwnedMapToTheStars();
            }
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            h.ExportContent(keys, ids, w);
            w.Close();
            d.Dispose();
            PropertyStreamReader r = new PropertyStreamReader();
            s.Position = 0;
            r.Open(new BinaryReader(s));
            n.ImportContent(keys, ids, r);
            r.Close();
            foreach (SimDescription x in n.AllSimDescriptions) sMcfdbdSims.Add(x.SimDescriptionId);
            if (n.AllSimDescriptions.Count != 1 || n.AllSimDescriptions[0].TraitManager.HasElement(TraitNames.MapToTheStars) != reward) throw new McpException("setup: the Sim did not arrive with his reward");
            return n;
        }

        static object McfdbdStar(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") == "undo") return McfdbdUndo();
            McfdbdUndo(); McfdbdStart("starmapkeep", 118507);
            bool control = !McfdbdNewTown(false).OwnedMapToTheStars, there = McfdbdNewTown(true).OwnedMapToTheStars;
            return McfdbdEnd("starmapkeep", 118507, "the reward came along, the map knows it " + there, !there, there, control);
        }

        // ---- breedkeep: one pet's own data, written and read. Control: a pet without a breed

        static object McfdbdBreed(Args a)
        {
            RequireLive();
            if (a.Str("op", "run") == "undo") return McfdbdUndo();
            McfdbdStart("breedkeep", 118510);
            SimDescription d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult);
            sMcfdbdSims.Add(d.SimDescriptionId);
            string[] got = new string[2];
            for (int i = 0; i < 2; i++)
            {
                PetManager from = new PetManager(d), to = new PetManager(d);
                if (i == 1) from.BreedName = "Repro Breed";
                ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
                w.Open(new BinaryWriter(s));
                from.ExportContent(keys, ids, w);
                w.Close();
                PropertyStreamReader r = new PropertyStreamReader();
                s.Position = 0;
                r.Open(new BinaryReader(s));
                to.ImportContent(keys, ids, r);
                r.Close();
                got[i] = to.BreedName;
            }
            return McfdbdEnd("breedkeep", 118510, "breed after the move '" + got[1] + "'", got[1] == "", got[1] == "Repro Breed", got[0] == "");
        }

        // ---- the save: packed with the switch off (as in an old save), saved and loaded with it on

        static object McfdbdSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            if (op == "undo") return McfdbdUndo();
            if (op == "place") return McfdbdPlace();
            Dictionary<string, object> r = Util.Obj();
            if (op == "plant")
            {
                if (ModOn("packchestshare") == true) throw new McpException("setup: plant with the switch off");
                McfdbdPack();
                bool two = McfdbdIn(sMcfdbdOld, sMcfdbdGem) && McfdbdIn(sMcfdbdNew, sMcfdbdGem), world = a.Str("place", "chest") == "world";
                if (world) { McfdbdStand(); two = two && McfdbdIn(sMcfdbdOld, sMcfdbdGem); }
                sMcfdbdMade.Clear();  // they stay
                r["line"] = "movechest save (plant): the gem is on two lists " + two + (world ? ", now set up in the world" : "") + "; verdict: " + (two ? "OK" : "WRONG");
                return r;
            }
            GameObject old = null, box = null;
            foreach (GameObject g in McfdbdLot().GetObjects<GameObject>()) if (g is IMetalMineralPotionDisplayCase && g.InWorld && g.Inventory != null && g.Inventory.AmountIn<BookGeneral>() == 1) old = g;
            foreach (GameObject g in Household.ActiveHousehold.SharedFamilyInventory.Inventory.FindAll<GameObject>(false)) if (g is IMetalMineralPotionDisplayCase && g.Inventory != null && g.Inventory.AmountIn<BookGeneral>() == 1) box = g;
            if (box == null || (old == null && op != "after")) throw new McpException("setup: nothing planted in this game (old case " + (old != null) + ", packed case " + (box != null) + "): run op plant first and load its save");
            // undo takes them away afterwards, a next test in the same game starts clean
            sMcfdbdMade.Clear(); sMcfdbdMade.Add(box); if (old != null) sMcfdbdMade.Add(old);
            int inOld = old == null ? 0 : old.Inventory.AmountIn<RockGemMetalBase>(), inNew = box == null ? 0 : box.Inventory.AmountIn<RockGemMetalBase>();
            int stands = 0;
            foreach (RockGemMetalBase g in McfdbdLot().GetObjects<RockGemMetalBase>()) if (McfdbdStands(g)) { stands++; if (a.Str("place", "chest") == "world") sMcfdbdMade.Add(g); }
            bool ok = inOld == 0 && (a.Str("place", "chest") == "world" ? inNew == 0 && stands == 1 : inNew == 1) && (op == "after") == (old == null);
            if (op == "drop" && old != null) old.Destroy();
            r["line"] = "movechest save (" + op + "): old chest " + (old != null) + ", gems in it " + inOld + ", in the new one " + inNew + ", in the world " + stands + "; verdict: " + (ok ? "OK" : "LOST");
            return r;
        }
    }
}
