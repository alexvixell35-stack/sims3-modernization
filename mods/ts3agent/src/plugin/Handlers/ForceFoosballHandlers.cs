using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repro for docs/6501 (foosballteams_force, ops setup|trigger|read|undo): two NPCs without The Hustler and without wings,
    // both Foosball skill 5, one in each team of a free table (the repro buys it); trigger asks EA's GetWinnersAndLosers for 1000
    // points. BROKEN = team A, equal on paper, wins under 10% (team B's skill counted as hustlers); FIXED = 40% to 60%. No game is
    // played. undo empties the teams and takes the skill back.
    public static partial class Handlers
    {
        delegate void FbfPointFn(out FoosballTable.FoosballTeam winner, out FoosballTable.FoosballTeam loser);
        const int kFbfPoints = 1000;
        static Sim sFbfA, sFbfB;
        static bool sFbfSkillA, sFbfSkillB;
        static FoosballTable sFbfTable;
        static int sFbfWinsA;
        static int[] sFbfBase;

        static void RegisterForceFoosball() { Dispatcher.Register("foosballteams_force", ForceFoosball); }

        static FoosballTable.FoosballTeam FbfTeam(string name)
        {
            FieldInfo f = typeof(FoosballTable).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("foosballteams_force: FoosballTable." + name + " not found");
            return (FoosballTable.FoosballTeam)f.GetValue(sFbfTable);
        }

        static object ForceFoosball(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFbfTable != null; FbfUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FbfUndo();
                foreach (FoosballTable t in Sims3.Gameplay.Queries.GetObjects<FoosballTable>())
                    if (t != null && t.InWorld && !t.InUse) { sFbfTable = t; if (FbfTeam("TeamA").NumPlayers + FbfTeam("TeamB").NumPlayers == 0) break; sFbfTable = null; }
                if (sFbfTable == null) throw new McpException("foosballteams_force: no free foosball table (the repro's buy_object step buys one)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.IsSelectable || s.SkillManager == null
                        || s.SimDescription.IsFairy || s.HasTrait(TraitNames.TheHustler) || s.SkillManager.GetSkillLevel(SkillNames.Foosball) > 0) continue;
                    if (sFbfA == null) sFbfA = s; else { sFbfB = s; break; }
                }
                if (sFbfB == null) { FbfUndo(); throw new McpException("foosballteams_force: not enough NPCs without Foosball skill"); }
                sFbfSkillA = FbfSkill(sFbfA); sFbfSkillB = FbfSkill(sFbfB);
                FbfTeam("TeamA").TeamMembers.Add(sFbfA);
                FbfTeam("TeamB").TeamMembers.Add(sFbfB);
                r["a"] = sFbfA.FullName; r["b"] = sFbfB.FullName;
                return r;
            }
            if (sFbfTable == null) throw new McpException("foosballteams_force: run op setup first");
            if (op == "trigger")
            {
                sFbfBase = (int[])c.Clone();
                MethodInfo m = typeof(FoosballTable).GetMethod("GetWinnersAndLosers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("foosballteams_force: GetWinnersAndLosers not found");
                FbfPointFn f = (FbfPointFn)Delegate.CreateDelegate(typeof(FbfPointFn), sFbfTable, m);  // bind-ok: EA's concrete private method (hooked: Invoke throws TargetException)
                FoosballTable.FoosballTeam win, lose, teamA = FbfTeam("TeamA");
                sFbfWinsA = 0;
                for (int i = 0; i < kFbfPoints; i++) { f(out win, out lose); if (win == teamA) sFbfWinsA++; }
                r["winsA"] = sFbfWinsA;
                return r;
            }
            if (op != "read") throw new McpException("foosballteams_force: op setup|trigger|read|undo");
            if (sFbfBase == null) throw new McpException("foosballteams_force: run op trigger first");
            int would = c[54020] - sFbfBase[54020], fixd = c[54021] - sFbfBase[54021], err = c[54022] - sFbfBase[54022];
            bool broken = sFbfWinsA < kFbfPoints / 10, ok = sFbfWinsA > kFbfPoints * 4 / 10 && sFbfWinsA < kFbfPoints * 6 / 10;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = "foosballteams force (switch " + (ModOn("foosballteams") == true ? "on" : "off") + "): equal teams, no hustler, team A wins " + sFbfWinsA + " of " + kFbfPoints
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Foosball level 5 for the test; true when the skill was not there before.
        static bool FbfSkill(Sim s)
        {
            bool had = s.SkillManager.GetElement(SkillNames.Foosball) != null;
            if (!had) s.SkillManager.AddElement(SkillNames.Foosball);
            Skill k = s.SkillManager.GetElement(SkillNames.Foosball);
            if (k == null) { FbfUndo(); throw new McpException("foosballteams_force: could not add the Foosball skill"); }
            k.ForceSkillLevelUp(5);
            return !had;
        }

        static void FbfUndo()
        {
            if (sFbfTable != null && !sFbfTable.HasBeenDestroyed)
            {
                if (sFbfA != null) FbfTeam("TeamA").TeamMembers.Remove(sFbfA);
                if (sFbfB != null) FbfTeam("TeamB").TeamMembers.Remove(sFbfB);
            }
            if (sFbfSkillA && sFbfA != null && !sFbfA.HasBeenDestroyed) sFbfA.SkillManager.RemoveElement(SkillNames.Foosball);
            if (sFbfSkillB && sFbfB != null && !sFbfB.HasBeenDestroyed) sFbfB.SkillManager.RemoveElement(SkillNames.Foosball);
            sFbfA = null; sFbfB = null; sFbfSkillA = false; sFbfSkillB = false; sFbfTable = null; sFbfWinsA = 0; sFbfBase = null;
        }
    }
}
