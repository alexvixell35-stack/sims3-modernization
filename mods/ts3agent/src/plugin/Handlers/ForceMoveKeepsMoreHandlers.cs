using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Decorations.Mimics;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;
using GameObject = Sims3.Gameplay.Abstracts.GameObject;

namespace Ts3Agent
{
    // Forced repros for docs/12362. <switch>_force op run: makes the thing, gives it a state and lets EA's own code copy it, prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; op undo clears up. "setup:" errors say nothing about the fix,
    // "control failed" ends the run. keepsmore_save op plant puts packed copies into the family inventory, op check reads them after a load.
    public static partial class Handlers
    {
        static void RegisterForceMoveKeepsMore()
        {
            Dispatcher.Register("neverbreakkeep_force", MkmfNeverbreakkeep);
            Dispatcher.Register("phoneskinkeep_force", MkmfPhoneskinkeep);
            Dispatcher.Register("fortunekeep_force", MkmfFortunekeep);
            Dispatcher.Register("anniversarykeep_force", MkmfAnniversarykeep);
            Dispatcher.Register("rangerecordkeep_force", MkmfRangerecordkeep);
            Dispatcher.Register("keepsmore_save", MkmfSave);
        }

        static object MkmfNeverbreakkeep(Args a) { RequireLive(); return MkmfRun(a, "neverbreakkeep", 118371, "never"); }
        static object MkmfPhoneskinkeep(Args a) { RequireLive(); return MkmfRun(a, "phoneskinkeep", 118374, "phone"); }
        static object MkmfFortunekeep(Args a) { RequireLive(); return MkmfRun(a, "fortunekeep", 118377, "fortune"); }
        static object MkmfAnniversarykeep(Args a) { RequireLive(); return MkmfRun(a, "anniversarykeep", 118380, "plaque", "trophy"); }
        static object MkmfRangerecordkeep(Args a) { RequireLive(); return MkmfRun(a, "rangerecordkeep", 118383, "tee", "archery"); }

        const BindingFlags kMkmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly List<IGameObject> sMkmfMade = new List<IGameObject>();

        static Dictionary<string, object> MkmfUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sMkmfMade.Count;
            foreach (IGameObject o in sMkmfMade)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (Exception e) { sAsyncLog.Add("movekeepsmore undo: " + e.Message); }
            sMkmfMade.Clear();
            return r;
        }

        static int MkmfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static FieldInfo MkmfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kMkmfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static GameObject MkmfCatalog(string word, Type t)
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                // the name in the shop need not say what a thing is; the name of its model does
                string name = ((p.CatalogName ?? "") + " " + (p.ObjectInstanceName ?? "")).ToLowerInvariant();
                if (name.IndexOf(word) < 0) continue;
                IGameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey);
                if (o != null && t.IsInstanceOfType(o)) return (GameObject)o;
                if (o != null) o.Destroy();
            }
            return null;
        }

        // the machine of World Adventures by the key of its product (EP1's FullBuildep1.package): the shop's list does not give it
        static readonly ResourceKey kMkmfCookieMaker = new ResourceKey(0x98975AUL, 0x319E4F1D, 0x08000000);

        // null: this game has no such thing
        static GameObject MkmfNew(string kind)
        {
            IGameObject o = kind == "phone" ? GlobalFunctions.CreateObjectOutOfWorld("PhoneSmartPhone", ProductVersion.EP9)
                : kind == "plaque" ? GlobalFunctions.CreateObjectOutOfWorld("AnniversaryPlaque", ProductVersion.EP8)
                : kind == "trophy" ? GlobalFunctions.CreateObjectOutOfWorld("sculptureRewardTrophySimFest", ProductVersion.EP6)
                : kind == "never" ? MkmfCatalog("toilet", typeof(Sims3.Gameplay.Objects.Plumbing.Toilet))
                : kind == "fortune" ? GlobalFunctions.CreateObjectOutOfWorld(kMkmfCookieMaker)
                : kind == "tee" ? MkmfCatalog("driving", typeof(DrivingRangeGolfTee)) : MkmfCatalog("archery", typeof(ArcheryRange));
            Type t = kind == "fortune" ? typeof(FortuneCookieMaker) : kind == "phone" ? typeof(PhoneSmart) : kind == "plaque" ? typeof(AnniversarySculpture) : kind == "trophy" ? typeof(SimFestTrophy) : typeof(GameObject);
            if (o != null && !t.IsInstanceOfType(o)) { o.Destroy(); o = null; }
            if (o != null) sMkmfMade.Add(o);
            return (GameObject)o;
        }

        static void MkmfReady(string kind, GameObject o, ulong owner)
        {
            if (kind == "never") o.Repairable.ForceSetUnbreakable();
            else if (kind == "phone") { PhoneSmart p = (PhoneSmart)o; p.UnlockPhoneSkin(PhoneSkins.JungleGreen); p.UnlockPhoneSkin(PhoneSkins.Zebra); p.SetPhoneSkin(PhoneSkins.Zebra); }
            else if (kind == "fortune")
            {
                FortuneCookieMaker m = (FortuneCookieMaker)o;
                m.AddUserCreatedFortune(FortuneCookieMaker.FortuneType.Good, "a good one"); m.AddUserCreatedFortune(FortuneCookieMaker.FortuneType.Good, "0|two"); m.AddUserCreatedFortune(FortuneCookieMaker.FortuneType.Neutral, "so so");
            }
            else if (kind == "plaque") { AnniversarySculpture a = (AnniversarySculpture)o; a.SimFirstName = "Tester"; a.NumYears = 3; a.WorkPlaceName = "the works"; }
            else if (kind == "trophy") { SimFestTrophy t = (SimFestTrophy)o; t.mOwnerSimDescriptionId = owner; t.SetAwardDate(new DateAndTime(123456789L)); t.SetMoneyAward(500); }
            else if (kind == "tee")
            {
                DrivingRangeGolfTee t = (DrivingRangeGolfTee)o; GolfingSkill.GolferStatistics s = t.mTeeRecordStats;
                s.PersonalBestYards = 211; s.NumberOfSwingsTaken = 40; s.CumulativeYards = 5000; s.NumberOfHitsWindow = 2; s.NumberOfHitsWater = 3; s.NumberOfHitsCar = 4; s.NumberOfHitsPossibleInjury = 1;
                t.RecordHolderSimDescId = owner;
            }
            else { HighScore[] h = (HighScore[])MkmfField(typeof(ArcheryRange), "mHighScores").GetValue(o); h[1] = new HighScore(17, "Tester One", true); h[4] = new HighScore(33, "Tester Two", false); }
        }

        static string MkmfState(string kind, GameObject o)
        {
            if (kind == "never") return "never breaks " + MkmfField(typeof(RepairableComponent), "mNeverBreakAgain").GetValue(o.Repairable);
            if (kind == "phone") { string r = "skin " + ((PhoneSmart)o).GetPhoneSkin() + ", unlocked"; foreach (PhoneSkins s in ((PhoneSmart)o).mUnlockedSkins) if (s != PhoneSkins.SkinDefault) r += " " + s; return r; }
            if (kind == "fortune")
            {
                string r = "fortunes"; IDictionary d = (IDictionary)MkmfField(typeof(FortuneCookieMaker), "mUserCreatedFortunes").GetValue(o);
                for (int i = 0; i < 3; i++) if (d.Contains((FortuneCookieMaker.FortuneType)i)) foreach (string s in (List<string>)d[(FortuneCookieMaker.FortuneType)i]) r += " " + i + ":" + s;
                return r;
            }
            if (kind == "plaque") { AnniversarySculpture a = (AnniversarySculpture)o; return "'" + a.SimFirstName + "' " + a.NumYears + " years '" + a.WorkPlaceName + "'"; }
            if (kind == "trophy") { SimFestTrophy t = (SimFestTrophy)o; return "owner " + t.mOwnerSimDescriptionId % 1000 + ", date " + t.mAwardDate.Ticks; }
            if (kind == "tee")
            {
                DrivingRangeGolfTee t = (DrivingRangeGolfTee)o; GolfingSkill.GolferStatistics s = t.mTeeRecordStats;
                return "holder " + t.RecordHolderSimDescId % 1000 + ", " + s.PersonalBestYards + "/" + s.NumberOfSwingsTaken + "/" + s.CumulativeYards + "/" + s.NumberOfHitsWindow + "/" + s.NumberOfHitsWater + "/" + s.NumberOfHitsCar + "/" + s.NumberOfHitsPossibleInjury;
            }
            string q = "scores"; foreach (HighScore h in (HighScore[])MkmfField(typeof(ArcheryRange), "mHighScores").GetValue(o)) q += " " + (h.HasRecord ? h.SimName + h.Score + h.IsFemale : "-");
            return q;
        }

        // PackFurniture's own call
        static GameObject MkmfPack(GameObject o)
        {
            List<IGameObject> l = new List<IGameObject>(); l.Add(o);
            List<IGameObject> c = GameObject.CloneObjects(l, null);
            if (c == null || c.Count != 1 || c[0] == o) throw new McpException("setup: EA's packing gave no copy");
            sMkmfMade.Add(c[0]);
            return (GameObject)c[0];
        }

        // what Inventory.ExportContent and ImportContent do for one thing (trip, library household). known false: the thing is not in the table of
        // ids, as in buy mode's copy; such an export holds none of our keys, like one made before the fix
        static GameObject MkmfTrip(string kind, GameObject o, bool known)
        {
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            if (known) ids.AddId(o.ObjectId);
            w.Open(new BinaryWriter(s));
            o.ExportContent(keys, ids, w);
            w.Close();
            GameObject n = MkmfNew(kind);
            PropertyStreamReader r = new PropertyStreamReader();
            s.Position = 0L;
            r.Open(new BinaryReader(s));
            try
            {
                ids.RemapId(o.ObjectId, n.ObjectId);
                if (!n.ImportContent(keys, ids, r)) throw new McpException("setup: the new " + kind + " did not take the export");
            }
            finally { r.Close(); }
            return n;
        }

        static object MkmfRun(Args a, string sw, int slot, params string[] kinds)
        {
            RequireLive();
            Dictionary<string, object> undone = MkmfUndo();
            if (a.Str("op", "run") == "undo") return undone;
            ulong owner = Sim.ActiveActor.SimDescription.SimDescriptionId;
            int w = MkmfCount(slot), f = MkmfCount(slot + 1), e = MkmfCount(slot + 2), kept = 0, lost = 0, n = 0;
            bool on = ModOn(sw) == true;
            string got = "", missing = "";
            foreach (string kind in kinds)
            {
                GameObject o = MkmfNew(kind);
                if (o == null) { missing += " " + kind; continue; }
                string blank = MkmfState(kind, o);
                MkmfReady(kind, o, owner);
                string want = MkmfState(kind, o);
                if (want == blank) throw new McpException("setup: the state of the " + kind + " was not set");
                int w0 = MkmfCount(slot), f0 = MkmfCount(slot + 1);
                IGameObject c = o.Clone();
                if (c != null && c != o)
                {
                    sMkmfMade.Add(c);
                    if (MkmfState(kind, (GameObject)c) != blank) throw new McpException("control failed: buy mode's copy of the " + kind + " is not new: " + MkmfState(kind, (GameObject)c));
                }
                if (MkmfState(kind, MkmfTrip(kind, o, false)) != blank) throw new McpException("control failed: an export without our keys changed the new " + kind);
                if (MkmfState(kind, MkmfPack(MkmfNew(kind))) != blank) throw new McpException("control failed: the packed copy of a new " + kind + " is not new");
                if (MkmfCount(slot) != w0 || MkmfCount(slot + 1) != f0) throw new McpException("control failed: a counter moved");
                GameObject last = null;
                for (int i = 0; i < 2; i++)
                {
                    last = i == 0 ? MkmfPack(o) : MkmfTrip(kind, o, true);
                    string s = MkmfState(kind, last);
                    n++;
                    got += (i == 0 ? " " + kind + ": was " + want + ", packed " : ", trip ") + (s == want ? "kept" : s == blank ? "lost" : "DIFFERENT " + s);
                    if (s == want) kept++; else if (s == blank) lost++;
                }
                if (kind == "trophy" && ((SimFestTrophy)last).mMoneyAward != 0) throw new McpException("control failed: the copied trophy has prize money again");
                if (on && (kind == "trophy" || kind == "tee"))
                {
                    MkmfReady(kind, o, 1UL);  // nobody has this id
                    GameObject u = MkmfPack(o);
                    if (kind == "trophy" ? ((SimFestTrophy)u).OwnerSimDescription != null || u.ToTooltipString() == null : ((DrivingRangeGolfTee)u).RecordHolderSim != null)
                        throw new McpException("control failed: a " + kind + " of a Sim who is not found");
                    got += ", with an unknown Sim nothing throws";
                }
                got += ";";
            }
            if (n == 0) throw new McpException("setup: this game has none of:" + missing);
            w = MkmfCount(slot) - w; f = MkmfCount(slot + 1) - f; e = MkmfCount(slot + 2) - e;
            string verdict = lost == n && w > 0 && f == 0 && e == 0 ? "BROKEN" : kept == n && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "):" + got + (missing == "" ? "" : " not in this game:" + missing + ";")
                + " controls ok: buy mode's copy, an export without our keys and the packed copy of a new one are blank; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        // ---- the save: copies as a move leaves them, in the family inventory. plant, save, load, check, undo

        static object MkmfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            if (op == "undo") return MkmfUndo();
            if (Household.ActiveHousehold == null || Household.ActiveHousehold.SharedFamilyInventory == null) throw new McpException("setup: no family inventory");
            Inventory inv = Household.ActiveHousehold.SharedFamilyInventory.Inventory;
            // the same Sim before the save and after the load: the selected one may be another
            ulong owner = ulong.MaxValue;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) owner = Math.Min(owner, d.SimDescriptionId);
            string line = "keepsmore save (" + op + "):"; int ok = 0, all = 0;
            MkmfUndo();
            foreach (string kind in new string[] { "never", "fortune", "plaque", "tee", "archery" })
            {
                GameObject o = MkmfNew(kind);
                if (o == null) { line += " " + kind + " not in this game,"; continue; }
                MkmfReady(kind, o, owner);
                string want = MkmfState(kind, o);
                all++;
                if (op == "plant")
                {
                    GameObject c = MkmfPack(o);
                    bool put = MkmfState(kind, c) == want && inv.TryToAdd(c);
                    if (put) { sMkmfMade.Remove(c); ok++; }
                    line += " " + kind + (put ? " put," : " NOT put,");
                }
                else
                {
                    GameObject hit = null;
                    foreach (GameObject x in inv.FindAll<GameObject>(false)) if (x.GetType() == o.GetType() && MkmfState(kind, x) == want) { hit = x; break; }
                    if (hit != null) { ok++; sMkmfMade.Add(hit); }
                    line += " " + kind + (hit != null ? " kept," : " LOST,");
                }
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line + " " + ok + " of " + all + "; verdict: " + (all > 0 && ok == all ? "OK" : "BAD");
            return r;
        }
    }
}
