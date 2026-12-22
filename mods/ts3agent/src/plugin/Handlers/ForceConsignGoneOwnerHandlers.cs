using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Register;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // consigngoneowner_force (repro consigngoneowner-force, docs/3015): a consignment register's daily alarm skips every
    // consigner it cannot find or that is not an instantiated active-household Sim, so items of a deleted or dead Sim stay
    // consigned (out of the world, in the save) for good.
    //   {op: "setup"}   in the first installed register (ConsignmentRegister EP2, else PotionShopConsignmentRegister EP7, else
    //                   BotShopRegister EP11) consigns one new out-of-world guitar under (1) an id no Sim has ("deleted"
    //                   consigner) and (2) a new adult townie that is made dead the way EA leaves one: added to a townie
    //                   household, given an urnstone (Urnstone.CreateGrave records that household), death style set, then
    //                   removed from the household. Never the active household. "undo" removes all of it.
    //   {op: "trigger"} calls EA's static OnDailyAlarm of that register once (the counters are taken right before).
    //   {op: "read"}    line "consigngoneowner force (switch on|off, hh on|off): orphan ..., dead ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = both keys and both objects still consigned (would and would hh up); FIXED = the orphan key gone
    //                   and its object destroyed, the dead Sim's key gone and its object in the household's family inventory.
    //   {op: "undo"}    removes what setup made.
    public static partial class Handlers
    {
        static void RegisterForceConsignGoneOwner() { Dispatcher.Register("consigngoneowner_force", ForceConsignGoneOwner); }

        static Type sCgfType;
        static IDictionary sCgfDict;
        static ulong sCgfOrphanId, sCgfDeadId;
        static GameObject sCgfOrphanObj, sCgfDeadObj;
        static SimDescription sCgfDead;
        static Household sCgfHome;
        static Urnstone sCgfUrn;
        static int[] sCgfBase, sCgfAfter;
        const int kCgfWould = 31720, kCgfFixed = 31721, kCgfErr = 31722, kCgfWouldHh = 31723, kCgfFixedHh = 31724, kCgfKeys = 31725;
        const BindingFlags kCgfAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] CgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfKeys) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        // A new out-of-world guitar consigned under id in the register's list, as EA's OnConsignedItem leaves it.
        static GameObject CgfConsign(ulong id)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("musicalInstrumentGuitar", ProductVersion.BaseGame) as GameObject;
            if (g == null) throw new McpException("consigngoneowner_force: the game made no guitar");
            Type co = sCgfType.GetNestedType("ConsignedObject", BindingFlags.Public | BindingFlags.NonPublic);
            object entry = co != null ? Activator.CreateInstance(co, kCgfAll, null, new object[] { g }, null) : null;
            if (entry == null) { g.Destroy(); throw new McpException("consigngoneowner_force: " + sCgfType.Name + ".ConsignedObject not found"); }
            IList list = Activator.CreateInstance(typeof(List<>).MakeGenericType(co)) as IList;
            list.Add(entry);
            sCgfDict[id] = list;
            g.DisableInteractions();
            return g;
        }

        static object ForceConsignGoneOwner(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sCgfDict != null; CgfUndo(); Dictionary<string, object> u = Util.Obj(); u["removed"] = had; return u; }
            if (op == "setup")
            {
                CgfUndo();
                sCgfType = GameUtils.IsInstalled(ProductVersion.EP2) ? typeof(ConsignmentRegister)
                    : GameUtils.IsInstalled(ProductVersion.EP7) ? typeof(PotionShopConsignmentRegister)
                    : GameUtils.IsInstalled(ProductVersion.EP11) ? typeof(BotShopRegister) : null;
                if (sCgfType == null) throw new McpException("consigngoneowner_force needs Ambitions, Supernatural or Into the Future");
                FieldInfo f = sCgfType.GetField("sConsignedObjects", kCgfAll);
                sCgfDict = f != null ? f.GetValue(null) as IDictionary : null;
                if (sCgfDict == null) throw new McpException("consigngoneowner_force: " + sCgfType.Name + ".sConsignedObjects missing or null");
                // (1) a consigner id nobody has
                do { sCgfOrphanId = ((ulong)(uint)RandomUtil.GetInt(int.MaxValue) << 32) | (uint)RandomUtil.GetInt(int.MaxValue); }
                while (sCgfOrphanId == 0 || SimDescription.Find(sCgfOrphanId) != null || MiniSimDescription.Find(sCgfOrphanId) != null || sCgfDict.Contains(sCgfOrphanId));
                sCgfOrphanObj = CgfConsign(sCgfOrphanId);
                // (2) a dead townie with an urnstone that names its household
                foreach (Household h in Household.sHouseholdList)
                    if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h.SharedFamilyInventory != null
                        && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Human)) { sCgfHome = h; break; }
                if (sCgfHome == null) { CgfUndo(); throw new McpException("consigngoneowner_force: no townie household with room"); }
                sCgfDead = Genetics.MakeSim(CASAgeGenderFlags.Adult);
                if (sCgfDead == null) { CgfUndo(); throw new McpException("consigngoneowner_force: the game made no Sim"); }
                sCgfHome.Add(sCgfDead);
                sCgfUrn = Urnstone.CreateGrave(sCgfDead, false, false);
                if (sCgfUrn == null) { CgfUndo(); throw new McpException("consigngoneowner_force: no urnstone"); }
                sCgfDead.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                sCgfHome.Remove(sCgfDead);
                sCgfDeadId = sCgfDead.SimDescriptionId;
                if (SimDescription.Find(sCgfDeadId) != sCgfDead || sCgfDead.Household != null || sCgfUrn.OriginalHousehold != sCgfHome)
                { CgfUndo(); throw new McpException("consigngoneowner_force: the dead Sim is not found through its urnstone, or the urnstone names no household"); }
                sCgfDeadObj = CgfConsign(sCgfDeadId);
                sCgfBase = (int[])CgfCounters().Clone();
                sCgfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["register"] = sCgfType.Name; r["orphan_id"] = sCgfOrphanId.ToString(); r["dead"] = sCgfDead.FullName; r["home"] = sCgfHome.Name;
                return r;
            }
            if (sCgfDict == null || sCgfBase == null) throw new McpException("consigngoneowner_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = sCgfType.GetMethod("OnDailyAlarm", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                if (m == null) throw new McpException("consigngoneowner_force: " + sCgfType.Name + ".OnDailyAlarm not found");
                sCgfBase = (int[])CgfCounters().Clone();
                m.Invoke(null, null);
                sCgfAfter = (int[])CgfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["called"] = sCgfType.Name + ".OnDailyAlarm";
                return t;
            }
            if (op != "read") throw new McpException("consigngoneowner_force: op setup|trigger|read|undo");
            if (sCgfAfter == null) throw new McpException("consigngoneowner_force: run op trigger before read");
            int[] d = new int[6];
            for (int i = 0; i < 6; i++) d[i] = sCgfAfter[kCgfWould + i] - sCgfBase[kCgfWould + i];
            bool oKey = sCgfDict.Contains(sCgfOrphanId), oGone = sCgfOrphanObj == null || sCgfOrphanObj.HasBeenDestroyed;
            bool dKey = sCgfDict.Contains(sCgfDeadId), dHome = sCgfDeadObj != null && !sCgfDeadObj.HasBeenDestroyed && sCgfHome.SharedFamilyInventory.Inventory.Contains(sCgfDeadObj);
            bool? on = ModOn("consigngoneowner"), hh = ModOn("consigngoneownerhh");
            bool broken = oKey && !oGone && dKey && !dHome && d[0] > 0 && d[3] > 0 && d[1] == 0 && d[4] == 0;
            bool fixedAll = !oKey && oGone && !dKey && dHome && d[1] > 0 && d[4] > 0 && d[0] == 0 && d[3] == 0;
            string verdict = d[2] > 0 ? "NOBUG" : broken ? "BROKEN" : fixedAll ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "consigngoneowner force (switch " + (on == true ? "on" : "off") + ", hh " + (hh == true ? "on" : "off") + "): " + sCgfType.Name
                + " daily alarm; orphan key " + (oKey ? "kept" : "dropped") + ", object " + (oGone ? "destroyed" : "alive") + "; dead Sim " + sCgfDead.FullName
                + " key " + (dKey ? "kept" : "dropped") + ", object " + (dHome ? "in " + sCgfHome.Name + "'s family inventory" : "not returned")
                + "; would " + d[0] + ", fixed " + d[1] + ", would hh " + d[3] + ", fixed hh " + d[4] + ", keys " + d[5] + ", errors " + d[2] + "; verdict: " + verdict;
            res["would_31720"] = d[0]; res["fixed_31721"] = d[1]; res["errors_31722"] = d[2]; res["would_hh_31723"] = d[3]; res["fixed_hh_31724"] = d[4];
            return res;
        }

        static void CgfUndo()
        {
            try
            {
                if (sCgfDict != null) { sCgfDict.Remove(sCgfOrphanId); if (sCgfDeadId != 0) sCgfDict.Remove(sCgfDeadId); }
                foreach (GameObject g in new GameObject[] { sCgfOrphanObj, sCgfDeadObj })
                {
                    if (g == null || g.HasBeenDestroyed) continue;
                    if (sCgfHome != null && sCgfHome.SharedFamilyInventory != null) sCgfHome.SharedFamilyInventory.Inventory.TryToRemove(g);
                    g.Destroy();
                }
                if (sCgfUrn != null && !sCgfUrn.HasBeenDestroyed) { sCgfUrn.DeadSimsDescription = null; sCgfUrn.Destroy(); }
                if (sCgfDead != null) { if (sCgfDead.Household != null) sCgfDead.Household.Remove(sCgfDead); sCgfDead.Dispose(true, false, true); }
            }
            catch (Exception) { }
            sCgfDict = null; sCgfOrphanObj = sCgfDeadObj = null; sCgfDead = null; sCgfUrn = null; sCgfHome = null;
            sCgfOrphanId = sCgfDeadId = 0; sCgfBase = sCgfAfter = null;
        }
    }
}
