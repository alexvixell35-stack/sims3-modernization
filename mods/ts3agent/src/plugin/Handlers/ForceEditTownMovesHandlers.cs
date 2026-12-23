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
        static readonly List<ulong> sFetIds = new List<ulong>();  // the family's Sims: number i carries sFetApples[i] apples
        static readonly int[] kFetFirst = { 0, 2, 3 };
        static int[] sFetApples = kFetFirst;
        static int sFetRun;          // the number of the run; undo raises it, a task of an older run stops
        static string sFetSaid;      // binsplitpockets: what the cases found, null while they run
        static bool sFetLost;        // and whether a pocket was wrong
        static string sFetStop;      // why they stopped: no verdict

        // binsplitpockets: what the three carry; the first one moves out. EA's code loses pockets in the first case in whatever order it takes the Sims,
        // in the second only when the empty pocket stays before the Sim behind it, and in the third never (the empty pocket is the last one).
        static readonly int[][] kFetCases = { new int[] { 0, 2, 3 }, new int[] { 2, 0, 3 }, new int[] { 2, 3, 0 } };
        static readonly string[] kFetCaseName = { "empty pocket first, he moves out", "full pocket first, he moves out", "control, empty pocket last" };
        static int sFetWorth, sFetFunds, sFetShared;
        static ulong sFetHostId;
        static ulong sFetReader;     // the Sim whose pocket reads the stored ones
        static ulong sFetPlayed;     // who was played before a move that breaks off
        static string sFetBefore;    // what the family carried just before it went into the clipboard
        static List<Household> sFetTowns;  // the households before that move: it leaves a new, empty one behind

        static Sim FetMe()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) throw new McpException("no played Sim with a home");
            return me;
        }

        static void FetBreak(Household a, Household b, List<Sim> l, bool all) { throw new InvalidOperationException("mergeguard repro"); }  // EA's Apply swallows it

        // EA's TryToAdd destroys the item and still says yes when the pocket belongs to a Sim nobody plays (Inventory.AddInternal); the test Sims are such Sims.
        // TryToAddTemporary leaves that out, as EA's own import of a stored pocket does.
        static void FetApples(Inventory inv, int n)
        {
            int had = FetCount(inv);
            for (int i = 0; i < n; i++)
                if (!inv.TryToAddTemporary(Sims3.Gameplay.Objects.FoodObjects.Ingredient.Create(Sims3.Gameplay.Objects.FoodObjects.IngredientData.NameToDataMap["Apple"]))) throw new McpException("an apple did not fit");
            int has = FetCount(inv);
            if (has != had + n) throw new McpException("setup: " + n + " apples given, " + (has - had) + " are there");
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
                FetApples(s.Inventory, sFetApples[i]);
                if (sFetApples[i] == 0) s.Inventory.DestroyItems();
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
                if (h != sFetFamily || FetBox(h) != null) return;
                try { bool wrong; sFetBefore = FetPockets(out wrong); }
                catch (ResetException) { throw; }
                catch (Exception e) { sFetBefore = "not counted: " + e.Message; }
                Bin.Singleton.StoreHousehold(h);
            }));
        }

        // Before the split: does the clipboard hold what the Sims had? If not, the numbers after it say nothing about the split.
        static void FetStoredRight()
        {
            HouseholdContents c = FetBox(sFetFamily);
            if (c == null || !FetGone()) throw new McpException("setup: the family is not in the clipboard yet");
            bool wrong;
            string p = FetPockets(out wrong), keys = "";
            foreach (ulong k in c.Inventories) keys += (keys.Length > 0 ? "/" : "") + (k == 0 ? "empty" : "stored");
            int control = FetControl();
            string line = "before the clipboard the Sims carried " + sFetBefore + ", in it they have " + p + " of " + FetWant() + " (" + keys + "); two apples stored and read back without it: " + control;
            DiagLine("binsplitpockets_force: " + line);
            if (control != 2) throw new McpException("setup: the count of stored apples does not work; " + line);
            if (wrong) throw new McpException("setup: " + (sFetBefore == FetWant() ? "lost on the way into the clipboard; " : "the family was not made right; ") + line);
        }

        static string FetWant() { string s = ""; foreach (int n in sFetApples) s += (s.Length > 0 ? "/" : "") + n; return s; }

        // Is every Sim of the family out of the world, with his household in the clipboard? Bin.StoreHousehold lists the household first, then waits for its
        // pictures and removes the Sims last. A split before that finds them alive and never looks at the stored pockets (r22-rerun1d).
        static bool FetGone()
        {
            foreach (ulong id in sFetIds)
            {
                SimDescription d = SimDescription.Find(id);
                if (d == null || d.CreatedSim != null || d.Household == null || FetBox(d.Household) == null) return false;
            }
            return true;
        }

        static void FetWaitGone(int run, string when)  // in a task
        {
            DateTime end = DateTime.UtcNow.AddSeconds(60);
            while (!FetGone())
            {
                if (run != sFetRun) throw new McpException("setup: undone while it ran");
                if (DateTime.UtcNow > end) throw new McpException("setup: the Sims are still in the world 60 s after " + when);
                Simulator.Sleep(0);
            }
        }

        static void FetApply()  // the first Sim moves out, inside the clipboard
        {
            GameEntryMovingModel m = new GameEntryMovingModel(sFetFamily);
            FetToTarget(m, FetSim(0));
            m.SetHouseholdName(false, "Fetleaver");
            m.Apply();
        }

        static void FetSplit(Sim me)  // the save test: the one with the empty pocket
        {
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { FetApply(); }));
        }

        // One case after the other in one task: make the family, store it, wait until its Sims are gone, split it, wait again, count.
        static void FetCases()
        {
            int run = sFetRun;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                string said = "";
                try
                {
                    for (int i = 0; i < kFetCases.Length; i++)
                    {
                        FetClear();
                        sFetApples = kFetCases[i];
                        FetMake(3);
                        for (int t = 0; t < 20; t++) Simulator.Sleep(0);
                        if (run != sFetRun) return;
                        bool wrong;
                        sFetBefore = FetPockets(out wrong);
                        Bin.Singleton.StoreHousehold(sFetFamily);
                        FetWaitGone(run, "the family was stored");
                        FetStoredRight();
                        for (int n = 0; n < 3; n++) if ((sFetApples[n] == 0) != (FetBox(sFetFamily).Inventories[n] == 0)) throw new McpException("setup: the empty pocket is not stored as empty: " + kFetCaseName[i]);
                        FetApply();
                        FetWaitGone(run, "the split");
                        if (FetSim(0).Household == FetSim(1).Household || FetSim(1).Household != FetSim(2).Household) throw new McpException("setup: EA's window did not split the family");
                        string one = kFetCaseName[i] + ": " + FetPockets(out wrong) + " of " + FetWant();
                        DiagLine("binsplitpockets_force: after the split, " + one);
                        said += (i > 0 ? "; " : "") + one;
                        if (wrong && i == kFetCases.Length - 1) throw new McpException("control: a pocket is wrong where no place can shift: " + said);
                        if (wrong) sFetLost = true;
                    }
                    if (run == sFetRun) sFetSaid = said;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { if (run == sFetRun) sFetStop = e.Message; }
            }));
        }

        // The whole family moves in with the host: first the ones who stayed together, then the one who was split off. Nobody may be left in
        // the clipboard: EA does not save it (Bin is made new with every world) and asks before a save while something is in it.
        static void FetMerge()
        {
            Household host = FetHostNow();
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
            {
                sFetFunds = host.FamilyFunds;
                foreach (int i in new int[] { sFetIds.Count - 1, 0 })
                {
                    Household from = FetSim(i).Household;
                    if (from == host) continue;
                    GameEntryMovingModel m = new GameEntryMovingModel(from);
                    m.SetTargetLot(host.LotHome.LotId);
                    FetToTarget(m, 99);
                    sFetFunds += m.GetHouseholdFunds(false) - host.FamilyFunds;  // what EA adds; the rest was paid for a doubled property
                    m.Apply();
                }
            }));
        }

        static int FetClipboard() { return Bin.Singleton.Households.Count + Bin.Singleton.Lots.Count; }

        static Household FetHostNow() { Household h = Household.Find(sFetHostId); if (h == null) throw new McpException("the host household is gone"); return h; }
        static SimDescription FetSim(int i) { SimDescription d = SimDescription.Find(sFetIds[i]); if (d == null) throw new McpException("Sim number " + i + " is gone"); return d; }

        static HouseholdContents FetBox(Household h)
        {
            foreach (HouseholdContents c in (System.Collections.IEnumerable)typeof(Bin).GetField("mHouseholds", kFetAll).GetValue(Bin.Singleton)) if (c.Household == h) return c;
            return null;
        }

        // What lies in one stored inventory: read into the pocket of a Sim made for it, as EA reads a pocket; the stored one stays as it is.
        static int FetStored(ulong key)
        {
            if (key == 0) return 0;
            Inventory pocket = FetReader().Inventory;
            bool read = DownloadContent.ImportInventory(key, pocket);
            int n = FetCount(pocket), all = pocket.NumItemsStored;
            pocket.DestroyItems();
            if (!read || n != all) DiagLine("edit town force: a stored inventory read back: " + read + ", items " + all + ", apples " + n);
            return n;
        }

        // The Sim that reads: in a household of his own, out of the world. Made when needed (after a load he may be gone), removed by undo.
        static Sim FetReader()
        {
            SimDescription d = sFetReader != 0 ? SimDescription.Find(sFetReader) : null;
            if (d == null)
            {
                Household h = Household.Create();
                h.SetName("Fetreader");
                d = Genetics.MakeSim(Sims3.SimIFace.CAS.CASAgeGenderFlags.YoungAdult);
                d.FirstName = "Reader"; d.LastName = "Fetreader";
                h.Add(d);
                sFetReader = d.SimDescriptionId;
            }
            if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) return d.CreatedSim;
            return d.Instantiate(Vector3.OutOfWorld, d.GetOutfit(Sims3.SimIFace.CAS.OutfitCategories.Everyday, 0).Key, false);
        }

        // Does the count itself work? Two apples in a pocket are stored with EA's call and read back, without any clipboard.
        static int FetControl()
        {
            Inventory pocket = FetReader().Inventory;
            pocket.DestroyItems();
            FetApples(pocket, 2);
            ObjectIdTable ids = new ObjectIdTable();
            pocket.AddToObjectIdTable(ids);
            ulong key = DownloadContent.StoreInventory(pocket, ids);
            pocket.DestroyItems();
            int n = FetStored(key);
            if (key != 0) DownloadContent.DeleteInventory(key);
            return n;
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
            for (int i = 0; i < sFetIds.Count; i++) { int n = FetPocket(i); if (n != sFetApples[i]) wrong = true; s += (i > 0 ? "/" : "") + n; }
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
            int waiting = FetClipboard();
            bool good = !wrong && worth == sFetWorth && shared == sFetShared && (!one || waiting == 0);
            r["line"] = "ledger: pockets " + p + " of " + FetWant() + ", shared " + shared + " of " + sFetShared + ", properties " + worth + " of " + sFetWorth + ", together " + one + ", clipboard " + waiting + "; verdict: " + (good ? "ALL THERE" : "WRONG");
            return r;
        }

        static bool FetPlayed() { Sim s = Sim.ActiveActor; return s != null && s.LotHome != null; }  // the next arm and every later repro need it

        static object FetRun(Args a, int part)
        {
            RequireLive();
            string sw = kFetSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FetUndo(); sFetSet = true; FetSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFetSet; FetUndo(); r["played"] = FetPlayed(); return r; }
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
            string verdict = part == 0 && sFetSaid == null ? "NOT YET" : err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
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
                    break;  // the task of op trigger makes one family after the other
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
                    sFetPlayed = me.SimDescription.SimDescriptionId;
                    sFetTowns = new List<Household>(Household.sHouseholdList);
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
                    FetCases();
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
                if (sFetStop != null) throw new McpException(sFetStop);
                bug = sFetLost;
                return sFetSaid == null ? "still running" : sFetSaid + "; something is gone " + bug;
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

        static void FetClear()  // the test family, wherever its Sims are now
        {
            foreach (ulong id in sFetIds)
            {
                SimDescription d = SimDescription.Find(id);
                if (d == null) continue;
                HouseholdContents c = d.Household != null ? FetBox(d.Household) : null;
                if (c != null) { Bin.Singleton.RemoveHouseholdFromGameBin(c); }
                d.Dispose();
            }
            sFetIds.Clear();
            sFetFamily = null;
        }

        static void FetUndo()
        {
            sFetRun++;
            GameEntryMovingModel.SplitMergeHouseholds -= FetBreak;
            SimDescription played = PlumbBob.SelectedActor == null && sFetPlayed != 0 ? SimDescription.Find(sFetPlayed) : null;
            if (played != null && played.CreatedSim != null)  // the off arm leaves nobody selected
            {
                // with nobody selected there is no active household, and Util.SelectGuard refuses every Sim: first the agent's own
                // household switch (switch_household), then the Sim himself, who is in the active household by then
                Dictionary<string, object> v = Util.Obj();
                v["household"] = Util.Id(played.Household.HouseholdId);
                SwitchHousehold(new Args(v));
                Util.SelectGuard(played.CreatedSim, new Args(Util.Obj()));
                if (Sim.ActiveActor != played.CreatedSim) PlumbBob.SelectActor(played.CreatedSim);
            }
            if (sFetTowns != null) foreach (Household h in new List<Household>(Household.sHouseholdList)) if (h != null && !sFetTowns.Contains(h) && !h.IsSpecialHousehold && h.LotHome == null && h.AllSimDescriptions.Count == 0) h.Destroy();
            sFetTowns = null;
            SimDescription reader = sFetReader != 0 ? SimDescription.Find(sFetReader) : null;
            if (reader != null)
            {
                Household own = reader.Household;
                if (reader.CreatedSim != null) reader.CreatedSim.Inventory.DestroyItems();
                reader.Dispose();
                if (own != null && !own.HasBeenDestroyed && own.AllSimDescriptions.Count == 0) own.Destroy();
            }
            sFetReader = 0; sFetBefore = null;
            FetClear();
            Household host = sFetHostId != 0 ? Household.Find(sFetHostId) : null;  // by id: after a load it is another object
            if (host != null && host.RealEstateManager != null) foreach (Sims3.UI.IPropertyData p in host.RealEstateManager.AllProperties) host.RealEstateManager.RemoveFromProperties((PropertyData)p);
            sFetHostId = 0;
            sFetHost = null;
            sFetApples = kFetFirst; sFetSaid = sFetStop = null; sFetLost = false;
            sFetSet = false; sFetBase = null;
        }
    }
}
