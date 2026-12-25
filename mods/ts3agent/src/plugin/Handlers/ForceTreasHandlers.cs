using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.ObjectComponents;

namespace Ts3Agent
{
    // Forced repros for docs/7603 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   keystonelock_force:   the "open" step that follows a keystone insert, on a chest that is still locked; BROKEN = EA goes on and opens it.
    //   coinpilecredit_force: a coin pile that is not the first treasure is handed over; BROKEN = the household gets nothing.
    //   pedestalextras_force: SIMULATED: a pedestal with the row "DriedFoodLots" (4) is filled and its food put into a played Sim's inventory (an NPC's destroys it);
    //                         the extras follow a tick later, so op read is a command of its own. BROKEN = one new piece, FIXED = four, else NOBUG with WRONG.
    //   driedfoodtrait_force: 500 picks of one dried food for a Sim without Learned Relic Hunter; BROKEN = the best grade comes as often as with it.
    //   hoardernorelic_force: a Historical Hoarder finds a relic of a home town, where none exists; BROKEN = script error.
    // undo removes the objects and gives the relic counts back.
    public static partial class Handlers
    {
        static void RegisterForceTreas()
        {
            Dispatcher.Register("keystonelock_force", delegate (Args a) { return WtrRun(a, 0); });
            Dispatcher.Register("coinpilecredit_force", delegate (Args a) { return WtrRun(a, 1); });
            Dispatcher.Register("pedestalextras_force", delegate (Args a) { return WtrRun(a, 2); });
            Dispatcher.Register("driedfoodtrait_force", delegate (Args a) { return WtrRun(a, 3); });
            Dispatcher.Register("hoardernorelic_force", delegate (Args a) { return WtrRun(a, 4); });
        }

        static readonly string[] kWtrSwitch = { "keystonelock", "coinpilecredit", "pedestalextras", "driedfoodtrait", "hoardernorelic" };
        static readonly int[] kWtrWould = { 65070, 65073, 65076, 65079, 65082 };
        const BindingFlags kWtrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWtrBase;
        static bool sWtrSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WtrPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WtrObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWtrMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWtrMade = new List<GameObject>();
        delegate void WtrVoidFn();
        static object WtrGet(object o, Type t, string f) { return t.GetField(f, kWtrAll).GetValue(o); }
        static void WtrSet(object o, Type t, string f, object v) { t.GetField(f, kWtrAll).SetValue(o, v); }
        static Delegate WtrFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWtrAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WtrMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWtrAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static Sim sWtrSim;
        static GameObject sWtrObj;
        static InteractionInstance sWtrInst;
        static bool sWtrBug, sWtrWrong;
        static string sWtrWhat;
        static int[] sWtrFound, sWtrFoundWas;

        static void WtrPlace(GameObject g, Sim s)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(g, new World.FindGoodLocationParams(s.Position), out pos, out fwd)) throw new McpException("no room for the test object");
            g.SetPosition(pos);
            g.SetForward(fwd);
            g.AddToWorld();
        }

        static T WtrNew<T>(string name) where T : GameObject
        {
            T t = GlobalFunctions.CreateObjectOutOfWorld(name, ProductVersion.EP1) as T;
            if (t == null) throw new McpException("no " + name + " (World Adventures is not installed)");
            sWtrMade.Add(t);
            WtrPlace(t, sWtrSim);
            return t;
        }

        // An adult human of the played household: his inventory keeps what it is given.
        static Sim WtrPlayed()
        {
            foreach (Sim s in Household.ActiveHousehold.Sims)
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsNPC && s.SimDescription.YoungAdultOrAbove && s.Inventory != null) return s;
            throw new McpException("no adult human of the played household in the world");
        }

        static readonly List<ObjectGuid> sWtrOld = new List<ObjectGuid>();
        // All dried food the game lists, in the world and out of it.
        static List<DriedFood> WtrAllFood()
        {
            List<DriedFood> l = new List<DriedFood>();
            DriedFood[] placed = Sims3.Gameplay.Queries.GetObjects<DriedFood>();
            if (placed != null) foreach (DriedFood d in placed) if (d != null) l.Add(d);
            System.Collections.IEnumerable all = Sims3.SimIFace.Queries.GetGlobalObjects(typeof(DriedFood));  // null while there is none in the whole world
            if (all != null) foreach (object o in all) { DriedFood d = o as DriedFood; if (d != null && !l.Contains(d)) l.Add(d); }
            return l;
        }
        // The dried food in his inventory that was not there at setup.
        static List<DriedFood> WtrFood()
        {
            List<DriedFood> l = new List<DriedFood>();
            foreach (DriedFood d in sWtrSim.Inventory.FindAll<DriedFood>(false)) if (!sWtrOld.Contains(d.ObjectId)) l.Add(d);
            return l;
        }
        // New pieces without a place or an owner: what EA's pedestal forgets.
        static List<DriedFood> WtrLostFood()
        {
            List<DriedFood> l = new List<DriedFood>();
            foreach (DriedFood d in WtrAllFood()) if (d != null && !d.HasBeenDestroyed && !d.InWorld && !d.InInventory && !sWtrOld.Contains(d.ObjectId)) l.Add(d);
            return l;
        }

        static bool WtrQueued(Sim s, InteractionInstance i)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == i) return true;
            return false;
        }

        static object WtrRun(Args a, int part)
        {
            RequireLive();
            string sw = kWtrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WtrUndo(); sWtrSet = true; WtrSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWtrSet; WtrUndo(); return r; }
            if (!sWtrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 65084) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWtrBase = (int[])c.Clone(); WtrTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWtrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWtrWould[part];
            int would = c[ws] - sWtrBase[ws], fixd = c[ws + 1] - sWtrBase[ws + 1], err = c[ws + 2] - sWtrBase[ws + 2];
            bool bug;
            string detail = WtrRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 || sWtrWrong ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WtrSetup(int part, Dictionary<string, object> r)
        {
            List<Sim> no = new List<Sim>();
            if (kWtrSwitch[part] == "pedestalextras") sWtrSim = WtrPlayed();
            else for (sWtrSim = WtrPick(); sWtrSim.HasTrait(TraitNames.LearnedRelicHunter); sWtrSim = WtrPick(no.ToArray())) no.Add(sWtrSim);
            if (kWtrSwitch[part] == "keystonelock")
            {
                sWtrObj = WtrNew<TreasureChest>("treasureChestEgypt");
                Type panel = typeof(TreasureChest).Assembly.GetType("Sims3.Gameplay.Objects.TombObjects.TreasureChestKeystonePanel");
                if (GlobalFunctions.CreateObjectParentedToSlot("keystonePanel", sWtrObj, Slot.ContainmentSlot_0, panel.FullName, new KeystoneMaker.KeystoneInitParams("Star")) == null) throw new McpException("keystonelock_force: no keystone panel");
            }
            if (kWtrSwitch[part] == "pedestalextras")
            {
                sWtrObj = WtrNew<TreasureSpawnPoint>("TreasureSpawnPoint");
                WtrSet(sWtrObj.TreasureComponent, typeof(TreasureComponent), "mRegularTreasureInfoKey", "DriedFoodLots");
                foreach (DriedFood d in WtrAllFood()) sWtrOld.Add(d.ObjectId);
                foreach (DriedFood d in sWtrSim.Inventory.FindAll<DriedFood>(false)) sWtrOld.Add(d.ObjectId);
                r["before"] = sWtrOld.Count;
            }
        }

        static void WtrTrigger(int part, Dictionary<string, object> r)
        {
            Sim s = sWtrSim;
            switch (kWtrSwitch[part])
            {
                case "keystonelock":
                {
                    Type open = typeof(TreasureChest).GetNestedType("OpenWithAnimation", kWtrAll);
                    sWtrInst = WtrMake(open, sWtrObj, s);
                    WtrSet(sWtrInst, open, "IsFromInsertKeystone", true);
                    if (!s.InteractionQueue.Add(sWtrInst)) throw new McpException("keystonelock_force: the queue refused the open step");
                    break;
                }
                case "coinpilecredit":
                {
                    AncientCoinPile p = GlobalFunctions.CreateObjectOutOfWorld("AncientCoinPile") as AncientCoinPile;
                    if (p == null) throw new McpException("coinpilecredit_force: no coin pile (World Adventures is not installed)");
                    int before = s.Household.AncientCoinCount, worth = p.CoinCount;
                    p.GetAcquiredBySim(s);
                    int got = s.Household.AncientCoinCount - before;
                    sWtrBug = got <= 0;
                    sWtrWhat = "a pile of " + worth + " coins gave the household " + got;
                    break;
                }
                case "pedestalextras":
                {
                    ((TreasureSpawnPoint)sWtrObj).SpawnTreasure();
                    GameObject shown = WtrGet(sWtrObj, typeof(TreasureSpawnPoint), "mSpawnedTreasure") as GameObject;
                    if (shown == null) throw new McpException("pedestalextras_force: nothing on the pedestal");
                    if (!s.Inventory.TryToAdd(shown)) throw new McpException("pedestalextras_force: the inventory refused the food");
                    break;
                }
                case "driedfoodtrait":
                {
                    int best = 0, n = 500;
                    string name;
                    for (int i = 0; i < n; i++)
                        foreach (IGameObject o in TreasureComponent.GetTreasureForAdventures(s, "DriedFoodOne", 1, out name, false))
                        {
                            if (o.GetType().Name == "DriedFoodHigh") best++;
                            o.Destroy();
                        }
                    sWtrBug = best > n * 0.325f;  // weights 1, 2, 1: 25% without the trait, 40% with it
                    sWtrWhat = "best dried food without Learned Relic Hunter " + best + " of " + n;
                    break;
                }
                case "hoardernorelic":
                {
                    object stats = s.SimDescription.RelicStats;
                    sWtrFound = (int[])WtrGet(stats, stats.GetType(), "mNumTrashRelicsFoundPerCulture");
                    sWtrFoundWas = (int[])sWtrFound.Clone();
                    for (int i = 0; i < sWtrFound.Length; i++) sWtrFound[i] = 100000;
                    if (!s.SimDescription.RelicStats.IsHistoricalHoarder) throw new McpException("hoardernorelic_force: the NPC is no Historical Hoarder");
                    string name;
                    try
                    {
                        List<IGameObject> l = TreasureComponent.GetTreasureForAdventures(s, "RelicTombLootSmall", 1, out name, false);
                        if (l.Count > 0) { foreach (IGameObject o in l) o.Destroy(); throw new McpException("hoardernorelic_force: this world has relics of its own (use a home town)"); }
                    }
                    catch (NullReferenceException) { sWtrBug = true; }
                    sWtrWhat = "a hoarder's find without a relic ends in a script error " + sWtrBug;
                    break;
                }
            }
        }

        static string WtrRead(int part, out bool bug)
        {
            if (kWtrSwitch[part] == "keystonelock")
            {
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                sWtrBug = c[kWtrWould[part]] > sWtrBase[kWtrWould[part]];
                sWtrWhat = "a locked chest is opened after a failed insert " + sWtrBug;
            }
            else if (kWtrSwitch[part] == "pedestalextras")
            {
                int n = WtrFood().Count;
                sWtrBug = n == 1;
                sWtrWrong = n != 1 && n != 4;
                sWtrWhat = "new dried food in the inventory from a pedestal with four: " + n + (sWtrWrong ? " WRONG, one or four expected" : "") + ", outside the world and in no inventory: " + WtrLostFood().Count;
            }
            bug = sWtrBug;
            return sWtrWhat;
        }

        static void WtrUndo()
        {
            if (sWtrFound != null) for (int i = 0; i < sWtrFound.Length; i++) sWtrFound[i] = sWtrFoundWas[i];
            if (sWtrSim != null && !sWtrSim.HasBeenDestroyed)
            {
                if (sWtrInst != null) sWtrSim.InteractionQueue.CancelAllInteractions();
                if (sWtrObj is TreasureSpawnPoint) { foreach (DriedFood d in WtrFood()) d.Destroy(); foreach (DriedFood d in WtrLostFood()) d.Destroy(); }
            }
            foreach (GameObject g in sWtrMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sWtrMade.Clear();
            sWtrOld.Clear();
            sWtrSim = null; sWtrObj = null; sWtrInst = null; sWtrBug = false; sWtrWrong = false; sWtrWhat = null; sWtrFound = null; sWtrFoundWas = null;
            sWtrSet = false; sWtrBase = null;
        }
    }
}
