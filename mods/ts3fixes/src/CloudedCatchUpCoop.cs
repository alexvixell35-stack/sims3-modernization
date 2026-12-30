using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/403 §1b coop eggs catch-up (feature/coop-eggs-catchup-1210, switch kCloudedCatchUpCoopEggs under cloudedcatchup).
    // The run itself is the generic producer path (CloudedCore.kProducerItems / ProducerCount, CatchUpRun): a non-household coop
    // paged in after N missed 05:00 egg alarms gets min(5, N) AddEggs calls through EA's own callback, once, at the first due moment.
    // Here: counters 6498-6500, the log tail, and the harness ops (a coop placed on the picked lot, coop state in catchupstate).
    // Household / selected Sim / unknown scope: CxRun returns before any fire on the active household's lot and with no active
    // household (unknown scope = household); a household lot never clouds. Those coops are only counted (6500), never changed.
    // Coops are matched by type name: the Store repack (Store Updates 041-051) ships StoreObjectsChickenCoopClassic.dll next to
    // the Sims3StoreObjects copy of Sims3.Store.Objects.ChickenCoopClassic, so typeof() could name the other assembly's type.
    public static partial class Fixes
    {
        const int kCeBatches = 6498, kCeCoops = 6499, kCeExempt = 6500;   // registry fixes-6498
        internal const string kCoopType = "ChickenCoopClassic", kCoopEggsCb = "ChickenCoopClassic.AddEggs";
        // coop OBJD keys (0x319E4F1D, group 0) read from the Store repack's DBPF index; 0xF5B5E also has a group 0x1000000 fix override
        static readonly ulong[] kCoopObjd = { 0xF5B5AuL, 0xF5B5EuL };
        const BindingFlags kCeAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static bool IsCoop(object o)
        {
            for (Type t = o == null ? null : o.GetType(); t != null; t = t.BaseType) if (t.Name == kCoopType) return true;
            return false;
        }

        static int CoopsOn(Lot lot)
        {
            int n = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>()) if (IsCoop(g)) n++;
            return n;
        }

        // CxRun's household / unknown-scope exits: the coops there are left exactly as EA set them; counted only
        static void CeExempt(Lot lot)
        {
            if (!Instantiator.kCloudedCatchUpCoopEggs || lot == null) return;
            try { int n = CoopsOn(lot); if (n > 0) PatchCounters()[kCeExempt] += n; } catch (Exception) { }
        }

        // after CatchUpRun: coops = owners of an allowed AddEggs alarm, batches = AddEggs calls; empty when the lot had no coop
        static string CeTail(int coops, Dictionary<string, int> fired)
        {
            if (coops <= 0) return "";
            int b; fired.TryGetValue(kCoopEggsCb, out b);
            int[] c = PatchCounters();
            c[kCeCoops] += coops; c[kCeBatches] += b;
            return " coops=" + coops + " coop-eggs=" + b;
        }

        static FieldInfo CeField(Type t, string name)
        {
            for (; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, kCeAll | BindingFlags.DeclaredOnly); if (f != null) return f; }
            return null;
        }

        // harness state: eggs = uncollected batches (mHasEggs, then 1 + mNumEggHarvestsSkipped), chicks = coops with chicks
        static string CeState(Lot lot)
        {
            int coops = 0, eggs = 0, chicks = 0;
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (!IsCoop(g)) continue;
                coops++;
                Type t = g.GetType();
                FieldInfo has = CeField(t, "mHasEggs"), skip = CeField(t, "mNumEggHarvestsSkipped"), ch = CeField(t, "mHasChicks");
                if (has != null && (bool)has.GetValue(g)) eggs += 1 + (skip != null ? (int)skip.GetValue(g) : 0);
                if (ch != null && (bool)ch.GetValue(g)) chicks++;
            }
            return " coops=" + coops + " eggs=" + eggs + " chicks=" + chicks;
        }

        // harness op catchupcoop: no shipped world has a coop, so the repro places one (Store OBJD) on the picked non-household lot
        // while it is paged in. OnStartup ran out of world (alarms on AlarmManager.Global); EA's RestartAlarms after AddToWorld moves
        // them to the lot's manager, as a coop bought on that lot would have them.
        static string CePlace()
        {
            Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string head = "clouded-catchup: coop lot=" + (l == null ? "none" : "0x" + sCxPick.ToString("X16"));
            if (l == null) { DiagLine(head); return head; }
            if (l.Household != null && l.Household == Household.ActiveHousehold) { DiagLine(head + " household"); return head + " household"; }
            GameObject o = null;
            string key = "none";
            foreach (ulong inst in kCoopObjd)
            {
                try { o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(inst, 0x319E4F1Du, 0u)) as GameObject; } catch (Exception) { o = null; }
                if (o != null) { key = "0x" + inst.ToString("X"); break; }
            }
            string r;
            if (o == null) r = head + " created=none (Store coop package not installed)";
            else if (!IsCoop(o)) { r = head + " created=" + o.GetType().FullName + " not-a-coop"; o.Destroy(); }
            else
            {
                try
                {
                    Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                    bool placed = GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == l;
                    if (placed)
                    {
                        o.SetPosition(pos); o.SetForward(fwd); o.AddToWorld();
                        MethodInfo ra = o.GetType().GetMethod("RestartAlarms", kCeAll, null, Type.EmptyTypes, null);
                        if (ra != null) ra.Invoke(o, null);
                    }
                    else o.Destroy();
                    r = head + " key=" + key + " asm=" + o.GetType().Assembly.GetName().Name + " placed=" + (placed && o.LotCurrent == l)
                        + " alarms=" + CxItemAlarms(l, "coopeggs") + CeState(l);
                }
                catch (Exception x) { r = head + " key=" + key + " threw " + x.GetType().Name; }
            }
            DiagLine(r);
            return r;
        }

        // harness op catchupplace:<item> (docs/403 §4.8 generic families): no shipped world holds these objects on a non-household lot, so the
        // repro buys one from the catalog onto the picked lot (refused on a household lot) and arms EA's own callback by hand as an
        // AlwaysPersisted alarm (the alarm carry keeps it over the re-cloud); sunflower and junkpile keep the one EA arms itself. Test-only: only a harness step reaches it.
        static readonly string[][] kCpHints = {
            new string[] { "junkpile", "junkpile" }, new string[] { "sunflower", "sunflower" }, new string[] { "tiberium", "tiberium" },
            new string[] { "terrariumdirt", "terrarium" }, new string[] { "chocolatespoil", "chocolate" }, new string[] { "icecreamspoil", "icecream", "ice cream" },
            new string[] { "dishwasher", "dishwasher" }, new string[] { "clothesline", "clothesline", "clothes line" },
        };

        static string CpCallbackKey(string item)
        {
            foreach (object[] row in CloudedCore.kEndStateItems) if ((string)row[0] == item) return (string)row[2];
            foreach (object[] row in CloudedCore.kProducerItems) if ((string)row[0] == item) return (string)row[2];
            return null;
        }

        // harness op catchupalarms:<item>, read-only: the item's alarms on the picked lot's own manager
        static string CpAlarms(string item)
        {
            Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string r = "clouded-catchup: alarms item=" + item + " lot=" + (l == null ? "none" : "0x" + sCxPick.ToString("X16") + " alarms=" + CxItemAlarms(l, item));
            DiagLine(r);
            return r;
        }

        // harness op catchupend:dishwasher|terrariumdirt, read-only: what the callback leaves behind on the picked lot's objects.
        // EA 1.69 IL: DishwasherFinishedCallback resets mRunCycleHandler; OnIncreaseDirtiness lowers DirtyLevel only with a pet inside.
        static string CpEnd(string item)
        {
            Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string r = "clouded-catchup: end item=" + item + " lot=" + (l == null ? "none" : "0x" + sCxPick.ToString("X16"));
            try
            {
                if (l != null && item == "dishwasher")
                {
                    int found = 0, running = 0;
                    foreach (Dishwasher d in l.GetObjects<Dishwasher>())
                    {
                        found++;
                        if (!CpRunCycle().GetValue(d).Equals(AlarmHandle.kInvalidHandle)) running++;
                    }
                    r += " found=" + found + " running=" + running;
                }
                else if (l != null && item == "terrariumdirt")
                {
                    int found = 0, pet = 0, dirty = 0;
                    foreach (MinorPetTerrarium t in l.GetObjects<MinorPetTerrarium>())
                    {
                        found++;
                        if (t.Inventory == null || t.Inventory.FindAll<MinorPet>(false).Count == 0) continue;
                        pet++;
                        if (t.Cleanable != null && t.Cleanable.DirtyLevel < 0f) dirty++;
                    }
                    r += " found=" + found + " pet=" + pet + " dirty=" + dirty;
                }
            }
            catch (Exception x) { r += " threw " + x.GetType().Name; }
            DiagLine(r);
            return r;
        }

        static FieldInfo CpRunCycle() { return typeof(Dishwasher).GetField("mRunCycleHandler", kCeAll); }

        static ulong sCxNpcPick;   // the one inhabited NPC home catchupplace may stock (harness only)
        static readonly Dictionary<string, string> sCpMarks = new Dictionary<string, string>();

        static bool CpNpcHome(Lot l)
        {
            Household a = Household.ActiveHousehold, h = l == null ? null : l.Household;
            if (a == null || h == null) return false;
            int members = 0, players = 0;
            foreach (SimDescription d in h.AllSimDescriptions) { members++; if (d == null || IsPlayerDesc(d)) players++; }
            return GenericCatchUpCore.NpcHome(true, !l.IsWorldLot && l.LotType == LotType.Residential, true, h == a || a.LotHome == l, l == LotManager.ActiveLot,
                PlumbBob.SelectedActor != null && PlumbBob.SelectedActor.LotCurrent == l, h.IsSpecialHousehold, members, players);
        }

        // harness op catchuppick-npc: picks only. Lowest-id inhabited NPC home a re-cloud accepts now (homes are never born, so not from the marks)
        static string CpPickNpc()
        {
            List<ulong> ids = new List<ulong>();
            foreach (Lot l in LotManager.AllLots) if (l != null) ids.Add(l.LotId);
            ids.Sort();
            sCxPick = sCxNpcPick = 0;
            int homes = 0;
            foreach (ulong id in ids)
            {
                Lot l = LotManager.GetLot(id);
                try
                {
                    if (!CpNpcHome(l) || CbIndex(id) >= 0) continue;
                    homes++;
                    if (RcHomeRefusal(l, Household.ActiveHousehold) != null) continue;
                }
                catch (Exception) { continue; }
                sCxPick = sCxNpcPick = id;
                break;
            }
            string r = "clouded-catchup: pick lot=" + (sCxPick == 0 ? "none" : "0x" + sCxPick.ToString("X16")) + " npc=1 homes=" + homes;
            DiagLine(r);
            return r;
        }

        // harness op catchupcontrol:<hh|pick>[:mark], read-only. mark keeps the lot's object counts; a later call answers same=1|0 against them.
        static string CpControl(string arg)
        {
            bool mark = arg.EndsWith(":mark");
            string who = mark ? arg.Substring(0, arg.Length - 5) : arg;
            Household a = Household.ActiveHousehold;
            Lot l = who == "hh" ? (a == null ? null : a.LotHome) : who == "pick" && sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string r = "clouded-catchup: control who=" + who + " lot=" + (l == null ? "none" : "0x" + l.LotId.ToString("X16")) + " mode=" + (mark ? "mark" : "read");
            if (l != null)
            {
                bool clouded = CbIndex(l.LotId) >= 0;
                r += " clouded=" + clouded;
                if (!clouded)
                {
                    try
                    {
                        int dw = 0, running = 0, tr = 0, dirty = 0;
                        foreach (Dishwasher d in l.GetObjects<Dishwasher>()) { dw++; if (!CpRunCycle().GetValue(d).Equals(AlarmHandle.kInvalidHandle)) running++; }
                        foreach (MinorPetTerrarium t in l.GetObjects<MinorPetTerrarium>()) { tr++; if (t.Cleanable != null && t.Cleanable.DirtyLevel < 0f) dirty++; }
                        string facts = l.GetObjects<Sims3.Gameplay.Objects.Gardening.Plant>().Length + "/" + dw + "/" + tr;
                        string key = who + l.LotId.ToString("X16"), was;
                        if (mark) sCpMarks[key] = facts;
                        r += " same=" + (sCpMarks.TryGetValue(key, out was) ? (was == facts ? "1" : "0") : "none")
                            + " plants/dishwashers/terrariums=" + facts + " running=" + running + " dirty=" + dirty
                            + " alarms=junkpile:" + CxItemAlarms(l, "junkpile") + ",dishwasher:" + CxItemAlarms(l, "dishwasher") + ",terrariumdirt:" + CxItemAlarms(l, "terrariumdirt");
                    }
                    catch (Exception x) { r += " threw " + x.GetType().Name; }
                }
            }
            DiagLine(r);
            return r;
        }

        static string CpPlace(string item)
        {
            Lot l = sCxPick != 0 ? LotManager.GetLot(sCxPick) : null;
            string head = "clouded-catchup: place item=" + item + " lot=" + (l == null ? "none" : "0x" + sCxPick.ToString("X16"));
            string key = CpCallbackKey(item), r;
            string[] hints = null;
            foreach (string[] h in kCpHints) if (h[0] == item) hints = h;
            if (l == null || key == null || hints == null) r = head + " refused no-lot-or-item";
            else if ((l.Household != null && !(l.LotId == sCxNpcPick && CpNpcHome(l))) || TlHousehold(l) || l == LotManager.ActiveLot
                || (PlumbBob.SelectedActor == null || PlumbBob.SelectedActor.LotCurrent == l)) r = head + " household";   // household, selected-Sim and unknown scope: never touched
            else
            {
                string tn = key.Substring(0, key.IndexOf('.')), mn = key.Substring(key.IndexOf('.') + 1);
                GameObject o = null;
                int tried = 0;
                string made = "none";
                try
                {
                    // all buy categories: junk piles are debug-only (bit 30)
                    foreach (object po in UserToolUtils.GetObjectProductListFiltered(uint.MaxValue, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
                    {
                        BuildBuyProduct p = po as BuildBuyProduct;
                        string n = p == null ? null : ((p.ObjectInstanceName ?? "") + " " + (p.CatalogName ?? "")).ToLowerInvariant();
                        if (n == null) continue;
                        bool hit = false;
                        for (int i = 1; i < hints.Length; i++) if (n.IndexOf(hints[i]) >= 0) hit = true;
                        if (!hit || ++tried > 12) { if (tried > 12) break; continue; }
                        GameObject c = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                        if (c == null) continue;
                        made = c.GetType().Name;
                        bool isType = false;
                        for (Type t = c.GetType(); t != null; t = t.BaseType) if (t.Name == tn) isType = true;
                        if (isType) { o = c; break; }
                        c.Destroy();
                    }
                }
                catch (Exception x) { r = head + " threw " + x.GetType().Name; DiagLine(r); return r; }
                if (o == null) r = head + " created=none tried=" + tried + " last=" + made;
                else
                {
                    try
                    {
                        Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                        bool placed = GlobalFunctions.FindGoodLocationNearby(o, ref pos, ref fwd) && LotManager.GetLotAtPoint(pos) == l;
                        MethodInfo m = null;
                        for (Type t = o.GetType(); t != null && m == null; t = t.BaseType) m = t.GetMethod(mn, kCeAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                        // docs/handoff/clouding-b2-producers-1219.md: EA arms these two itself in OnCreation and moves the alarm to the lot; a second one would fake the count
                        bool eaArmed = item == "sunflower" || item == "junkpile";
                        string armed = "False";
                        if (placed)
                        {
                            o.SetPosition(pos); o.SetForward(fwd); o.AddToWorld();
                            MinorPetTerrarium tank = item == "terrariumdirt" ? o as MinorPetTerrarium : null;
                            if (tank != null)
                            {
                                // as EA's DebugImmediateStock: an empty terrarium never gets dirty
                                IGameObject pet = MinorPet.Make(MinorPetSpecies.LizardAnole, true, false);
                                if (pet != null && !tank.Inventory.TryToAdd(pet)) pet.Destroy();
                            }
                            if (eaArmed) armed = "ea";   // read later with catchupalarms:<item>, once the lot change is handled
                            else if (m != null)
                            {
                                AlarmTimerCallback cb = (AlarmTimerCallback)Fixes.Bind(typeof(AlarmTimerCallback), o, m);
                                // 8 h: must not fire before the re-cloud is out
                                if (item == "terrariumdirt") o.AddAlarmRepeating(8f, TimeUnit.Hours, cb, 1f, TimeUnit.Hours, "ts3fixes catchupplace", AlarmType.AlwaysPersisted);
                                else
                                {
                                    AlarmHandle h = o.AddAlarm(8f, TimeUnit.Hours, cb, "ts3fixes catchupplace", AlarmType.AlwaysPersisted);
                                    if (o is Dishwasher) CpRunCycle().SetValue(o, h);
                                }
                                armed = "True";
                            }
                        }
                        else o.Destroy();
                        r = head + " created=" + o.GetType().Name + " placed=" + (placed && o.LotCurrent == l) + " armed=" + armed + " alarms=" + CxItemAlarms(l, item);
                    }
                    catch (Exception x) { r = head + " created=" + o.GetType().Name + " threw " + x.GetType().Name; }
                }
            }
            DiagLine(r);
            return r;
        }
    }
}
