using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11600 (one agent step per switch; ops setup|trigger|do|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // The families are made for the test, stored in EA's clipboard and moved with EA's own window model; nobody of the player's is touched.
    public static partial class Handlers
    {
        static void RegisterForceEditTownMoves()
        {
            Dispatcher.Register("binsplitpockets_force", delegate (Args a) { return FetRun(a, 0); });
            Dispatcher.Register("mergeproperties_force", delegate (Args a) { return FetRun(a, 1); });
            Dispatcher.Register("mergeguard_force", delegate (Args a) { return FetRun(a, 2); });
        }

        static readonly string[] kFetSwitch = { "binsplitpockets", "mergeproperties", "mergeguard" };
        static readonly int[] kFetWould = { 103000, 103003, 103006 };
        const BindingFlags kFetAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFetBase;
        static bool sFetSet;
        static Household sFetFamily, sFetHost;
        static readonly List<ulong> sFetIds = new List<ulong>();  // the family's Sims: number i carries kFetApples[i] apples
        static readonly int[] kFetApples = { 0, 2, 3 };
        static int sFetWorth, sFetFunds, sFetShared;
        static ulong sFetHostId;

        static Sim FetMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static void FetBreak(Household a, Household b, List<Sim> l, bool all) { throw new InvalidOperationException("mergeguard repro"); }  // EA's Apply swallows it

        static void FetApples(Inventory inv, int n)
        {
            for (int i = 0; i < n; i++)
                if (!inv.TryToAdd(Sims3.Gameplay.Objects.FoodObjects.Ingredient.Create(Sims3.Gameplay.Objects.FoodObjects.IngredientData.NameToDataMap["Apple"]))) throw new McpException("an apple did not fit");
        }

        static int FetCount(Inventory inv) { return inv.FindAll<Sims3.Gameplay.Objects.FoodObjects.Ingredient>(false).Count; }

        // A family out of the world: the first Sim has nothing, the next ones two and three apples, one in the fridge, one in the family inventory.
        static void FetMake(int n)
        {
            sFetIds.Clear();
            sFetFamily = Household.Create();
            sFetFamily.SetName("Fetmaker");
            for (int i = 0; i < n; i++)
            {
                SimDescription d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult);
                d.FirstName = "Number" + i; d.LastName = "Fetmaker";
                sFetFamily.Add(d);
                sFetIds.Add(d.SimDescriptionId);
                Sim s = d.Instantiate(Vector3.OutOfWorld, d.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0).Key, false);
                FetApples(s.Inventory, kFetApples[i]);
                if (kFetApples[i] == 0) s.Inventory.DestroyItems();
            }
            FetApples(sFetFamily.SharedFridgeInventory.Inventory, 1);
            FetApples(sFetFamily.SharedFamilyInventory.Inventory, 1);
        }

        static Household FetHost(int least, bool room)
        {
            foreach (Household h in Household.sHouseholdList)
                if (h != null && !h.IsSpecialHousehold && !h.IsActive && h.LotHome != null && h.AllActors.Count >= least && h.AllActors.Count == h.AllSimDescriptions.Count && (!room || h.AllSimDescriptions.Count <= 3) && h.RealEstateManager.AllProperties.Count == 0) return h;
            throw new McpException("no fitting household in town");
        }

        // Two shares for the family, one of them also for the host; 77 and 33 are waiting to be collected.
        static void FetOwn(Sim me)
        {
            sFetHost = FetHost(1, true);
            sFetHostId = sFetHost.HouseholdId;
            List<Sims3.Gameplay.Abstracts.RabbitHole> l = new List<Sims3.Gameplay.Abstracts.RabbitHole>();
            foreach (Sims3.Gameplay.Abstracts.RabbitHole r in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Abstracts.RabbitHole>()) if (r.RabbitHoleTuning != null && r.RabbitHoleTuning.kInvestCost > 0 && l.Count < 2) l.Add(r);
            if (l.Count < 2) throw new McpException("the town has no two rabbit holes to invest in");
            FetShare(sFetFamily, l[0], 77); FetShare(sFetFamily, l[1], 0); FetShare(sFetHost, l[1], 33);
            sFetWorth = FetWorth(sFetFamily) + FetWorth(sFetHost);
        }

        static void FetShare(Household h, Sims3.Gameplay.Abstracts.RabbitHole r, int waiting)
        {
            PropertyData.RabbitHole p = new PropertyData.RabbitHole(r, h.RealEstateManager);
            p.CurrentCollectibleFunds = waiting;
            h.RealEstateManager.AddToProperties(p);
        }

        static int FetWorth(Household h)
        {
            int n = 0;
            foreach (Sims3.UI.IPropertyData p in h.RealEstateManager.AllProperties) n += ((PropertyData)p).TotalValue;
            return n;
        }

        // The first n Sims of the source side go to the other side of EA's window.
        static void FetToTarget(GameEntryMovingModel m, int n)
        {
            Dictionary<ISimDescription, bool> a = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mSourceSimList", kFetAll).GetValue(m), b = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mTargetSimList", kFetAll).GetValue(m);
            foreach (ISimDescription d in new List<ISimDescription>(a.Keys)) if (n-- > 0) { a.Remove(d); b.Add(d, true); }
        }

        // This one goes to the other side. By name: the list of EA's window does not hand out the Sims in the order of the household (r22-sv2b: the last one first).
        static void FetToTarget(GameEntryMovingModel m, SimDescription who)
        {
            Dictionary<ISimDescription, bool> a = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mSourceSimList", kFetAll).GetValue(m), b = (Dictionary<ISimDescription, bool>)typeof(GameEntryMovingModel).GetField("mTargetSimList", kFetAll).GetValue(m);
            if (a.Remove(who)) b.Add(who, true);
        }

        // Into the clipboard some ticks after the family was made: its Sims and their apples are then as complete as those of a real family.
        static void FetStoreLater()
        {
            Household h = sFetFamily;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                for (int i = 0; i < 20; i++) Simulator.Sleep(0);
                if (h == sFetFamily && FetBox(h) == null) Bin.Singleton.StoreHousehold(h);
            }));
        }

        // Before the split: does the clipboard hold what the Sims had? If not, the numbers after it say nothing about the split.
        static void FetStoredRight()
        {
            HouseholdContents c = FetBox(sFetFamily);
            if (c == null) throw new McpException("setup: the family is not in the clipboard yet");
            bool wrong;
            string p = FetPockets(out wrong), keys = "";
            foreach (ulong k in c.Inventories) keys += (keys.Length > 0 ? "/" : "") + (k == 0 ? "empty" : "stored");
            DiagLine("binsplitpockets_force: before the split the pockets hold " + p + " of 0/2/3 (" + keys + ")");
            if (wrong) throw new McpException("setup: the clipboard holds " + p + " of 0/2/3 before the split (" + keys + ")");
        }

        static void FetSplit(Sim me)  // the one with the empty pocket moves out, inside the clipboard
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                GameEntryMovingModel m = new GameEntryMovingModel(sFetFamily);
                FetToTarget(m, FetSim(0));
                m.SetHouseholdName(false, "Fetleaver");
                m.Apply();
            }));
        }

        static void FetMerge()  // the whole family moves in with the host
        {
            Household from = FetSim(sFetIds.Count - 1).Household, host = FetHostNow();
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                GameEntryMovingModel m = new GameEntryMovingModel(from);
                m.SetTargetLot(host.LotHome.LotId);
                FetToTarget(m, 99);
                sFetFunds = m.GetHouseholdFunds(false);
                m.Apply();
            }));
        }

        static Household FetHostNow() { Household h = Household.Find(sFetHostId); if (h == null) throw new McpException("the host household is gone"); return h; }
        static SimDescription FetSim(int i) { SimDescription d = SimDescription.Find(sFetIds[i]); if (d == null) throw new McpException("Sim number " + i + " is gone"); return d; }

        static HouseholdContents FetBox(Household h)
        {
            foreach (HouseholdContents c in (System.Collections.IEnumerable)typeof(Bin).GetField("mHouseholds", kFetAll).GetValue(Bin.Singleton)) if (c.Household == h) return c;
            return null;
        }

        // What lies in one stored inventory: read into a household made for it, the stored one stays as it is.
        static int FetStored(ulong key)
        {
            if (key == 0) return 0;
            Household t = Household.Create();
            try { DownloadContent.ImportInventory(key, t.SharedFamilyInventory.Inventory); int n = FetCount(t.SharedFamilyInventory.Inventory); t.SharedFamilyInventory.Inventory.DestroyItems(); return n; }
            finally { t.Destroy(); }
        }

        static int FetPocket(int i)
        {
            SimDescription d = FetSim(i);
            if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) return FetCount(d.CreatedSim.Inventory);
            HouseholdContents c = FetBox(d.Household);
            if (c == null) throw new McpException("Sim number " + i + " is neither in town nor in the clipboard");
            return FetStored(c.Inventories[d.Household.CurrentMembers.AllSimDescriptionList.IndexOf(d)]);
        }

        static string FetPockets(out bool wrong)
        {
            wrong = false;
            string s = "";
            for (int i = 0; i < sFetIds.Count; i++) { int n = FetPocket(i); if (n != kFetApples[i]) wrong = true; s += (i > 0 ? "/" : "") + n; }
            return s;
        }

        // The save test (repro edittown-savetest): make, split, merge, count; every count is of real items.
        static object FetDo(string what, Dictionary<string, object> r)
        {
            Sim me = FetMe();
            if (what == "make") { FetUndo(); sFetSet = true; FetMake(3); FetOwn(me); sFetShared = FetCount(sFetHost.SharedFridgeInventory.Inventory) + FetCount(sFetHost.SharedFamilyInventory.Inventory) + 2; FetStoreLater(); return r; }
            if (what == "split") { sFetFamily = FetSim(2).Household; FetStoredRight(); FetSplit(me); return r; }
            if (what == "merge") { FetMerge(); return r; }
            if (what != "count") throw new McpException("op do: what is make, split, merge or count");
            bool wrong;
            string p = FetPockets(out wrong);
            Household home = FetSim(2).Household, host = FetHostNow();
            bool one = home == host;
            int worth = one ? FetWorth(host) + host.FamilyFunds - sFetFunds : FetWorth(home) + FetWorth(host);
            int shared = FetCount(host.SharedFridgeInventory.Inventory) + FetCount(host.SharedFamilyInventory.Inventory);
            if (!one)
            {
                HouseholdContents c = FetBox(home);
                int n = home.CurrentMembers.Count;
                shared += FetStored(c.Inventories[n]) + FetStored(c.Inventories[n + 1]);
            }
            bool good = !wrong && worth == sFetWorth && shared == sFetShared;
            r["line"] = "ledger: pockets " + p + " of 0/2/3, shared " + shared + " of " + sFetShared + ", properties " + worth + " of " + sFetWorth + ", together " + one + "; verdict: " + (good ? "ALL THERE" : "WRONG");
            return r;
        }

        static object FetRun(Args a, int part)
        {
            RequireLive();
            string sw = kFetSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FetUndo(); sFetSet = true; FetSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFetSet; FetUndo(); return r; }
            string what = a.Str("what", null);
            if (!sFetSet && !(op == "do" && what == "make")) throw new McpException(sw + "_force: run op " + (op == "do" ? "do, what make," : "setup") + " first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 103008) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFetBase = (int[])c.Clone(); FetTrigger(part, r); return r; }
            if (op == "do") return FetDo(what, r);
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFetBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFetWould[part];
            int would = c[ws] - sFetBase[ws], fixd = c[ws + 1] - sFetBase[ws + 1], err = c[ws + 2] - sFetBase[ws + 2];
            bool bug;
            string detail = FetRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FetSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFetSwitch[part];
            Sim me = FetMe();
            switch (sw)
            {
                case "binsplitpockets":
                {
                    FetMake(3);
                    FetStoreLater();
                    break;
                }
                case "mergeproperties":
                {
                    FetMake(2);
                    FetOwn(me);
                    Bin.Singleton.StoreHousehold(sFetFamily);
                    break;
                }
                case "mergeguard":
                {
                    sFetHost = FetHost(2, false);
                    break;
                }
            }
        }

        static void FetTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFetSwitch[part];
            Sim me = FetMe();
            switch (sw)
            {
                case "binsplitpockets":
                {
                    FetStoredRight();
                    FetSplit(me);
                    break;
                }
                case "mergeproperties":
                {
                    FetMerge();
                    break;
                }
                case "mergeguard":
                {
                    GameEntryMovingModel.SplitMergeHouseholds += FetBreak;
                    Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                    {
                        GameEntryMovingModel m = new GameEntryMovingModel(sFetHost);
                        FetToTarget(m, 1);
                        m.SetHouseholdName(false, "Fet");
                        m.Apply();
                        GameEntryMovingModel.SplitMergeHouseholds -= FetBreak;
                    }));
                    break;
                }
            }
        }

        static string FetRead(int part, out bool bug)
        {
            string sw = kFetSwitch[part];
            if (sw == "binsplitpockets")
            {
                string s = FetPockets(out bug);
                return "the Sim with the empty pocket moved out; the three carry " + s + " of 0/2/3; something is gone " + bug;
            }
            if (sw == "mergeproperties")
            {
                Household host = FetHostNow();
                int worth = FetWorth(host) + host.FamilyFunds - sFetFunds;
                bug = worth != sFetWorth;
                return "the family moved in with the host; the properties are worth " + worth + " of " + sFetWorth + "; something is gone " + bug;
            }
            bug = PlumbBob.SelectedActor == null;
            return "a move in Edit Town broke off; nobody is selected any more " + bug;
        }

        static void FetUndo()
        {
            GameEntryMovingModel.SplitMergeHouseholds -= FetBreak;
            if (PlumbBob.SelectedActor == null && Household.sHouseholdList != null)
                foreach (Household h in Household.sHouseholdList) if (h.LotHome != null && h.LotHome == LotManager.ActiveLot && h.AllActors.Count > 0) { PlumbBob.ForceSelectActor(h.AllActors[0]); break; }
            foreach (ulong id in sFetIds)
            {
                SimDescription d = SimDescription.Find(id);
                if (d == null) continue;
                HouseholdContents c = d.Household != null ? FetBox(d.Household) : null;
                if (c != null) { Bin.Singleton.RemoveHouseholdFromGameBin(c); }
                d.Dispose();
            }
            Household host = sFetHostId != 0 ? Household.Find(sFetHostId) : null;  // by id: after a load it is another object
            if (host != null && host.RealEstateManager != null) foreach (Sims3.UI.IPropertyData p in host.RealEstateManager.AllProperties) host.RealEstateManager.RemoveFromProperties((PropertyData)p);
            sFetHostId = 0;
            sFetIds.Clear();
            sFetFamily = null; sFetHost = null;
            sFetSet = false; sFetBase = null;
        }
    }
}
