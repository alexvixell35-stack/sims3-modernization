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
        const int kSsfFixed = 28656, kSsfWould = 28657, kSsfErr = 28658;
        delegate void SsfGiveFn();
        static Sim sSsfSim;
        static IGameObject sSsfLoc;
        static float[] sSsfWeights;   // EA's array, set aside while the repro forces Rock
        static int sSsfShellsSetup, sSsfShellsBase, sSsfShellsAfter;
        static List<IGameObject> sSsfItemsBefore;
        static int[] sSsfBase, sSsfAfter;
        static string sSsfFacts;

        static void RegisterForceSnorkelShellCount() { Dispatcher.Register("snorkelshellcount_force", ForceSnorkelShellCount); }

        static Type SsfType() { return typeof(Ocean).Assembly.GetType("Sims3.Gameplay.Pools.Snorkeling"); }

        static int[] SsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without SnorkelShellCount.cs counters)");
            return c;
        }

        static ScubaDivingSkill SsfSkill(Sim s)
        {
            return s == null || s.SkillManager == null ? null : s.SkillManager.GetElement(SkillNames.ScubaDiving) as ScubaDivingSkill;
        }

        static object ForceSnorkelShellCount(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type t = SsfType();
            FieldInfo wf = t == null ? null : t.GetField("kObjectTypeWeights", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                if (sSsfWeights != null && wf != null) { wf.SetValue(null, sSsfWeights); u["weights_restored"] = true; }
                sSsfWeights = null;
                int removed = 0;
                if (sSsfSim != null && !sSsfSim.HasBeenDestroyed)
                {
                    ScubaDivingSkill sk = SsfSkill(sSsfSim);
                    if (sk != null) sk.ShellsCollected = sSsfShellsSetup;
                    if (sSsfItemsBefore != null && sSsfSim.Inventory != null)
                        foreach (IGameObject o in sSsfSim.Inventory.FindAll<IGameObject>(false))
                            if (o != null && !sSsfItemsBefore.Contains(o) && sSsfSim.Inventory.TryToRemove(o)) { o.Destroy(); removed++; }
                }
                sSsfItemsBefore = null; sSsfAfter = null;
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
                ScubaDivingSkill sk = SsfSkill(sim);
                bool added = false;
                if (sk == null) { sk = sim.SkillManager.AddElement(SkillNames.ScubaDiving) as ScubaDivingSkill; added = sk != null; }
                if (sk == null) throw new McpException("snorkelshellcount_force: the game refused the ScubaDiving skill");
                sSsfSim = sim; sSsfLoc = loc; sSsfShellsSetup = sk.ShellsCollected; sSsfBase = null; sSsfAfter = null;
                sSsfItemsBefore = sim.Inventory.FindAll<IGameObject>(false);
                if (sSsfWeights == null) sSsfWeights = wf.GetValue(null) as float[];
                wf.SetValue(null, new float[] { 1f, 0f, 0f, 0f, 0f });  // Rock, Gem, Shell, Object, Gnome: Rock only (repro)
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["location"] = loc.GetType().Name; r0["skill_added"] = added; r0["shells_collected"] = sk.ShellsCollected;
                return r0;
            }
            if (sSsfSim == null || sSsfSim.HasBeenDestroyed) throw new McpException("snorkelshellcount_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo single = t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                InteractionDefinition def = single == null ? null : single.GetValue(null) as InteractionDefinition;
                MethodInfo give = t.GetMethod("GiveObject", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (def == null || give == null) throw new McpException("snorkelshellcount_force: Snorkeling.Singleton or GiveObject not found");
                InteractionInstance inst = def.CreateInstance(sSsfLoc, sSsfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (inst == null) throw new McpException("snorkelshellcount_force: Snorkeling.Singleton made no instance");
                SsfGiveFn fn = (SsfGiveFn)Delegate.CreateDelegate(typeof(SsfGiveFn), inst, give);  // bind-ok: Snorkeling's own (DeclaredOnly) method; Invoke on the swapped body throws TargetException
                ScubaDivingSkill sk = SsfSkill(sSsfSim);
                sSsfShellsBase = sk == null ? -1 : sk.ShellsCollected;
                sSsfBase = (int[])SsfCounters().Clone();
                fn();
                sSsfAfter = (int[])SsfCounters().Clone();
                sSsfShellsAfter = sk == null ? -1 : sk.ShellsCollected;
                sSsfFacts = "location " + sSsfLoc.GetType().Name + ", find forced to Rock, ShellsCollected " + sSsfShellsBase + " -> " + sSsfShellsAfter;
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sSsfFacts;
                return tr;
            }
            if (op != "read") throw new McpException("snorkelshellcount_force: op setup|trigger|read|undo");
            if (sSsfAfter == null) throw new McpException("snorkelshellcount_force: run op trigger before read");
            int would = sSsfAfter[kSsfWould] - sSsfBase[kSsfWould], fixd = sSsfAfter[kSsfFixed] - sSsfBase[kSsfFixed], err = sSsfAfter[kSsfErr] - sSsfBase[kSsfErr];
            int shells = sSsfShellsAfter - sSsfShellsBase;
            bool? on = ModOn("snorkelshellcount");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && shells == 1 ? "BROKEN" : fixd > 0 && would == 0 && shells == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "snorkelshellcount force (switch " + (on == true ? "on" : "off") + "): " + sSsfSim.FullName + ", " + sSsfFacts
                + "; rock counted as a shell " + would + ", fix uncounted " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSsfWould] = would; res["fixed_" + kSsfFixed] = fixd; res["errors_" + kSsfErr] = err; res["shells_delta"] = shells;
            return res;
        }
    }
}
