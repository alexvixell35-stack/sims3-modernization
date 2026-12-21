using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of docs/2067 (Island Paradise resorts), run on the Isla Paradiso save.
    // resortbankruptclose_force (repro resortbankruptclose-force): EA's ResortManager.DoUpdate closes a bankrupt resort by writing
    //   mClosed; the Closed setter's cleanup (check-ins cleared, VIP rooms, guests home) never runs.
    //   {op: "setup"}   first resort lot; the active household gets it free with EA's RealEstateManager.PurchaseVenue(lot, true) (if
    //                   it does not own it), its upkeep day is made due, mBankruptcy set, one check-in seeded (an NPC), mClosed false.
    //   {op: "trigger"} kHalfCapacityPricing zeroed for the call (no income, so EA's GetProfit is the expenses: a loss), EA's DoUpdate
    //                   through the hook, everything put back.
    //   {op: "read"}    line "resortbankruptclose force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = closed with the
    //                   check-in kept; FIXED = closed and the check-ins cleared.
    //   {op: "undo"}    property removed if setup added it, resort reopened (mClosed false), mBankruptcy and the check-ins put back.
    // resortcheckinwarn_force (repro resortcheckinwarn-force): EA's UpdateCheckins shares one shouldDoOneDayWarning across entries.
    //   {op: "setup"}   first resort lot, its check-ins saved and cleared, then two seeded: A = a household Sim on the last day of a
    //                   2-day stay (warning due), B = an NPC whose 2-day stay ended 1 day ago (expired: writes false), A enumerated first.
    //   {op: "trigger"} EA's UpdateCheckins through the hook.
    //   {op: "read"}    BROKEN = the would counter rose and no warning went out; FIXED = fixed counter and the warning counter rose.
    //   {op: "undo"}    the resort's own check-ins put back.
    public static partial class Handlers
    {
        static void RegisterForceResort()
        {
            Dispatcher.Register("resortbankruptclose_force", ForceResortClose);
            Dispatcher.Register("resortcheckinwarn_force", ForceResortWarn);
        }

        const BindingFlags kRfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void RfVoidFn();  // EA's private DoUpdate / UpdateCheckins called like the game calls them, so the swapped hook runs
        static ResortManager sRfMgr;
        static Sims3.UI.IPropertyData sRfAddedProp;
        static bool sRfOldBankrupt;
        static Dictionary<object, object> sRfOldCheckins;
        static int[] sRfBase, sRfAfter;
        static bool sRfClosedAfter;
        static int sRfCheckinsAfter;
        static string sRfSw;

        static int[] RfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 24411) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo RfField(Type t, string n)
        {
            FieldInfo f = t.GetField(n, kRfAll);
            if (f == null) throw new McpException("resort force: " + t.Name + "." + n + " not found");
            return f;
        }

        static ResortManager RfResort()
        {
            foreach (Lot l in LotManager.AllLots)
                if (l != null && l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort && l.ResortManager != null) return l.ResortManager;
            throw new McpException("resort force: no resort lot in this world (use the Isla Paradiso save)");
        }

        static IDictionary RfCheckins(ResortManager m) { return (IDictionary)RfField(typeof(ResortManager), "mCheckedInSims").GetValue(m); }

        static void RfSaveCheckins(ResortManager m)
        {
            if (sRfOldCheckins != null) return;
            sRfOldCheckins = new Dictionary<object, object>();
            foreach (DictionaryEntry e in RfCheckins(m)) sRfOldCheckins[e.Key] = e.Value;
        }

        static void RfRestoreCheckins()
        {
            if (sRfMgr == null || sRfOldCheckins == null) return;
            IDictionary d = RfCheckins(sRfMgr);
            d.Clear();
            foreach (KeyValuePair<object, object> kv in sRfOldCheckins) d[kv.Key] = kv.Value;
            sRfOldCheckins = null;
        }

        // a CheckinInformation of `days` days whose check-in was `ago` days back
        static object RfCheckin(int days, float ago)
        {
            Type ci = typeof(ResortManager).GetNestedType("CheckinInformation", BindingFlags.NonPublic | BindingFlags.Public);
            if (ci == null) throw new McpException("resort force: ResortManager.CheckinInformation not found");
            object info = Activator.CreateInstance(ci, kRfAll, null, new object[] { days, ObjectGuid.InvalidObjectGuid, new List<ulong>() }, null);
            RfField(ci, "mDateOfCheckin").SetValue(info, SimClock.Subtract(SimClock.CurrentTime(), TimeUnit.Days, ago));
            return info;
        }

        static object RfRead(string sw, string what)
        {
            if (sRfAfter == null || sw != sRfSw) throw new McpException(sw + "_force: run op setup and trigger before read");
            int[] c = sRfAfter;
            int b = sw == "resortbankruptclose" ? 24400 : 24404;
            int would = c[b] - sRfBase[b], fix = c[b + 1] - sRfBase[b + 1] + c[b + 2] - sRfBase[b + 2], err = c[b + 3] - sRfBase[b + 3];
            int warned = c[24410] - sRfBase[24410];
            bool broken, fixd;
            if (b == 24400) { broken = sRfClosedAfter && sRfCheckinsAfter > 0 && would > 0; fixd = sRfClosedAfter && sRfCheckinsAfter == 0 && fix > 0; }
            else { broken = would > 0 && warned == 0; fixd = fix > 0 && warned > 0; }
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : broken && fix == 0 ? "BROKEN" : fixd && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + what + ", closed " + sRfClosedAfter + ", check-ins left "
                + sRfCheckinsAfter + ", warnings " + warned + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fix; res["errors"] = err;
            return res;
        }

        static object ForceResortClose(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type rm = typeof(ResortManager);
            if (op == "setup")
            {
                RfCloseUndo();
                ResortManager m = RfResort();
                Household h = Household.ActiveHousehold;
                if (h == null || h.RealEstateManager == null) throw new McpException("resortbankruptclose_force: no active household");
                Lot lot = (Lot)RfField(rm, "mOwnerLot").GetValue(m);
                sRfMgr = m;
                if (h.RealEstateManager.FindVenueProperty(lot) == null)
                {
                    sRfAddedProp = h.RealEstateManager.PurchaseVenue(lot, true);
                    if (sRfAddedProp == null) throw new McpException("resortbankruptclose_force: PurchaseVenue refused " + lot.Name);
                }
                IDictionary per = (IDictionary)RfField(rm, "mDaysSinceUpdatePerHousehold").GetValue(m);
                Type huc = rm.GetNestedType("HouseholdUpdateCount", BindingFlags.NonPublic | BindingFlags.Public);
                if (!per.Contains(h)) per[h] = Activator.CreateInstance(huc, true);
                RfField(huc, "DaysSinceUpdate").SetValue(per[h], (int)RfField(rm, "kDaysBetweenUpkeep").GetValue(null));
                FieldInfo fb = RfField(rm, "mBankruptcy");
                sRfOldBankrupt = (bool)fb.GetValue(m);
                fb.SetValue(m, true);
                RfSaveCheckins(m);
                IDictionary d = RfCheckins(m);
                d.Clear();
                SimDescription guest = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && s.SimDescription != null && !s.IsSelectable && s.Household != h) { guest = s.SimDescription; break; }
                if (guest == null) throw new McpException("resortbankruptclose_force: no NPC Sim to check in");
                d[guest.SimDescriptionId] = RfCheckin(2, 0.1f);
                RfField(rm, "mClosed").SetValue(m, false);
                sRfSw = "resortbankruptclose"; sRfAfter = null;
                sRfBase = (int[])RfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["resort"] = lot.Name; r["property_added"] = sRfAddedProp != null; r["guest"] = guest.FullName;
                return r;
            }
            if (op == "undo") { bool had = sRfMgr != null; RfCloseUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "trigger")
            {
                if (sRfMgr == null || sRfSw != "resortbankruptclose") throw new McpException("resortbankruptclose_force: run op setup first");
                float[] pricing = (float[])RfField(rm, "kHalfCapacityPricing").GetValue(null);
                float[] keep = (float[])pricing.Clone();
                MethodInfo mi = rm.GetMethod("DoUpdate", kRfAll, null, Type.EmptyTypes, null);
                if (mi == null) throw new McpException("resortbankruptclose_force: DoUpdate not found");
                sRfBase = (int[])RfCounters().Clone();
                try
                {
                    for (int i = 0; i < pricing.Length; i++) pricing[i] = 0f;
                    ((RfVoidFn)Delegate.CreateDelegate(typeof(RfVoidFn), sRfMgr, mi))();  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                }
                finally { for (int i = 0; i < pricing.Length; i++) pricing[i] = keep[i]; }
                sRfAfter = (int[])RfCounters().Clone();
                sRfClosedAfter = (bool)RfField(rm, "mClosed").GetValue(sRfMgr);
                sRfCheckinsAfter = RfCheckins(sRfMgr).Count;
                Dictionary<string, object> t = Util.Obj(); t["closed"] = sRfClosedAfter; t["checkins"] = sRfCheckinsAfter; return t;
            }
            if (op != "read") throw new McpException("resortbankruptclose_force: op setup|trigger|read|undo");
            return RfRead("resortbankruptclose", "bankrupt household resort, EA's DoUpdate at a loss, 1 check-in seeded");
        }

        static void RfCloseUndo()
        {
            if (sRfMgr == null) return;
            Type rm = typeof(ResortManager);
            if (sRfSw == "resortbankruptclose")
            {
                RfField(rm, "mClosed").SetValue(sRfMgr, false);
                RfField(rm, "mBankruptcy").SetValue(sRfMgr, sRfOldBankrupt);
                Household h = Household.ActiveHousehold;
                if (sRfAddedProp != null && h != null && h.RealEstateManager != null)
                {
                    h.RealEstateManager.RemoveFromProperties(sRfAddedProp as PropertyData);
                    IDictionary per = (IDictionary)RfField(rm, "mDaysSinceUpdatePerHousehold").GetValue(sRfMgr);
                    if (per.Contains(h)) per.Remove(h);
                }
            }
            RfRestoreCheckins();
            sRfAddedProp = null; sRfMgr = null; sRfSw = null;
        }

        static object ForceResortWarn(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type rm = typeof(ResortManager);
            if (op == "setup")
            {
                RfCloseUndo();
                ResortManager m = RfResort();
                sRfMgr = m;
                RfSaveCheckins(m);
                SimDescription hh = null, npc = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.SimDescription == null) continue;
                    if (s.IsSelectable) { if (hh == null) hh = s.SimDescription; }
                    else if (npc == null && (Household.ActiveHousehold == null || s.Household != Household.ActiveHousehold)) npc = s.SimDescription;
                }
                if (hh == null || npc == null) throw new McpException("resortcheckinwarn_force: needs a selectable Sim and an NPC in the world");
                IDictionary d = RfCheckins(m);
                bool ordered = false;
                for (int attempt = 0; attempt < 2 && !ordered; attempt++)
                {
                    d.Clear();
                    object warnA = RfCheckin(2, 1.5f), expB = RfCheckin(2, 3f);
                    if (attempt == 0) { d[hh.SimDescriptionId] = warnA; d[npc.SimDescriptionId] = expB; }
                    else { d[npc.SimDescriptionId] = expB; d[hh.SimDescriptionId] = warnA; }
                    foreach (DictionaryEntry e in d) { ordered = (ulong)e.Key == hh.SimDescriptionId; break; }
                }
                if (!ordered) throw new McpException("resortcheckinwarn_force: the dictionary does not enumerate the warned entry first in either order");
                sRfSw = "resortcheckinwarn"; sRfAfter = null;
                sRfBase = (int[])RfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["warned_sim"] = hh.FullName; r["expired_sim"] = npc.FullName;
                return r;
            }
            if (op == "undo") { bool had = sRfMgr != null; RfCloseUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "trigger")
            {
                if (sRfMgr == null || sRfSw != "resortcheckinwarn") throw new McpException("resortcheckinwarn_force: run op setup first");
                MethodInfo mi = rm.GetMethod("UpdateCheckins", kRfAll, null, Type.EmptyTypes, null);
                if (mi == null) throw new McpException("resortcheckinwarn_force: UpdateCheckins not found");
                sRfBase = (int[])RfCounters().Clone();
                ((RfVoidFn)Delegate.CreateDelegate(typeof(RfVoidFn), sRfMgr, mi))();  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                sRfAfter = (int[])RfCounters().Clone();
                sRfClosedAfter = (bool)RfField(rm, "mClosed").GetValue(sRfMgr);
                sRfCheckinsAfter = RfCheckins(sRfMgr).Count;
                Dictionary<string, object> t = Util.Obj(); t["checkins"] = sRfCheckinsAfter; return t;
            }
            if (op != "read") throw new McpException("resortcheckinwarn_force: op setup|trigger|read|undo");
            return RfRead("resortcheckinwarn", "last-day entry then expired entry, EA's UpdateCheckins");
        }
    }
}
