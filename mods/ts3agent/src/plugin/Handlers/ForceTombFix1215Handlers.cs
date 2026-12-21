using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // disarmskill_force / canopicjars_force (repros disarmskill-force / canopicjars-force, docs/2062, TombFix1215.cs).
    //   {op: "setup"}   disarmskill: an NPC whose Handiness level is not 2. canopicjars: an NPC given 6 canopic jars made with
    //                   EA's Relic.CreateCollectableRelic(ConopicJars, Egypt) (the debug AmysTest path) in its inventory.
    //                   canopicjars uses the selected Sim (Sim.TryAddObjectToInventory, as the mummyjarcount repro does; an NPC's
    //                   Inventory.TryToAdd refused the jars in m1221d) with one relic seed per jar; the repro keeps canopicjarshh
    //                   on in both arms so the household Sim is in the fix's scope.
    //   {op: "trigger"} disarmskill: the fix's own Disarm.Run registration (Fixes.Tb15Claim, what the Run pre-hook does), then
    //                   EA's Skill.GetSkillLevel(Sim, Handiness) (the call Disarm.Run makes and drops), then the chance EA's
    //                   LinearInterpolate(0, max, level0, level10, 2f) returns from the two tunables, then Fixes.Tb15Release
    //                   (EA's numbers back). canopicjars: EA's Sarcophagus.GetMummyIngredients(npc, setInUse: true) on a
    //                   Sarcophagus made without a constructor (the method reads only the Sim's inventory).
    //   {op: "read"}    line "<switch> force (switch off|on): <facts>; would n, fixed n, errors n; verdict: BROKEN|FIXED|NOBUG".
    //   {op: "undo"}    canopicjars: the jars are set not in use, taken out of the inventory and destroyed.
    public static partial class Handlers
    {
        static string sTffSw;
        static Sim sTffSim;
        static readonly List<CollectableRelic> sTffJars = new List<CollectableRelic>();
        static int[] sTffBase, sTffAfter;
        static string sTffFacts;
        static bool sTffBug, sTffFix;

        static void RegisterForceTombFix1215()
        {
            Dispatcher.Register("disarmskill_force", delegate(Args a) { return ForceTombFix("disarmskill", a); });
            Dispatcher.Register("canopicjars_force", delegate(Args a) { return ForceTombFix("canopicjars", a); });
        }

        static int[] TffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 23969) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo TffFixesMethod(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                if (t == null) continue;
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim) }, null);
                if (m != null) return m;
            }
            throw new McpException("disarmskill_force: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static Sim TffNpc(Predicate<Sim> ok)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                if (ok(s)) return s;
            }
            return null;
        }

        static void TffUndo()
        {
            foreach (CollectableRelic j in sTffJars)
            {
                if (j == null || j.HasBeenDestroyed) continue;
                if (sTffSim != null && !sTffSim.HasBeenDestroyed && sTffSim.Inventory != null)
                {
                    sTffSim.Inventory.SetNotInUse(j);
                    sTffSim.Inventory.TryToRemove(j);
                }
                j.Destroy();
            }
            sTffJars.Clear();
        }

        static object ForceTombFix(string sw, Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                TffUndo();
                sTffSw = sw; sTffSim = null; sTffBase = null; sTffAfter = null; sTffFacts = null;
                if (sw == "disarmskill")
                {
                    sTffSim = TffNpc(delegate(Sim s) { return s.SkillManager != null && s.SkillManager.GetSkillLevel(SkillNames.Handiness) != 2; });
                    if (sTffSim == null) throw new McpException("disarmskill_force: no NPC Sim with a Handiness level other than 2");
                }
                else
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP1)) throw new McpException("canopicjars_force needs World Adventures (EP1)");
                    sTffSim = PlumbBob.SelectedActor;
                    if (sTffSim == null || sTffSim.Inventory == null) throw new McpException("canopicjars_force: no selected Sim with an inventory");
                    // jars the Sim already holds are set free first, so EA counts exactly the six below plus those
                    foreach (CollectableRelic j in sTffSim.Inventory.FindAll<CollectableRelic>(false))
                        if (j != null && j.RelicCollectionType == CollectableRelicType.ConopicJars && sTffSim.Inventory.GetInUse(j)) sTffSim.Inventory.SetNotInUse(j);
                    string why = null;
                    for (int i = 0; i < 6 && why == null; i++)
                    {
                        CollectableRelic j = Relic.CreateCollectableRelic(CollectableRelicType.ConopicJars, RelicCultureType.Egypt, 1215 + i);
                        if (j == null) { why = "EA made no canopic jar"; break; }
                        if (!sTffSim.TryAddObjectToInventory(j)) { why = "jar " + (i + 1) + " not added to " + sTffSim.FullName + "'s inventory (EA destroyed it)"; break; }
                        sTffJars.Add(j);
                    }
                    if (why == null && TffFreeJars() < 6) why = "only " + TffFreeJars() + " free canopic jars after adding six";
                    if (why != null)
                    {
                        TffUndo();
                        throw new McpException("canopicjars_force: " + why);
                    }
                }
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sTffSim.FullName; r["jars"] = sTffJars.Count;
                return r;
            }
            if (op == "undo") { int n = sTffJars.Count; TffUndo(); Dictionary<string, object> u = Util.Obj(); u["jars_removed"] = n; return u; }
            if (sTffSw != sw || sTffSim == null) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sTffBase = (int[])TffCounters().Clone();
                if (sw == "disarmskill") TffDisarm(); else TffJars();
                Dictionary<string, object> t = Util.Obj();
                t["facts"] = sTffFacts;
                return t;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sTffAfter == null || sTffBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = sw == "disarmskill" ? 23960 : 23964;
            int would = sTffAfter[w] - sTffBase[w], fix = sTffAfter[w + 1] - sTffBase[w + 1], err = sTffAfter[w + 2] - sTffBase[w + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sTffBug ? "BROKEN" : fix > 0 && would == 0 && sTffFix ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sTffFacts + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_" + w] = would; res["fixed_" + (w + 1)] = fix; res["errors_" + (w + 2)] = err;
            return res;
        }

        static void TffDisarm()
        {
            Type dis = typeof(TombTrap).GetNestedType("Disarm", BindingFlags.Public | BindingFlags.NonPublic);
            BindingFlags st = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f0 = dis == null ? null : dis.GetField("kChanceToFailDisarmingForHandinessLevel0", st);
            FieldInfo f10 = dis == null ? null : dis.GetField("kChanceToFailDisarmingForHandinessLevel10", st);
            if (f0 == null || f10 == null) throw new McpException("disarmskill_force: TombTrap.Disarm tunables not found");
            MethodInfo claim = TffFixesMethod("Tb15Claim"), release = TffFixesMethod("Tb15Release");
            float o0 = (float)f0.GetValue(null), o10 = (float)f10.GetValue(null);
            float max = SkillManager.GetMaximumSupportedSkillLevel(SkillNames.Handiness);
            if (max <= 0f) throw new McpException("disarmskill_force: Handiness max level 0");
            bool claimed = (bool)claim.Invoke(null, new object[] { sTffSim });
            uint level;
            float chance;
            try
            {
                level = Skill.GetSkillLevel(sTffSim, SkillNames.Handiness);  // Disarm.Run's dropped call (hooked)
                float a0 = (float)f0.GetValue(null), a10 = (float)f10.GetValue(null);
                chance = a0 + (a10 - a0) * (2f / max);  // EA's LinearInterpolate(0, max, level0, level10, 2f)
            }
            finally { if (claimed) release.Invoke(null, new object[] { sTffSim }); }
            sTffAfter = (int[])TffCounters().Clone();
            float ea2 = o0 + (o10 - o0) * (2f / max), want = o0 + (o10 - o0) * (Math.Min(level, (uint)max) / max);
            sTffBug = claimed && level != 2 && Math.Abs(chance - ea2) < 0.0001f;
            sTffFix = claimed && level != 2 && Math.Abs(chance - want) < 0.0001f;
            sTffFacts = sTffSim.FullName + " Handiness " + level + " (registered " + claimed + "): disarm fail chance " + chance + " (EA's level-2 value " + ea2
                + ", the Sim's level " + want + "); tunables after " + f0.GetValue(null) + " / " + f10.GetValue(null);
        }

        static void TffJars()
        {
            MethodInfo gm = typeof(Sarcophagus).GetMethod("GetMummyIngredients", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Sim), typeof(bool) }, null);
            if (gm == null) throw new McpException("canopicjars_force: Sarcophagus.GetMummyIngredients not found");
            int free0 = TffFreeJars();
            TffJarsFn call = (TffJarsFn)Delegate.CreateDelegate(typeof(TffJarsFn), FormatterServices.GetUninitializedObject(typeof(Sarcophagus)), gm);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            List<CollectableRelic> list = call(sTffSim, true);
            sTffAfter = (int[])TffCounters().Clone();
            int n = list == null ? -1 : list.Count, inUse = free0 - TffFreeJars();
            // Off arm: EA's list holds every free jar. In a build with mummyjarcount too (the same bug, a step of the same
            // shared hook, SarcJarsShared.cs) that step may already have cut the list to five; this fix's would counter is
            // decided from EA's own count either way, so the off verdict reads the jars EA saw (free0). "In use" counts
            // inventory entries: n1221a marked all 12 jars (EA's SetInUse on a stacked jar marks its stack), so only
            // "at least five" is tested.
            sTffBug = free0 > 5 && inUse >= 5 && n >= 5;
            sTffFix = free0 > 5 && n == 5 && inUse >= 5;
            sTffFacts = sTffSim.FullName + " with " + free0 + " free canopic jars: GetMummyIngredients(setInUse) list " + n + ", set in use " + inUse;
        }

        delegate List<CollectableRelic> TffJarsFn(Sim sim, bool setInUse);

        static int TffFreeJars()
        {
            int n = 0;
            foreach (CollectableRelic j in sTffSim.Inventory.FindAll<CollectableRelic>(true)) if (j.RelicCollectionType == CollectableRelicType.ConopicJars) n++;
            return n;
        }
    }
}
