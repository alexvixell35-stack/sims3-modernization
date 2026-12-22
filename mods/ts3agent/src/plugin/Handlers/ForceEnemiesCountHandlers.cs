using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.Objects.ChallengeDelegates;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // enemiescount_force (repro enemiescount-force, docs/2198): EA's two "have N enemies" progress-text functions walk
    // Relationship.GetMiniRelationships(owner) as Relationship; a MiniRelationship (a Sim known in another world, no live
    // pair) in that list breaks the cast.
    //   {op: "setup"}   gives the active Sim one MiniRelationship (Enemy) to an id nobody has: added to its own
    //                   MiniSimDescription, or to a bare MiniSimDescription put in EA's table when it has none.
    //   {op: "trigger"} calls DreamsAndPromisesDelegateFunctions.HaveNEnemiesCountFunction and
    //                   ChallengeDelegateFunctions.HaveNEnemiesCountFunction by reflection on bare nodes (owner = the
    //                   active Sim, input number 3), and records each answer or exception.
    //   {op: "read"}    line "enemiescount force (switch off|on): wish <answer>, challenge <answer>; would .., wish .., challenge
    //                   .., errors ..; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas. BROKEN = both calls threw
    //                   InvalidCastException and would 29624 went up by 2; FIXED = both returned a string and the wish and
    //                   challenge counters went up by 1 each.
    //   {op: "undo"}    takes the MiniRelationship (and the bare MiniSimDescription) out again.
    public static partial class Handlers
    {
        static void RegisterForceEnemiesCount() { Dispatcher.Register("enemiescount_force", ForceEnemiesCount); }

        const ulong kEncFakeId = 0x7E5E4E4E00C0FFEEUL; // an id no Sim has: GetMiniRelationships finds no live pair for it
        const int kEncWould = 29624, kEncDnp = 29625, kEncCh = 29626, kEncErr = 29627;
        const BindingFlags kEncAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        static Sim sEncSim;
        static MiniSimDescription sEncMsd;
        static MiniRelationship sEncRel;
        static bool sEncAddedMsd, sEncMadeTable;
        static int[] sEncBase, sEncAfter;
        static string sEncDnp, sEncCh;

        static int[] EncCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kEncErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo EncField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kEncAll);
            if (f == null) throw new McpException("enemiescount_force: " + t.Name + "." + name + " not found");
            return f;
        }

        delegate string EncDnpFn(ActiveDreamNode node);
        delegate string EncChFn(ChallengeNode node, Sim owner);
        static string EncCall(Type t, Type[] sig, object[] args)
        {
            MethodInfo m = t.GetMethod("HaveNEnemiesCountFunction", kEncAll, null, sig, null);
            if (m == null) throw new McpException("enemiescount_force: " + t.Name + ".HaveNEnemiesCountFunction not found");
            try
            {
                // typed delegates: MethodInfo.Invoke on the hooked method throws TargetException
                string text = sig.Length == 1 ? ((EncDnpFn)Delegate.CreateDelegate(typeof(EncDnpFn), m))((ActiveDreamNode)args[0])
                    : ((EncChFn)Delegate.CreateDelegate(typeof(EncChFn), m))((ChallengeNode)args[0], (Sim)args[1]);
                return "text \"" + text + "\"";
            }
            catch (Exception e) { return "threw " + e.GetType().Name; }
        }

        // Both swaps in? Patch refuses a method that is already compiled or bound to a delegate; the off arm then shows no "would".
        static string EncHooks()
        {
            const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type f = FindType("Ts3Fixes.Fixes");
            MethodInfo n = f == null ? null : f.GetMethod("EpSwapCount", all);
            Type h = f == null ? null : f.GetNestedType("EnCntHook", all);
            return n == null || h == null ? "?" : (int)n.Invoke(null, new object[] { h }) == 2 ? "in" : "REFUSED";
        }

        static object ForceEnemiesCount(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sEncRel != null; EncUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                EncUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) throw new McpException("enemiescount_force: no active Sim");
                SimDescription sd = sim.SimDescription;
                MiniSimDescription msd = MiniSimDescription.Find(sd.SimDescriptionId);
                if (msd == null)
                {
                    FieldInfo tf = EncField(typeof(MiniSimDescription), "sMiniSims");
                    Dictionary<ulong, MiniSimDescription> table = tf.GetValue(null) as Dictionary<ulong, MiniSimDescription>;
                    if (table == null) { table = new Dictionary<ulong, MiniSimDescription>(); tf.SetValue(null, table); sEncMadeTable = true; }
                    msd = (MiniSimDescription)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(MiniSimDescription));
                    EncField(typeof(MiniSimDescription), "mMiniRelationships").SetValue(msd, new List<MiniRelationship>());
                    table[sd.SimDescriptionId] = msd;
                    sEncAddedMsd = true;
                }
                List<MiniRelationship> rels = EncField(typeof(MiniSimDescription), "mMiniRelationships").GetValue(msd) as List<MiniRelationship>;
                if (rels == null) throw new McpException("enemiescount_force: the MiniSimDescription has no relationship list");
                MiniRelationship rel = new MiniRelationship();
                rel.SimDescriptionId = kEncFakeId;
                rel.CurrentLtr = LongTermRelationshipTypes.Enemy;
                rels.Add(rel);
                sEncSim = sim; sEncMsd = msd; sEncRel = rel; sEncBase = null; sEncAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["bare_msd"] = sEncAddedMsd; r["mini_relationships"] = rels.Count;
                return r;
            }
            if (sEncSim == null || sEncRel == null || sEncSim.HasBeenDestroyed) throw new McpException("enemiescount_force: run op setup first");
            if (op == "trigger")
            {
                ActiveDreamNode dn = (ActiveDreamNode)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ActiveDreamNode));
                DreamNodeInstance di = (DreamNodeInstance)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DreamNodeInstance));
                di.InputNumber = 3;
                EncField(typeof(ActiveNodeBase), "mOwner").SetValue(dn, sEncSim);
                EncField(typeof(ActiveDreamNode), "mNodeInstance").SetValue(dn, di);
                ChallengeNode cn = (ChallengeNode)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ChallengeNode));
                DynamicChallengeSimCircumstance cc = (DynamicChallengeSimCircumstance)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DynamicChallengeSimCircumstance));
                EncField(typeof(DynamicChallengeCircumstance), "mInputNumber").SetValue(cc, 3u);
                EncField(typeof(ChallengeNode), "mParent").SetValue(cn, cc);
                sEncBase = (int[])EncCounters().Clone();
                sEncDnp = EncCall(typeof(DreamsAndPromisesDelegateFunctions), new Type[] { typeof(ActiveDreamNode) }, new object[] { dn });
                sEncCh = EncCall(typeof(ChallengeDelegateFunctions), new Type[] { typeof(ChallengeNode), typeof(Sim) }, new object[] { cn, sEncSim });
                sEncAfter = (int[])EncCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["wish"] = sEncDnp; t["challenge"] = sEncCh;
                return t;
            }
            if (op != "read") throw new McpException("enemiescount_force: op setup|trigger|read|undo");
            if (sEncAfter == null) throw new McpException("enemiescount_force: run op trigger before read");
            int would = sEncAfter[kEncWould] - sEncBase[kEncWould], dnp = sEncAfter[kEncDnp] - sEncBase[kEncDnp];
            int ch = sEncAfter[kEncCh] - sEncBase[kEncCh], err = sEncAfter[kEncErr] - sEncBase[kEncErr];
            bool threw = sEncDnp == "threw InvalidCastException" && sEncCh == "threw InvalidCastException";
            bool texts = sEncDnp.StartsWith("text ") && sEncCh.StartsWith("text ");
            bool? on = ModOn("enemiescount");
            string verdict = err > 0 ? "NOBUG" : threw && would == 2 && dnp == 0 && ch == 0 ? "BROKEN" : texts && dnp == 1 && ch == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "enemiescount force (switch " + (on == true ? "on" : "off") + "): Sim " + sEncSim.FullName + ", wish " + sEncDnp + ", challenge " + sEncCh
                + "; would " + would + ", wish " + dnp + ", challenge " + ch + ", errors " + err + ", hooks " + EncHooks() + "; verdict: " + verdict;
            res["would_29624"] = would; res["wish_29625"] = dnp; res["challenge_29626"] = ch; res["errors_29627"] = err;
            return res;
        }

        static void EncUndo()
        {
            try
            {
                if (sEncMsd != null && sEncRel != null)
                {
                    List<MiniRelationship> rels = EncField(typeof(MiniSimDescription), "mMiniRelationships").GetValue(sEncMsd) as List<MiniRelationship>;
                    if (rels != null) rels.Remove(sEncRel);
                }
                if (sEncAddedMsd && sEncSim != null && sEncSim.SimDescription != null)
                {
                    FieldInfo tf = EncField(typeof(MiniSimDescription), "sMiniSims");
                    Dictionary<ulong, MiniSimDescription> table = tf.GetValue(null) as Dictionary<ulong, MiniSimDescription>;
                    if (table != null && table.ContainsKey(sEncSim.SimDescription.SimDescriptionId) && table[sEncSim.SimDescription.SimDescriptionId] == sEncMsd)
                        table.Remove(sEncSim.SimDescription.SimDescriptionId);
                    if (sEncMadeTable && table != null && table.Count == 0) tf.SetValue(null, null);
                }
            }
            finally
            {
                sEncSim = null; sEncMsd = null; sEncRel = null; sEncAddedMsd = false; sEncMadeTable = false; sEncBase = null; sEncAfter = null;
            }
        }
    }
}
