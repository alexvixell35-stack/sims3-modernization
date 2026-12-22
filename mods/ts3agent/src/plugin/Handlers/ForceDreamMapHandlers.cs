using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // dreammap_force (repro dreammap-force, docs/4502): every Sim's Future skill shares the prototype's DreamsHadMap, so a
    // dream/outcome pair one Sim has had never counts for another (FutureSkill.UpdateUniqueDreamsHad).
    //   {op: "setup"}   picks two instantiated human Sims without the Future skill and gives each one with EA's
    //                   SkillManager.AddElement (EA's Clone of the prototype); "undo" removes them. Needs Into the Future.
    //   {op: "trigger"} picks the first dream key Sim A has not had, runs EA's UpdateUniqueDreamsHad(key) on Sim A, then on
    //                   Sim B, and reads Sim B's unique-dream count before and after.
    //   {op: "read"}    line "dreammap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = maps shared, Sim B's count did not rise; FIXED = own maps, Sim B's count rose by 1.
    //   {op: "undo"}    removes the Future skills setup added.
    public static partial class Handlers
    {
        static void RegisterForceDreamMap() { Dispatcher.Register("dreammap_force", ForceDreamMap); }

        static Sim sDmfA, sDmfB;
        static int[] sDmfBase, sDmfAfter;
        static int sDmfKey = -1, sDmfB0, sDmfB1;
        static bool sDmfShared;
        const int kDmfCloneFixed = 40620, kDmfCloneWould = 40621, kDmfErr = 40626;

        static int[] DmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kDmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FutureSkill DmfSkill(Sim s) { return s != null && s.SkillManager != null ? s.SkillManager.GetElement(SkillNames.Future) as FutureSkill : null; }

        static object ForceDreamMap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                DmfUndo();
                if (SkillManager.GetStaticSkill(SkillNames.Future) == null) throw new McpException("dreammap_force: no Future skill (Into the Future not installed)");
                sDmfBase = (int[])DmfCounters().Clone();
                List<Sim> got = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (got.Count >= 2) break;
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove
                        || s.SkillManager == null || s.SkillManager.HasElement(SkillNames.Future)) continue;
                    if (s.SkillManager.AddElement(SkillNames.Future) is FutureSkill) got.Add(s);
                }
                if (got.Count < 2) { sDmfA = got.Count > 0 ? got[0] : null; DmfUndo(); throw new McpException("dreammap_force: fewer than two teen-or-older human Sims could take the Future skill"); }
                sDmfA = got[0]; sDmfB = got[1];
                sDmfAfter = null; sDmfKey = -1;
                Dictionary<string, object> r = Util.Obj();
                r["sim_a"] = sDmfA.FullName; r["sim_b"] = sDmfB.FullName;
                return r;
            }
            if (op == "undo") { DmfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            FutureSkill fa = DmfSkill(sDmfA), fb = DmfSkill(sDmfB);
            if (fa == null || fb == null) throw new McpException("dreammap_force: run op setup first");
            if (op == "trigger")
            {
                sDmfShared = ReferenceEquals(fa.DreamsHadMap, fb.DreamsHadMap);
                sDmfKey = -1;
                for (int i = 0; i < fa.DreamsHadMap.Length; i++) if (!fa.DreamsHadMap[i]) { sDmfKey = i; break; }
                if (sDmfKey < 0) throw new McpException("dreammap_force: Sim A's map is full");
                fa.UpdateUniqueDreamsHad(sDmfKey);
                sDmfB0 = fb.UniqueDigitalDream;
                fb.UpdateUniqueDreamsHad(sDmfKey);
                sDmfB1 = fb.UniqueDigitalDream;
                sDmfAfter = (int[])DmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["key"] = sDmfKey; t["shared"] = sDmfShared; t["b_before"] = sDmfB0; t["b_after"] = sDmfB1;
                return t;
            }
            if (op != "read") throw new McpException("dreammap_force: op setup|trigger|read|undo");
            if (sDmfAfter == null) throw new McpException("dreammap_force: run op trigger before read");
            int would = sDmfAfter[kDmfCloneWould] - sDmfBase[kDmfCloneWould], fixd = sDmfAfter[kDmfCloneFixed] - sDmfBase[kDmfCloneFixed], err = sDmfAfter[kDmfErr] - sDmfBase[kDmfErr];
            bool? on = ModOn("dreammap");
            int rise = sDmfB1 - sDmfB0;
            string verdict = err > 0 ? "NOBUG" : sDmfShared && rise == 0 && would > 0 ? "BROKEN" : !sDmfShared && rise == 1 && fixd > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "dreammap force (switch " + (on == true ? "on" : "off") + "): " + sDmfA.FullName + " and " + sDmfB.FullName + " given the Future skill, maps shared "
                + sDmfShared + ", dream key " + sDmfKey + " had by A then B, B's unique dreams " + sDmfB0 + " -> " + sDmfB1 + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_40621"] = would; res["fixed_40620"] = fixd; res["errors_40626"] = err;
            return res;
        }

        static void DmfUndo()
        {
            foreach (Sim s in new Sim[] { sDmfA, sDmfB })
                if (s != null && !s.HasBeenDestroyed && s.SkillManager != null && s.SkillManager.HasElement(SkillNames.Future)) s.SkillManager.RemoveElement(SkillNames.Future);
            sDmfA = null; sDmfB = null;
        }
    }
}
