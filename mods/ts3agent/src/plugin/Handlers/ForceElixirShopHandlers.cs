using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/6803 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   shopstockorphan_force: EA's elixir shop makes its stock, the list is emptied as a load does, and the shop is opened again.
    //                          BROKEN = the first stock's objects are still there.
    //   potionfeecut_force:    ten elixirs of the active Sim, who has done the money challenge, in EA's daily sale. BROKEN = the fee is
    //                          nearer to 102% of the plain fee than to 85%.
    //   gathererrocks_force:   a household Sim analyzes one space rock without Gatherer (control: value and notice as EA has them, nothing
    //                          counted) and one with it. BROKEN = value and notice both lack EA's factor; FIXED = both have it.
    // undo takes the skill numbers, the money, the trait and the objects back and closes the notices of the repro.
    public static partial class Handlers
    {
        static readonly string[] kEsfSwitch = { "shopstockorphan", "potionfeecut", "gathererrocks" };
        const int kEsfFirst = 57060;  // would / fixed / errors, three slots a switch
        const BindingFlags kEsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void EsfVoid();

        static void RegisterForceElixirShop()
        {
            Dispatcher.Register("shopstockorphan_force", delegate (Args a) { return ForceEsf(a, 0); });
            Dispatcher.Register("potionfeecut_force", delegate (Args a) { return ForceEsf(a, 1); });
            Dispatcher.Register("gathererrocks_force", delegate (Args a) { return ForceEsf(a, 2); });
            Dispatcher.Register("shopstock_saveload", ShopStockSaveLoad);
        }

        static Sim sEsfSim;
        static List<GameObject> sEsfMade;
        static object sEsfConsigned;
        static Dictionary<FieldInfo, object> sEsfSkill;
        static bool sEsfNewSkill, sEsfBroken, sEsfOk;
        static int sEsfFunds, sEsfAnalyzed, sEsfControlCounted;
        static Rock sEsfRock, sEsfControl;
        static EsfReading sEsfRockRead, sEsfControlRead;
        static Dictionary<object, int> sEsfTypes;
        static List<StyledNotification> sEsfSeen;
        static string sEsfFail;
        delegate bool EsfAnalyzeFn(Sim s);
        static Trait sEsfGiven, sEsfRemoved;
        static string sEsfDetail;
        static int[] sEsfBase;

        static int[] EsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 57068) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo EsfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kEsfAll);
            if (f == null) throw new McpException("force: " + t.Name + "." + name + " not found");
            return f;
        }

        static List<GameObject> EsfStock()
        {
            List<GameObject> r = new List<GameObject>();
            IList list = EsfField(typeof(PotionShopConsignmentRegister), "mObjectsForSale").GetValue(null) as IList;
            if (list != null) foreach (object e in list) { GameObject g = EsfField(e.GetType(), "mObject").GetValue(e) as GameObject; if (g != null) r.Add(g); }
            return r;
        }

        static void EsfDestroy(List<GameObject> l) { if (l != null) foreach (GameObject g in l) if (g != null && !g.HasBeenDestroyed) g.Destroy(); }

        static void EsfSetup(int part)
        {
            if (part == 0)
            {
                EsfDestroy(EsfStock());  // real stock of this session: EA makes new stock at the next use
                EsfField(typeof(PotionShopConsignmentRegister), "mObjectsForSale").SetValue(null, null);
                sEsfSim = Sim.ActiveActor;
                return;
            }
            if (part == 1)
            {
                Sim me = Sim.ActiveActor;
                sEsfSim = me;
                sEsfNewSkill = !me.SkillManager.HasElement(SkillNames.Consignment);
                Consignment k = me.SkillManager.AddElement(SkillNames.Consignment) as Consignment;
                if (k == null) throw new McpException("potionfeecut_force: no Consignment skill");
                sEsfSkill = new Dictionary<FieldInfo, object>();
                foreach (FieldInfo f in typeof(Consignment).GetFields(kEsfAll | BindingFlags.DeclaredOnly)) if (!f.IsStatic && f.FieldType.IsPrimitive) sEsfSkill[f] = f.GetValue(k);
                EsfField(typeof(Consignment), "mTotalAmountOfMoneyMade").SetValue(k, 1000000);
                if (!k.OppMoneyMadeLifetimeOpportunityCompleted) throw new McpException("potionfeecut_force: the money challenge is not done with 1000000 made");
                sEsfFunds = me.FamilyFunds;
                FieldInfo all = EsfField(typeof(PotionShopConsignmentRegister), "sConsignedObjects");
                sEsfConsigned = all.GetValue(null);
                all.SetValue(null, Activator.CreateInstance(all.FieldType));
                MethodInfo m = typeof(PotionShopConsignmentRegister).GetMethod("OnConsignedItem", kEsfAll);
                if (m == null) throw new McpException("potionfeecut_force: OnConsignedItem not found");
                sEsfMade = new List<GameObject>();
                for (int i = 0; i < 10; i++)
                {
                    AlchemyPotion p = AlchemyPotion.CreateARandomPotion(false, me.SimDescription.SimDescriptionId);
                    if (p == null) throw new McpException("potionfeecut_force: EA made no elixir (Supernatural not installed?)");
                    sEsfMade.Add(p);
                    m.Invoke(null, new object[] { me, p });
                }
                return;
            }
            // EA shows the notice only for a Sim of the played household
            if (Household.ActiveHousehold != null)
                foreach (Sim s in Household.ActiveHousehold.AllActors)
                    if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.IsSleeping && s.Inventory != null
                        && s.Posture == s.Standing && s.SkillManager != null && s.TraitManager != null && !s.TraitManager.HasElement(TraitNames.GathererTrait)) { sEsfSim = s; break; }
            if (sEsfSim == null) throw new McpException("gathererrocks_force: no standing adult without Gatherer in the household");
            Collecting col = sEsfSim.SkillManager.GetElement(SkillNames.Collecting) as Collecting;
            if (col != null)
            {
                sEsfAnalyzed = (int)EsfField(typeof(Collecting), "mAnalyzeSpaceRocks").GetValue(col);
                sEsfTypes = new Dictionary<object, int>();
                foreach (DictionaryEntry e in (IDictionary)EsfField(typeof(Collecting), "mRockData").GetValue(col)) sEsfTypes[e.Key] = (int)EsfField(e.Value.GetType(), "count").GetValue(e.Value);
            }
            sEsfNewSkill = col == null;
            sEsfControl = EsfNewRock();
            sEsfRock = EsfNewRock();
        }

        static Rock EsfNewRock()
        {
            string name = null;
            foreach (Rock.RockName n in Rock.RockNames) if (n.Multiplier >= 1f) { name = n.Name; break; }
            Rock k = GlobalFunctions.CreateObjectOutOfWorld("MeteorMedium", ProductVersion.BaseGame, null, new Rock.RockInitParameters(name, RockGemMetal.SpaceRockSmall)) as Rock;
            if (k == null) throw new McpException("gathererrocks_force: EA made no space rock");
            if (!sEsfSim.Inventory.TryToAdd(k)) { if (!k.HasBeenDestroyed) k.Destroy(); throw new McpException("gathererrocks_force: no space rock in the inventory"); }
            return k;
        }

        static void EsfGiveGatherer()
        {
            SimDescription d = sEsfSim.SimDescription;
            Trait t = TraitManager.GetTraitFromDictionary(TraitNames.GathererTrait);
            if (!d.TraitManager.CanAddTrait((ulong)TraitNames.GathererTrait))
                foreach (Trait x in new List<Trait>(d.TraitManager.List))
                {
                    if (!x.IsVisible || x.IsReward) continue;
                    d.RemoveTrait(x);
                    if (d.TraitManager.CanAddTrait((ulong)TraitNames.GathererTrait)) { sEsfRemoved = x; break; }
                    d.AddTrait(x);
                }
            if (t == null || !d.AddTrait(t)) throw new McpException("the Sim cannot take Gatherer");
            sEsfGiven = t;
        }

        // The notices in the corner, by EA's own lists
        static List<StyledNotification> EsfNotices()
        {
            List<StyledNotification> r = new List<StyledNotification>();
            if (NotificationManager.Instance == null) return r;
            IDictionary all = (IDictionary)EsfField(typeof(NotificationManager), "mNotifications").GetValue(NotificationManager.Instance);
            foreach (object list in all.Values) foreach (object n in (IEnumerable)list) if (n is StyledNotification) r.Add((StyledNotification)n);
            return r;
        }

        static StyledNotification.Format EsfFormat(StyledNotification n) { return (StyledNotification.Format)EsfField(typeof(StyledNotification), "mFormat").GetValue(n); }

        // What one analysis left: the rock's value and the number in EA's notice (-1: no notice with EA's text for this rarity)
        class EsfReading { public int Plain, Times, Value, Notice = -1; public string Word, Text; }

        static string EsfText(string word, string type, int number)
        {
            return Sims3.Gameplay.Utilities.Localization.LocalizeString("Gameplay/Objects/Spawners/Rock/Analyze:" + word, Sims3.Gameplay.Utilities.Localization.LocalizeString(type), number);
        }

        // EA's own body: animation, type, value and notice; then the notice is read back in the same step
        static EsfReading EsfAnalyze(Sim by, Rock k, bool gatherer)
        {
            MethodInfo m = typeof(Rock).GetMethod("AnalyzeMe", kEsfAll, null, new Type[] { typeof(Sim) }, null);
            if (m == null) throw new McpException("Rock.AnalyzeMe not found");
            EsfAnalyzeFn analyze = (EsfAnalyzeFn)Delegate.CreateDelegate(typeof(EsfAnalyzeFn), k, m);  // bind-ok: EA's concrete, non-generic method on an instance of its own class
            List<StyledNotification> before = EsfNotices();
            int cost = k.Cost;
            analyze(by);
            EsfReading r = new EsfReading();
            float factor = TraitTuning.GathererTraitSpaceRocksAnalyzeBetter, type = Rock.RockNames[(int)EsfField(typeof(Rock), "mRockIndex").GetValue(k)].Multiplier;
            r.Plain = (int)(cost * type);
            r.Times = (int)((int)(cost * factor) * type);
            r.Value = k.Value;  // what the tooltip and every later text read
            float rarity = gatherer ? type * factor : type;  // EA picks the text by this
            r.Word = rarity < (float)EsfField(typeof(Rock), "kCommonThreshold").GetValue(null) ? "TNSCommon" : rarity < (float)EsfField(typeof(Rock), "kUncommonThreshold").GetValue(null) ? "TNS"
                : rarity < (float)EsfField(typeof(Rock), "kRareThreshold").GetValue(null) ? "TNSUncommon" : "TNSRare";
            string plain = EsfText(r.Word, k.KeyName, r.Plain), times = EsfText(r.Word, k.KeyName, r.Times);
            foreach (StyledNotification n in EsfNotices())
            {
                if (before.Contains(n)) continue;
                string text = EsfFormat(n).mText;
                if (EsfFormat(n).mStyle == StyledNotification.NotificationStyle.kSimTalking) r.Text = text;
                if (text == plain) r.Notice = r.Plain; else if (text == times) r.Notice = r.Times;
            }
            return r;
        }

        // In a task, because the analysis plays an animation. First without the trait (control), then with it.
        static void EsfRocks(Sim by)
        {
            try
            {
                EsfReading r = EsfAnalyze(by, sEsfControl, false);
                if (sEsfSim != by) return;  // undone meanwhile
                sEsfControlRead = r;
                int[] c = EsfCounters();
                sEsfControlCounted = c[57066] - sEsfBase[57066] + c[57067] - sEsfBase[57067] + c[57068] - sEsfBase[57068];
                EsfGiveGatherer();
                r = EsfAnalyze(by, sEsfRock, true);
                if (sEsfSim == by) sEsfRockRead = r;
            }
            catch (ResetException) { if (sEsfSim == by) sEsfFail = "the Sim was reset"; throw; }
            catch (Exception e) { if (sEsfSim == by) sEsfFail = e.GetType().Name + ": " + e.Message; }
        }

        static string EsfSay(EsfReading r)
        {
            return "notice says " + (r.Notice < 0 ? "no known number (" + (r.Text ?? "no notice") + ")" : r.Notice.ToString()) + " in EA's text " + r.Word + ", value " + r.Value + ", EA's value without the factor " + r.Plain;
        }

        static void EsfTrigger(int part)
        {
            if (part == 0)
            {
                PotionShopConsignmentRegister shop = new PotionShopConsignmentRegister();
                shop.ItemDictionary(sEsfSim);
                sEsfMade = EsfStock();
                if (sEsfMade.Count == 0) throw new McpException("shopstockorphan_force: EA's shop made no stock");
                EsfField(typeof(PotionShopConsignmentRegister), "mObjectsForSale").SetValue(null, null);  // the static is not saved: null after a load
                shop.ItemDictionary(sEsfSim);
                int left = 0;
                foreach (GameObject g in sEsfMade) if (!g.HasBeenDestroyed) left++;
                sEsfBroken = left == sEsfMade.Count; sEsfOk = left == 0;
                sEsfDetail = "stock objects before the load " + sEsfMade.Count + ", still there after the shop is used again " + left;
                return;
            }
            if (part == 1)
            {
                Consignment k = sEsfSim.SkillManager.GetElement(SkillNames.Consignment) as Consignment;
                FieldInfo made = EsfField(typeof(Consignment), "mTotalAmountOfMoneyMade");
                object curve = EsfField(typeof(PotionShopConsignmentRegister), "sReputationVsStoreFeeCurve").GetValue(null);
                MethodInfo daily = typeof(PotionShopConsignmentRegister).GetMethod("OnDailyAlarm", kEsfAll);
                if (daily == null) throw new McpException("potionfeecut_force: OnDailyAlarm not found");
                EsfVoid run = (EsfVoid)Delegate.CreateDelegate(typeof(EsfVoid), daily);
                for (int day = 0; day < 4; day++)
                {
                    int m0 = (int)made.GetValue(k), f0 = sEsfSim.FamilyFunds;
                    run();
                    int sold = (int)made.GetValue(k) - m0, fee = sold - (sEsfSim.FamilyFunds - f0);
                    float plain = sold * ((Sims3.Gameplay.Utilities.Curve)curve).Fx(k.Reputation);
                    if (sold <= 0 || plain < 10f) continue;  // chance: nothing sold on this day
                    int percent = (int)Math.Round(fee * 100f / plain);
                    sEsfBroken = percent > 95; sEsfOk = percent < 90;
                    sEsfDetail = "sold for " + sold + ", fee " + fee + ", in percent of the plain fee " + percent;
                    return;
                }
                throw new McpException("potionfeecut_force: nothing sold in four sales (chance); run it again");
            }
            // EA's own body and not the order: the ordered Analyze did not get there in a minute (runs r22-q2, r22-asn6)
            sEsfSeen = EsfNotices();
            Sim by = sEsfSim;
            Simulator.AddObject(new Sims3.UI.OneShotFunctionTask(delegate { EsfRocks(by); }));
        }

        // shopstock_saveload {op}: the three things the save must keep and the stock it need not, for a real save and reload.
        //   make:   EA's shop makes its stock; then the active Sim gets one elixir in the inventory, one elixir is put on the lot and one is
        //           consigned (EA's OnConsignedItem). Reports the counts; the elixirs are made by hand, as a Sim's play would leave them.
        //   use:    a shop is used again (new PotionShopConsignmentRegister().ItemDictionary), as the first use after a load.
        //   census: the elixirs by place: in the active Sim's inventory, in the world, consigned (the saved static), the other ones.
        static object ShopStockSaveLoad(Args args)
        {
            RequireLive();
            string op = args.Str("op", "census");
            Sim me = Sim.ActiveActor;
            if (me == null) throw new McpException("shopstock_saveload: no active Sim");
            Dictionary<string, object> r = Util.Obj();
            if (op == "make")
            {
                new PotionShopConsignmentRegister().ItemDictionary(me);
                r["stock"] = EsfStock().Count;
                AlchemyPotion inv = AlchemyPotion.CreateARandomPotion(false, me.SimDescription.SimDescriptionId);
                AlchemyPotion lot = AlchemyPotion.CreateARandomPotion(false, me.SimDescription.SimDescriptionId);
                AlchemyPotion con = AlchemyPotion.CreateARandomPotion(false, me.SimDescription.SimDescriptionId);
                if (inv == null || lot == null || con == null) throw new McpException("shopstock_saveload: EA made no elixir (Supernatural not installed?)");
                if (!me.Inventory.TryToAdd(inv)) throw new McpException("shopstock_saveload: no room in the inventory");
                lot.AddToWorld();
                lot.SetPosition(me.Position + new Vector3(1.5f, 0f, 0f));
                MethodInfo m = typeof(PotionShopConsignmentRegister).GetMethod("OnConsignedItem", kEsfAll);
                if (m == null) throw new McpException("shopstock_saveload: OnConsignedItem not found");
                m.Invoke(null, new object[] { me, con });
                r["made"] = "inventory, lot, consigned";
            }
            else if (op == "use") { new PotionShopConsignmentRegister().ItemDictionary(me); r["stock"] = EsfStock().Count; }
            else if (op != "census") throw new McpException("shopstock_saveload: op make|use|census");
            int inInv = 0, inWorld = 0, other = 0, consigned = 0;
            Dictionary<object, bool> held = new Dictionary<object, bool>();
            IDictionary all = EsfField(typeof(PotionShopConsignmentRegister), "sConsignedObjects").GetValue(null) as IDictionary;
            if (all != null)
                foreach (object list in all.Values)
                    foreach (object e in (IEnumerable)list)
                    {
                        object g = EsfField(e.GetType(), "mObject").GetValue(e);
                        if (g != null) held[g] = true;
                        consigned++;
                    }
            foreach (GameObject g in EsfStock()) held[g] = true;  // the live stock of the shop
            foreach (AlchemyPotion p in Sims3.Gameplay.Queries.GetObjects<AlchemyPotion>())
            {
                if (p == null || p.HasBeenDestroyed) continue;
                if (p.InWorld) inWorld++; else if (p.InInventory) inInv++; else if (!held.ContainsKey(p)) other++;
            }
            r["elixirs_in_inventories"] = inInv; r["elixirs_in_world"] = inWorld; r["elixirs_nowhere"] = other; r["consigned"] = consigned;
            r["stock_list"] = EsfStock().Count;
            r["line"] = "shopstock_saveload " + op + " (switch " + (ModOn("shopstockorphan") == true ? "on" : "off") + "): elixirs in inventories " + inInv + ", in world " + inWorld + ", nowhere (leftover stock, not the live stock) " + other + ", consigned (all Sims) " + consigned + ", live stock list " + EsfStock().Count;
            return r;
        }

        static object ForceEsf(Args args, int part)
        {
            RequireLive();
            string sw = kEsfSwitch[part], op = args.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sEsfSim != null; EsfUndo(); return r; }
            if (op == "setup")
            {
                EsfUndo();
                try { EsfSetup(part); } catch (Exception) { EsfUndo(); throw; }
                if (sEsfSim == null) throw new McpException(sw + "_force: no active Sim");
                r["sim"] = sEsfSim.FullName;
                return r;
            }
            if (sEsfSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sEsfBase = (int[])EsfCounters().Clone();
                EsfTrigger(part);
                r["triggered"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sEsfBase == null) throw new McpException(sw + "_force: run op trigger first");
            if (part == 2)
            {
                if (sEsfFail != null) throw new McpException(sw + "_force: setup: " + sEsfFail);
                if (sEsfRockRead == null) throw new McpException(sw + "_force: setup: the rocks are not analyzed yet");
                EsfReading k = sEsfRockRead, w = sEsfControlRead;
                bool control = w.Plain > 0 && w.Value == w.Plain && w.Notice == w.Plain && sEsfControlCounted == 0;
                sEsfBroken = control && k.Plain > 0 && k.Value == k.Plain && k.Notice == k.Plain;
                sEsfOk = control && k.Times > k.Plain && k.Value == k.Times && k.Notice == k.Times;
                sEsfDetail = "Gatherer: " + EsfSay(k) + ", with it " + k.Times + "; no trait: " + EsfSay(w) + ", counted " + sEsfControlCounted + "; " + (control ? "controls ok" : "control failed");
            }
            int[] c = EsfCounters();
            int ws = kEsfFirst + part * 3;
            int would = c[ws] - sEsfBase[ws], fixd = c[ws + 1] - sEsfBase[ws + 1], err = c[ws + 2] - sEsfBase[ws + 2];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sEsfBroken ? "BROKEN" : fixd > 0 && would == 0 && sEsfOk ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sEsfDetail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void EsfUndo()
        {
            Sim s = sEsfSim;
            if (sEsfConsigned != null) EsfField(typeof(PotionShopConsignmentRegister), "sConsignedObjects").SetValue(null, sEsfConsigned);
            else if (sEsfMade != null) { EsfDestroy(EsfStock()); EsfField(typeof(PotionShopConsignmentRegister), "mObjectsForSale").SetValue(null, null); }
            EsfDestroy(sEsfMade);
            if (sEsfSeen != null && s != null)
                foreach (StyledNotification n in EsfNotices())
                    if (!sEsfSeen.Contains(n) && EsfFormat(n).mObject1 == s.ObjectId) NotificationManager.Instance.Remove(n);
            if (s != null && !s.HasBeenDestroyed)
            {
                if (sEsfControl != null)
                {
                    Collecting col = s.SkillManager.GetElement(SkillNames.Collecting) as Collecting;
                    if (sEsfNewSkill) { if (col != null) s.SkillManager.RemoveElement(SkillNames.Collecting); }
                    else if (col != null && sEsfTypes != null)
                    {
                        EsfField(typeof(Collecting), "mAnalyzeSpaceRocks").SetValue(col, sEsfAnalyzed);
                        IDictionary types = (IDictionary)EsfField(typeof(Collecting), "mRockData").GetValue(col);
                        foreach (object type in new ArrayList(types.Keys))
                            if (sEsfTypes.ContainsKey(type)) EsfField(types[type].GetType(), "count").SetValue(types[type], sEsfTypes[type]); else types.Remove(type);
                    }
                }
                if (sEsfSkill != null)
                {
                    Skill k = s.SkillManager.GetElement(SkillNames.Consignment);
                    if (k != null) foreach (KeyValuePair<FieldInfo, object> f in sEsfSkill) f.Key.SetValue(k, f.Value);
                    if (sEsfNewSkill) s.SkillManager.RemoveElement(SkillNames.Consignment);
                    s.ModifyFunds(sEsfFunds - s.FamilyFunds);
                }
                if (sEsfGiven != null && s.TraitManager.HasElement(sEsfGiven.Guid)) s.SimDescription.RemoveTrait(sEsfGiven);
                if (sEsfRemoved != null) s.SimDescription.AddTrait(sEsfRemoved);
            }
            if (sEsfRock != null && !sEsfRock.HasBeenDestroyed) sEsfRock.Destroy();
            if (sEsfControl != null && !sEsfControl.HasBeenDestroyed) sEsfControl.Destroy();
            sEsfSim = null; sEsfMade = null; sEsfConsigned = null; sEsfSkill = null; sEsfNewSkill = false; sEsfBroken = false; sEsfOk = false;
            sEsfFunds = 0; sEsfAnalyzed = 0; sEsfControlCounted = 0; sEsfRock = null; sEsfControl = null; sEsfRockRead = null; sEsfControlRead = null; sEsfTypes = null; sEsfSeen = null; sEsfFail = null; sEsfGiven = null; sEsfRemoved = null; sEsfDetail = null; sEsfBase = null;
        }
    }
}
