using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // snorkelshellcount_force (repro snorkelshellcount-force, docs/2151): Snorkeling.GiveObject adds 1 to
    // ScubaDivingSkill.ShellsCollected for every find type, rocks included.
    //   {op: "setup"}   the active Sim (ScubaDiving skill added when missing), a swim location (the world's ocean, else any
    //                   pool) and, for the repro only, Snorkeling.kObjectTypeWeights set to Rock alone (EA's array is put back
    //                   by undo), so the one find is a non-shell.
    //   {op: "trigger"} in one call: a Snorkeling instance made by EA's Singleton for the Sim, the counters and
    //                   ShellsCollected taken, EA's GiveObject called once through a bind-ok delegate (the hooked body), the
    //                   counters and ShellsCollected taken again.
    //   {op: "read"}    line "snorkelshellcount force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's deltas.
    //                   BROKEN = ShellsCollected +1 for a rock and would 28657 up; FIXED = ShellsCollected unchanged and fixed
    //                   28656 up.
    //   {op: "undo"}    EA's weights back, ShellsCollected back to its setup value, the items the calls gave removed.
    public static partial class Handlers
    {
        const int kSsfqFixed = 28656, kSsfqWould = 28657, kSsfqErr = 28658;
        delegate void SsfqGiveFn();
        static Sim sSsfqSim;
        static IGameObject sSsfqLoc;
        static float[] sSsfqWeights;   // EA's array, set aside while the repro forces Rock
        static int sSsfqShellsSetup, sSsfqShellsBase, sSsfqShellsAfter;
        static List<IGameObject> sSsfqItemsBefore;
        static int[] sSsfqBase, sSsfqAfter;
        static string sSsfqFacts;

        static void RegisterForceSnorkelShellCount() { Dispatcher.Register("snorkelshellcount_force", ForceSnorkelShellCount); }

        static Type SsfqType() { return typeof(Ocean).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling"); }

        static int[] SsfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSsfqErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without SnorkelShellCount.cs counters)");
            return c;
        }

        static ScubaDivingSkill SsfqSkill(Sim s)
        {
            return s == null || s.SkillManager == null ? null : s.SkillManager.GetElement(SkillNames.ScubaDiving) as ScubaDivingSkill;
        }

        static object ForceSnorkelShellCount(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type t = SsfqType();
            FieldInfo wf = t == null ? null : t.GetField("kObjectTypeWeights", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                if (sSsfqWeights != null && wf != null) { wf.SetValue(null, sSsfqWeights); u["weights_restored"] = true; }
                sSsfqWeights = null;
                int removed = 0;
                if (sSsfqSim != null && !sSsfqSim.HasBeenDestroyed)
                {
                    ScubaDivingSkill sk = SsfqSkill(sSsfqSim);
                    if (sk != null) sk.ShellsCollected = sSsfqShellsSetup;
                    if (sSsfqItemsBefore != null && sSsfqSim.Inventory != null)
                        foreach (IGameObject o in sSsfqSim.Inventory.FindAll<IGameObject>(false))
                            if (o != null && !sSsfqItemsBefore.Contains(o) && sSsfqSim.Inventory.TryToRemove(o)) { o.Destroy(); removed++; }
                }
                sSsfqItemsBefore = null; sSsfqAfter = null;
                u["items_removed"] = removed;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Util.ActiveSim();
                if (sim == null || sim.HasBeenDestroyed || sim.SkillManager == null || sim.Inventory == null) throw new McpException("snorkelshellcount_force: no active Sim");
                if (t == null || wf == null) throw new McpException("snorkelshellcount_force: Snorkeling or its kObjectTypeWeights not found");
                IGameObject loc = Ocean.Singleton;
                if (loc == null) foreach (Pool p in Sims3.Gameplay.Queries.GetObjects<Pool>()) { loc = p; break; }
                if (loc == null) throw new McpException("snorkelshellcount_force: no ocean and no pool in this world");
                ScubaDivingSkill sk = SsfqSkill(sim);
                bool added = false;
                if (sk == null) { sk = sim.SkillManager.AddElement(SkillNames.ScubaDiving) as ScubaDivingSkill; added = sk != null; }
                if (sk == null) throw new McpException("snorkelshellcount_force: the game refused the ScubaDiving skill");
                sSsfqSim = sim; sSsfqLoc = loc; sSsfqShellsSetup = sk.ShellsCollected; sSsfqBase = null; sSsfqAfter = null;
                sSsfqItemsBefore = sim.Inventory.FindAll<IGameObject>(false);
                if (sSsfqWeights == null) sSsfqWeights = wf.GetValue(null) as float[];
                wf.SetValue(null, new float[] { 1f, 0f, 0f, 0f, 0f });  // Rock, Gem, Shell, Object, Gnome: Rock only (repro)
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["location"] = loc.GetType().Name; r0["skill_added"] = added; r0["shells_collected"] = sk.ShellsCollected;
                return r0;
            }
            if (sSsfqSim == null || sSsfqSim.HasBeenDestroyed) throw new McpException("snorkelshellcount_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo single = t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
                MethodInfo give = t.GetMethod("GiveObject", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (def == null || give == null) throw new McpException("snorkelshellcount_force: Snorkeling.Singleton or GiveObject not found");
                InteractionInstance inst = def.CreateInstance(sSsfqLoc, sSsfqSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (inst == null) throw new McpException("snorkelshellcount_force: Snorkeling.Singleton made no instance");
                SsfqGiveFn fn = (SsfqGiveFn)Delegate.CreateDelegate(typeof(SsfqGiveFn), inst, give);  // bind-ok: Snorkeling's own (DeclaredOnly) method; Invoke on the swapped body throws TargetException
                ScubaDivingSkill sk = SsfqSkill(sSsfqSim);
                sSsfqShellsBase = sk == null ? -1 : sk.ShellsCollected;
                sSsfqBase = (int[])SsfqCounters().Clone();
                fn();
                sSsfqAfter = (int[])SsfqCounters().Clone();
                sSsfqShellsAfter = sk == null ? -1 : sk.ShellsCollected;
                sSsfqFacts = "location " + sSsfqLoc.GetType().Name + ", find forced to Rock, ShellsCollected " + sSsfqShellsBase + " -> " + sSsfqShellsAfter;
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sSsfqFacts;
                return tr;
            }
            if (op != "read") throw new McpException("snorkelshellcount_force: op setup|trigger|read|undo");
            if (sSsfqAfter == null) throw new McpException("snorkelshellcount_force: run op trigger before read");
            int would = sSsfqAfter[kSsfqWould] - sSsfqBase[kSsfqWould], fixd = sSsfqAfter[kSsfqFixed] - sSsfqBase[kSsfqFixed], err = sSsfqAfter[kSsfqErr] - sSsfqBase[kSsfqErr];
            int shells = sSsfqShellsAfter - sSsfqShellsBase;
            bool? on = ModOn("snorkelshellcount");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && shells == 1 ? "BROKEN" : fixd > 0 && would == 0 && shells == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "snorkelshellcount force (switch " + (on == true ? "on" : "off") + "): " + sSsfqSim.FullName + ", " + sSsfqFacts
                + "; rock counted as a shell " + would + ", fix uncounted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSsfqWould] = would; res["fixed_" + kSsfqFixed] = fixd; res["errors_" + kSsfqErr] = err; res["shells_delta"] = shells;
            return res;
        }
    }
}
