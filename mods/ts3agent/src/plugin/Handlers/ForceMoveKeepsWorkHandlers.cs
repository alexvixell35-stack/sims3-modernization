using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CustomContent;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System;
using GameObject = Sims3.Gameplay.Abstracts.GameObject;

namespace Ts3Agent
{
    // Forced repros for docs/12359. <switch>_force op run: makes the thing, gives it a state and lets EA's own code copy it, prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; op undo clears up. "setup:" errors say nothing about the fix,
    // "control failed" ends the run. movekeeps_save op plant puts packed copies into the family inventory, op check reads them after a load.
    public static partial class Handlers
    {
        static void RegisterForceMoveKeepsWork()
        {
            Dispatcher.Register("muralmove_force", MvwfMural);
            Dispatcher.Register("certificatekeep_force", MvwfCert);
            Dispatcher.Register("beeboxmove_force", MvwfBee);
            Dispatcher.Register("movekeeps_save", MvwfSave);
        }

        const BindingFlags kMvwfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const ulong kMvwfDate = 123456789;
        static readonly List<IGameObject> sMvwfMade = new List<IGameObject>();
        static readonly string[] kMvwfMuralFields = { "mQuality", "mMaterialAdditionalName", "mVariation", "mDuration", "mMasterpiece", "mStage", "mSize", "mMuralType", "mStarted" };

        static Dictionary<string, object> MvwfUndo()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sMvwfMade.Count;
            foreach (IGameObject o in sMvwfMade)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (Exception e) { sAsyncLog.Add("movekeepswork undo: " + e.Message); }
            sMvwfMade.Clear(); sMvwfPlaced = null;
            return r;
        }

        static int MvwfCount(int slot) { return ((int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters"))[slot]; }
        static FieldInfo MvwfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kMvwfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        // ---- the things

        static GameObject MvwfNew(string kind)
        {
            IGameObject o = null;
            if (kind == "mural") o = GlobalFunctions.CreateObjectOutOfWorld("graffitiArtWall2x1", ProductVersion.EP9);  // as the tag bag makes it
            else if (kind == "certificate") o = GlobalFunctions.CreateObjectOutOfWorld("CertificateReward");  // as the skill makes it
            else
                foreach (BuildBuyProduct p in Catalog())
                {
                    if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf("bee") < 0) continue;
                    o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey);
                    if (o is BeekeepingBox) break;
                    if (o != null) { o.Destroy(); o = null; }
                }
            if (kind == "mural" ? !(o is GraffitiSurface) : kind == "certificate" ? !(o is Certificate) : !(o is BeekeepingBox))
            {
                if (o != null) o.Destroy();
                throw new McpException("setup: could not make a " + kind + " (expansion not installed?)");
            }
            sMvwfMade.Add(o);
            return (GameObject)o;
        }

        // the state a player would have: a finished masterpiece, a certificate of a Sim, a box with honey. jars: what EA's own step makes
        static GameObject MvwfReady(string kind, ulong owner, int jars)
        {
            GameObject o = MvwfNew(kind);
            if (kind == "mural")
            {
                object[] v = { "Master", "Mural", "B", 240f, true, 3, 1, StreetArtSkill.Type.WallMural, true };
                for (int i = 0; i < v.Length; i++) MvwfField(typeof(GraffitiSurface), kMvwfMuralFields[i]).SetValue(o, v[i]);
            }
            else if (kind == "certificate")
            {
                Certificate c = (Certificate)o;
                c.SkillName = SkillNames.Painting; c.OwnerSimDescriptionId = owner; c.AwardDate = new DateAndTime((long)kMvwfDate);
            }
            else
            {
                MvwfField(typeof(BeekeepingBox), "mHappinessLevel").SetValue(o, 61.5f);
                MvwfField(typeof(BeekeepingBox), "mCleanlinessLevel").SetValue(o, 42.25f);
                MvwfField(typeof(BeekeepingBox), "mHungerLevel").SetValue(o, 17.75f);
                AlarmTimerCallback honey = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), o, "ProduceHoney");  // bind-ok
                for (int i = 0; i < jars; i++) honey();
            }
            return o;
        }

        static string MvwfState(object o)
        {
            string r = "";
            if (o is GraffitiSurface) foreach (string f in kMvwfMuralFields) r += MvwfField(typeof(GraffitiSurface), f).GetValue(o) + "/";
            else if (o is Certificate) { Certificate c = (Certificate)o; r = c.SkillName + "/" + (c.OwnerSimDescriptionId == 0 ? "no owner" : "owner " + c.OwnerSimDescriptionId % 1000) + "/" + (c.AwardDate.Ticks == (long)kMvwfDate ? "its date" : "another date"); }
            else
            {
                foreach (string f in new string[] { "mHappinessLevel", "mCleanlinessLevel", "mHungerLevel" }) r += (int)((float)MvwfField(typeof(BeekeepingBox), f).GetValue(o) * 100f) + "/";
                foreach (object j in (IList)MvwfField(typeof(BeekeepingBox), "mStoredHoneyInfo").GetValue(o)) r += MvwfField(j.GetType(), "Quality").GetValue(j) + ((bool)MvwfField(j.GetType(), "HasBeesWax").GetValue(j) ? "+wax " : " ");
                r += "/honey alarm " + ((AlarmHandle)MvwfField(typeof(BeekeepingBox), "mHoneyProductionAlarm").GetValue(o) == AlarmHandle.kInvalidHandle ? "off" : "on");
            }
            return r;
        }

        // alarms that really run for the thing: a full box has one (its update), any other two
        static int MvwfAlarms(GameObject o)
        {
            int n = 0;
            List<AlarmManager> all = new List<AlarmManager>();
            all.Add(AlarmManager.Global);
            if (o.LotCurrent != null && o.LotCurrent.AlarmManager != null && o.LotCurrent.AlarmManager != AlarmManager.Global) all.Add(o.LotCurrent.AlarmManager);
            foreach (AlarmManager m in all)
            {
                IDictionary d = (IDictionary)MvwfField(typeof(AlarmManager), "mGameObjectIndex").GetValue(m);
                if (d.Contains(o)) n += ((IList)d[o]).Count;
            }
            return n;
        }

        // ---- EA's ways to copy

        // PackFurniture's own call
        static GameObject MvwfPack(GameObject o)
        {
            List<IGameObject> l = new List<IGameObject>();
            l.Add(o);
            List<IGameObject> c = GameObject.CloneObjects(l, null);
            if (c == null || c.Count != 1) throw new McpException("setup: EA's packing gave no copy");
            if (c[0] != o) sMvwfMade.Add(c[0]);
            return (GameObject)c[0];
        }

        static GameObject MvwfRead(string kind, GameObject o, ResKeyTable keys, ObjectIdTable ids, MemoryStream s, bool lot)
        {
            GameObject n = MvwfNew(kind);
            PropertyStreamReader r = new PropertyStreamReader();
            s.Position = 0L;
            r.Open(new BinaryReader(s));
            try
            {
                IPropertyStreamReader part = r;
                if (lot)
                {
                    part = r.GetChild((uint)ids.GetIndex(o.ObjectId));
                    if (part == null) throw new McpException("setup: the lot's export has nothing about the " + kind);
                }
                ids.RemapId(o.ObjectId, n.ObjectId);
                if (!n.ImportContent(keys, ids, part)) throw new McpException("setup: the new " + kind + " did not take the export");
            }
            finally { r.Close(); }
            return n;
        }

        // what Inventory.ExportContent and ImportContent do for one thing (library household, trip, move to another town). known false: the thing
        // is not in the table of ids, as in buy mode's copy; such an export holds none of our keys, like one made before the fix
        static GameObject MvwfInventory(string kind, GameObject o, bool known)
        {
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            if (known) ids.AddId(o.ObjectId);
            w.Open(new BinaryWriter(s));
            o.ExportContent(keys, ids, w);
            w.Close();
            return MvwfRead(kind, o, keys, ids, s, false);
        }

        // one step before the run: EA's list of the things on a lot (its export asks the same list) has a new thing only from the next step on
        static GameObject sMvwfPlaced;
        static object MvwfPlace(string kind)
        {
            Lot lot = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (lot == null) throw new McpException("setup: the active household has no home");
            GameObject o = MvwfReady(kind, Sim.ActiveActor.SimDescription.SimDescriptionId, 3);
            // mural and certificate hang on a wall, and EA's search for a free place on the ground finds none for them (40 of 40): the entry of
            // the lot then. SIMULATED: no wall. The export takes them by their lot and asks for no wall.
            if (o is BeekeepingBox) TstgPlace(o, lot); else o.SetPosition(lot.EntryPoint());
            o.AddToWorld();
            sMvwfPlaced = o;
            Dictionary<string, object> r = Util.Obj();
            r["line"] = kind + " placed on the home lot";
            return r;
        }

        // EA's export of the whole home lot with the thing on it; only the part of the thing is read back, into a new one
        static GameObject MvwfLot(string kind, GameObject o)
        {
            Lot lot = Household.ActiveHousehold.LotHome;
            if (Array.IndexOf(lot.GetObjects<GameObject>(), o) < 0) throw new McpException("setup: the " + kind + " did not land on the home lot; it is on " + (o.LotCurrent == null ? "no lot" : o.LotCurrent == lot ? "it by its own word" : "another lot") + ", in the world " + o.InWorld);
            ResKeyTable keys = new ResKeyTable(); ObjectIdTable ids = new ObjectIdTable(); MemoryStream s = new MemoryStream(); PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            bool ok = lot.ExportContent(keys, ids, w);
            w.Close();
            if (!ok) throw new McpException("setup: EA's export of the lot failed");
            return MvwfRead(kind, o, keys, ids, s, true);
        }

        // ---- the arms

        static object MvwfRun(Args a, string sw, string kind, int slot)
        {
            string op = a.Str("op", "run");
            GameObject placed = op == "run" ? sMvwfPlaced : null;
            if (placed != null) sMvwfMade.Remove(placed);
            Dictionary<string, object> undone = MvwfUndo();
            if (op == "undo") return undone;
            if (op == "place") return MvwfPlace(kind);
            if (placed == null || placed.HasBeenDestroyed) throw new McpException("setup: op place first");
            sMvwfMade.Add(placed); sMvwfPlaced = placed;
            ulong owner = Sim.ActiveActor.SimDescription.SimDescriptionId;
            GameObject o = MvwfReady(kind, owner, 3);
            string want = MvwfState(o), blank = MvwfState(MvwfNew(kind)), controls = "";
            if (want == blank) throw new McpException("setup: the state was not set");
            int w = MvwfCount(slot), f = MvwfCount(slot + 1), e = MvwfCount(slot + 2);
            if (kind == "certificate")
            {
                if (MvwfPack(o) != o || MvwfState(o) != want) throw new McpException("control failed: a move inside the town does not carry the certificate itself");
                controls = "packed inside the town it is the same certificate, ";
            }
            else
            {
                IGameObject c = o.Clone();
                sMvwfMade.Add(c);
                if (MvwfState(c) != blank) throw new McpException("control failed: buy mode's copy is not new: " + MvwfState(c));
                controls = "buy mode's copy is new, ";
            }
            if (MvwfState(MvwfInventory(kind, o, false)) != blank) throw new McpException("control failed: an export without our keys changed the new thing");
            controls += "an export without our keys leaves it blank";
            if (MvwfCount(slot) != w || MvwfCount(slot + 1) != f) throw new McpException("control failed: a counter moved");

            string got = "", first = null; int kept = 0, lost = 0, n = 0;
            for (int i = kind == "certificate" ? 1 : 0; i < 3; i++)
            {
                if (i == 2) want = MvwfState(placed);  // the bees of the box on the lot went on since the step before
                string s = MvwfState(i == 0 ? MvwfPack(o) : i == 1 ? MvwfInventory(kind, o, true) : MvwfLot(kind, placed));
                n++;
                got += (i == 0 ? "packed" : i == 1 ? ", inventory" : ", lot") + (s == want ? " kept" : s == blank ? " lost" : " DIFFERENT " + s);
                if (s == want) kept++; else if (s == blank) lost++;
                if (first == null) first = s;
            }
            bool on = ModOn(sw) == true;
            if (kind == "bee box")
            {
                GameObject c = MvwfPack(MvwfReady(kind, owner, 5));
                int al = MvwfAlarms(c);
                if (on && al != 1) throw new McpException("control failed: a full box still makes honey: " + al + " alarms, expected 1");
                controls += ", alarms of a full box after packing " + al;
            }
            if (kind == "certificate" && on)
            {
                Certificate c = (Certificate)MvwfInventory(kind, MvwfReady(kind, 1UL, 0), true);
                if (c.SkillName != SkillNames.Painting || c.OwnerSimDescription != null || c.Owner != null) throw new McpException("control failed: a certificate whose owner is unknown");
                controls += ", an unknown owner keeps the picture and throws nothing";
            }
            w = MvwfCount(slot) - w; f = MvwfCount(slot + 1) - f; e = MvwfCount(slot + 2) - e;
            string verdict = lost == n && w > 0 && f == 0 && e == 0 ? "BROKEN" : kept == n && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + got + "; was " + want + ", is " + first + "; EA packs it: " + Lot.CanObjBePackedOrSold(o, false)
                + "; controls ok: " + controls + "; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static object MvwfMural(Args a) { RequireLive(); return MvwfRun(a, "muralmove", "mural", 118261); }
        static object MvwfCert(Args a) { RequireLive(); return MvwfRun(a, "certificatekeep", "certificate", 118264); }
        static object MvwfBee(Args a) { RequireLive(); return MvwfRun(a, "beeboxmove", "bee box", 118267); }

        // the levels of the bees run on while the game does; the honey does not, not within the first Sim hours
        static bool MvwfSame(GameObject want, GameObject o)
        {
            string a = MvwfState(want), b = MvwfState(o);
            if (!(want is BeekeepingBox)) return a == b;
            float clean = (float)MvwfField(typeof(BeekeepingBox), "mCleanlinessLevel").GetValue(o);
            return clean > 20f && clean < 43f && a.Substring(a.LastIndexOf('/', a.LastIndexOf('/') - 1)) == b.Substring(b.LastIndexOf('/', b.LastIndexOf('/') - 1));
        }

        // ---- the save: copies as a move leaves them, in the family inventory

        static object MvwfSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check");
            if (op == "undo") return MvwfUndo();
            if (Household.ActiveHousehold == null || Household.ActiveHousehold.SharedFamilyInventory == null) throw new McpException("setup: no family inventory");
            Inventory inv = Household.ActiveHousehold.SharedFamilyInventory.Inventory;
            string line = "movekeeps save (" + op + "):"; int good = 0;
            ulong owner = ulong.MaxValue;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions) owner = Math.Min(owner, d.SimDescriptionId);
            foreach (string kind in new string[] { "mural", "certificate", "bee box" })
            {
                GameObject src = MvwfReady(kind, owner, 0), o = null;  // made the same way for the check: nothing has to be remembered over the load
                if (kind == "bee box")
                {
                    IList l = (IList)MvwfField(typeof(BeekeepingBox), "mStoredHoneyInfo").GetValue(src);
                    Type jar = typeof(BeekeepingBox).GetNestedType("HoneyCreationInfo", kMvwfAll);
                    l.Add(Activator.CreateInstance(jar, new object[] { Quality.Perfect, true }));
                    l.Add(Activator.CreateInstance(jar, new object[] { Quality.Nice, false }));
                }
                if (op == "plant")
                {
                    o = kind == "certificate" ? MvwfInventory(kind, src, true) : MvwfPack(src);
                    if (!inv.TryToAdd(o)) throw new McpException("setup: the family inventory did not take the " + kind);
                    sMvwfMade.Remove(o);  // it stays
                }
                else
                    foreach (GameObject g in inv.FindAll<GameObject>(false))
                        if (g.GetType() == src.GetType()) { o = g; if (MvwfSame(src, g)) break; }
                bool ok = o != null && MvwfSame(src, o);
                if (ok) good++;
                line += " " + kind + (ok ? " kept" : " WRONG, should be " + MvwfState(src) + ", is " + (o == null ? "gone" : MvwfState(o))) + ";";
            }
            foreach (IGameObject g in new List<IGameObject>(sMvwfMade)) g.Destroy();
            sMvwfMade.Clear();
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line + " " + good + " of 3; verdict: " + (good == 3 ? "OK" : "LOST");
            return r;
        }
    }
}
