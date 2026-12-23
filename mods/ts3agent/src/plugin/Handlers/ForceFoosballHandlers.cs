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
        delegate void FbfwPointFn(out FoosballTable.FoosballTeam winner, out FoosballTable.FoosballTeam loser);
        const int kFbfwPoints = 1000;
        static Sim sFbfwA, sFbfwB;
        static bool sFbfwSkillA, sFbfwSkillB;
        static FoosballTable sFbfwTable;
        static int sFbfwWinsA;
        static int[] sFbfwBase;

        static void RegisterForceFoosball() { Dispatcher.Register("foosballteams_force", ForceFoosball); }

        static FoosballTable.FoosballTeam FbfwTeam(string name)
        {
            FieldInfo f = typeof(FoosballTable).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new McpException("foosballteams_force: FoosballTable." + name + " not found");
            return (FoosballTable.FoosballTeam)f.GetValue(sFbfwTable);
        }

        static object ForceFoosball(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFbfwTable != null; FbfwUndo(); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 54022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "setup")
            {
                FbfwUndo();
                foreach (FoosballTable t in Sims3.Gameplay.Queries.GetObjects<FoosballTable>())
                    if (t != null && t.InWorld && !t.InUse) { sFbfwTable = t; if (FbfwTeam("TeamA").NumPlayers + FbfwTeam("TeamB").NumPlayers == 0) break; sFbfwTable = null; }
                if (sFbfwTable == null) throw new McpException("foosballteams_force: no free foosball table (the repro's buy_object step buys one)");
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.IsSelectable || s.SkillManager == null
                        || s.SimDescription.IsFairy || s.HasTrait(TraitNames.TheHustler) || s.SkillManager.GetSkillLevel(SkillNames.Foosball) > 0) continue;
                    if (sFbfwA == null) sFbfwA = s; else { sFbfwB = s; break; }
                }
                if (sFbfwB == null) { FbfwUndo(); throw new McpException("foosballteams_force: not enough NPCs without Foosball skill"); }
                sFbfwSkillA = FbfwSkill(sFbfwA); sFbfwSkillB = FbfwSkill(sFbfwB);
                FbfwTeam("TeamA").TeamMembers.Add(sFbfwA);
                FbfwTeam("TeamB").TeamMembers.Add(sFbfwB);
                r["a"] = sFbfwA.FullName; r["b"] = sFbfwB.FullName;
                return r;
            }
            if (sFbfwTable == null) throw new McpException("foosballteams_force: run op setup first");
            if (op == "trigger")
            {
                sFbfwBase = (int[])c.Clone();
                MethodInfo m = typeof(FoosballTable).GetMethod("GetWinnersAndLosers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("foosballteams_force: GetWinnersAndLosers not found");
                FbfwPointFn f = (FbfwPointFn)Delegate.CreateDelegate(typeof(FbfwPointFn), sFbfwTable, m);  // bind-ok: EA's concrete private method (hooked: Invoke throws TargetException)
                FoosballTable.FoosballTeam win, lose, teamA = FbfwTeam("TeamA");
                sFbfwWinsA = 0;
                for (int i = 0; i < kFbfwPoints; i++) { f(out win, out lose); if (win == teamA) sFbfwWinsA++; }
                r["winsA"] = sFbfwWinsA;
                return r;
            }
            if (op != "read") throw new McpException("foosballteams_force: op setup|trigger|read|undo");
            if (sFbfwBase == null) throw new McpException("foosballteams_force: run op trigger first");
            int would = c[54020] - sFbfwBase[54020], fixd = c[54021] - sFbfwBase[54021], err = c[54022] - sFbfwBase[54022];
            bool broken = sFbfwWinsA < kFbfwPoints / 10, ok = sFbfwWinsA > kFbfwPoints * 4 / 10 && sFbfwWinsA < kFbfwPoints * 6 / 10;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && broken ? "BROKEN" : fixd > 0 && would == 0 && ok ? "FIXED" : "NOBUG";
            r["line"] = "foosballteams force (switch " + (ModOn("foosballteams") == true ? "on" : "off") + "): equal teams, no hustler, team A wins " + sFbfwWinsA + " of " + kFbfwPoints
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // Foosball level 5 for the test; true when the skill was not there before.
        static bool FbfwSkill(Sim s)
        {
            bool had = s.SkillManager.GetElement(SkillNames.Foosball) != null;
            if (!had) s.SkillManager.AddElement(SkillNames.Foosball);
            Skill k = s.SkillManager.GetElement(SkillNames.Foosball);
            if (k == null) { FbfwUndo(); throw new McpException("foosballteams_force: could not add the Foosball skill"); }
            k.ForceSkillLevelUp(5);
            return !had;
        }

        static void FbfwUndo()
        {
            if (sFbfwTable != null && !sFbfwTable.HasBeenDestroyed)
            {
                if (sFbfwA != null) FbfwTeam("TeamA").TeamMembers.Remove(sFbfwA);
                if (sFbfwB != null) FbfwTeam("TeamB").TeamMembers.Remove(sFbfwB);
            }
            if (sFbfwSkillA && sFbfwA != null && !sFbfwA.HasBeenDestroyed) sFbfwA.SkillManager.RemoveElement(SkillNames.Foosball);
            if (sFbfwSkillB && sFbfwB != null && !sFbfwB.HasBeenDestroyed) sFbfwB.SkillManager.RemoveElement(SkillNames.Foosball);
            sFbfwA = null; sFbfwB = null; sFbfwSkillA = false; sFbfwSkillB = false; sFbfwTable = null; sFbfwWinsA = 0; sFbfwBase = null;
        }
    }
}
