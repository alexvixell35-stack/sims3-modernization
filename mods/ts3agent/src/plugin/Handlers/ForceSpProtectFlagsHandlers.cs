using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // spprotectflags_force (repro spprotectflags-force, docs/4000): EA's MiniSimDescription.ProtectionFlags ORs plain enum
    // values, so a Sim protected only by a role or job (FullFromOccupationJob = 3) reads as "partial from player" too.
    //   {op: "setup"}   picks an NPC (human, in a normal household, not the active one) whose mini holds neither
    //                   PartialFromPlayer nor FullFromOccupationJob and adds FullFromOccupationJob with EA's AddProtection
    //                   (what Role.ProtectSimFromStoryProgression does); "undo" removes it.
    //   {op: "trigger"} reads EA's ProtectionFlags getter once; the counters are taken right around that synchronous call.
    //   {op: "read"}    line "spprotectflags force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = value 3, EA's "partial from player" test true, would counter up; FIXED = value 2, the test
    //                   false, "full" test still true, fixed counter up.
    //   {op: "undo"}    removes the protection setup added.
    public static partial class Handlers
    {
        static void RegisterForceSpProtectFlags() { Dispatcher.Register("spprotectflags_force", ForceSpProtectFlags); }

        static SimDescription sSpfqSd;
        static bool sSpfqAdded;
        static int[] sSpfqBase, sSpfqAfter;
        static int sSpfqValue = -1;
        const int kSpfqWould = 37600, kSpfqFixed = 37601, kSpfqErr = 37602;

        static int[] SpfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSpfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static List<MiniSimDescription.ProtectionFlag> SpfqList(MiniSimDescription m)
        {
            FieldInfo f = typeof(MiniSimDescription).GetField("mProtectionFlags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return f == null ? null : f.GetValue(m) as List<MiniSimDescription.ProtectionFlag>;
        }

        static object ForceSpProtectFlags(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                SpfqUndo();
                SimDescription pick = null;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h == Household.ActiveHousehold) continue;
                    foreach (SimDescription sd in h.SimDescriptions)
                    {
                        if (sd == null || !sd.IsHuman) continue;
                        List<MiniSimDescription.ProtectionFlag> l = SpfqList(sd.GetMiniSimForProtection());
                        if (l == null || l.Contains(MiniSimDescription.ProtectionFlag.PartialFromPlayer) || l.Contains(MiniSimDescription.ProtectionFlag.FullFromOccupationJob)) continue;
                        pick = sd; break;
                    }
                    if (pick != null) break;
                }
                if (pick == null) throw new McpException("spprotectflags_force: no NPC Sim without a player or role/job protection");
                pick.GetMiniSimForProtection().AddProtection(MiniSimDescription.ProtectionFlag.FullFromOccupationJob);
                sSpfqSd = pick; sSpfqAdded = true;
                sSpfqBase = (int[])SpfqCounters().Clone(); sSpfqAfter = null; sSpfqValue = -1;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["added"] = "FullFromOccupationJob";
                return r;
            }
            if (op == "undo") { bool had = sSpfqAdded; SpfqUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sSpfqSd == null || sSpfqBase == null) throw new McpException("spprotectflags_force: run op setup first");
            if (op == "trigger")
            {
                MiniSimDescription m = sSpfqSd.GetMiniSimForProtection();
                sSpfqBase = (int[])SpfqCounters().Clone(); // deltas of this one synchronous read only
                sSpfqValue = (int)m.ProtectionFlags;
                sSpfqAfter = (int[])SpfqCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["value"] = sSpfqValue;
                return t;
            }
            if (op != "read") throw new McpException("spprotectflags_force: op setup|trigger|read|undo");
            if (sSpfqAfter == null) throw new McpException("spprotectflags_force: run op trigger before read");
            int would = sSpfqAfter[kSpfqWould] - sSpfqBase[kSpfqWould], fixd = sSpfqAfter[kSpfqFixed] - sSpfqBase[kSpfqFixed], err = sSpfqAfter[kSpfqErr] - sSpfqBase[kSpfqErr];
            bool partial = (sSpfqValue & 1) == 1, full = (sSpfqValue & 3) != 0;
            bool? on = ModOn("spprotectflags");
            string verdict = err > 0 || !full ? "NOBUG" : partial && would > 0 && fixd == 0 ? "BROKEN" : !partial && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spprotectflags force (switch " + (on == true ? "on" : "off") + "): " + sSpfqSd.FullName + " protected by a role/job only, ProtectionFlags = "
                + sSpfqValue + ", partial-from-player test " + partial + ", full test " + full + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_37600"] = would; res["fixed_37601"] = fixd; res["errors_37602"] = err;
            return res;
        }

        static void SpfqUndo()
        {
            if (sSpfqAdded && sSpfqSd != null)
            {
                MiniSimDescription m = MiniSimDescription.Find(sSpfqSd.SimDescriptionId);
                if (m != null) m.RemoveProtection(MiniSimDescription.ProtectionFlag.FullFromOccupationJob);
            }
            sSpfqAdded = false;
        }
    }
}
