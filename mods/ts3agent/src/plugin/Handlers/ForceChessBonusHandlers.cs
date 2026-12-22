using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // chessbonus_force (repro computerwhizchess-force, docs/2910): the Computer Whiz chess Logic bonus that a reset during
    // Computer+PlayChess.Run leaves on the Sim for good.
    //   {op: "setup"}   picks an NPC (teen or older human, not selectable, not in the active household), makes sure it has the
    //                   Logic skill (EA's SkillManager.AddElement) and remembers its Logic gain modifier.
    //   {op: "trigger"} runs the path of a chess game that a reset unwinds: the fix's own Run start (Fixes.ChbBegin, what the
    //                   PlayChess hook calls), EA's add exactly as PlayChess makes it (SkillManager.ChangeSkillGainModifier(Logic,
    //                   0.5f)), then the Run end without EA's undo (Fixes.ChbEnd, what the hook's finally calls after an unwind).
    //                   The modifier is read after the add (tuned or not) and after the end.
    //   {op: "read"}    line "computerwhizchess force (leak off|on, tuned off|on): ...; during +X; left +Y; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = EA's +0.5 left after the end (would 30661 up); FIXED = nothing left (undone 30660 up).
    //   {op: "undo"}    puts the Sim's Logic modifier back to the value read at setup.
    public static partial class Handlers
    {
        static void RegisterForceChessBonus() { Dispatcher.Register("chessbonus_force", ForceChessBonus); }

        static Sim sChfSim;
        static float sChfV0, sChfMid, sChfAfter;
        static int[] sChfBase, sChfEnd;
        static bool sChfDone;
        const int kChfUndo = 30660, kChfWould = 30661, kChfTuned = 30664, kChfTunedWould = 30665, kChfErr = 30666;

        static int[] ChfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kChfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo ChfMethod(string name)
        {
            Type f = FindType("Ts3Fixes.Fixes");
            MethodInfo m = f == null ? null : f.GetMethod(name, BindingFlags.Static | BindingFlags.Public);
            if (m == null) throw new McpException("chessbonus_force: Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
            return m;
        }

        static object ForceChessBonus(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                ChfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.SkillManager == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("chessbonus_force: no NPC Sim in the world");
                if (pick.SkillManager.AddElement(SkillNames.Logic) == null) throw new McpException("chessbonus_force: EA's AddElement(Logic) refused");
                sChfSim = pick; sChfV0 = pick.SkillManager.GetSkillGainModifier(SkillNames.Logic); sChfDone = false;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["logic_modifier"] = sChfV0;
                return r;
            }
            if (op == "undo") { bool had = sChfSim != null; ChfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sChfSim == null) throw new McpException("chessbonus_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo begin = ChfMethod("ChbBegin"), end = ChfMethod("ChbEnd");
                SkillManager sm = sChfSim.SkillManager;
                sChfBase = (int[])ChfCounters().Clone();
                object w = begin.Invoke(null, new object[] { sChfSim, SkillNames.Logic, 0.5f, true });
                if (w == null) throw new McpException("chessbonus_force: ChbBegin returned no watch");
                sm.ChangeSkillGainModifier(SkillNames.Logic, 0.5f);  // EA's add, as Computer+PlayChess.Run makes it
                sChfMid = sm.GetSkillGainModifier(SkillNames.Logic) - sChfV0;
                end.Invoke(null, new object[] { w });                 // the Run end after an unwind: EA's undo never ran
                sChfAfter = sm.GetSkillGainModifier(SkillNames.Logic) - sChfV0;
                sChfEnd = (int[])ChfCounters().Clone();
                sChfDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["during"] = sChfMid; t["left"] = sChfAfter;
                return t;
            }
            if (op != "read") throw new McpException("chessbonus_force: op setup|trigger|read|undo");
            if (!sChfDone) throw new McpException("chessbonus_force: run op trigger before read");
            int[] c = sChfEnd;
            int undo = c[kChfUndo] - sChfBase[kChfUndo], would = c[kChfWould] - sChfBase[kChfWould], err = c[kChfErr] - sChfBase[kChfErr];
            int tuned = c[kChfTuned] - sChfBase[kChfTuned], tunedWould = c[kChfTunedWould] - sChfBase[kChfTunedWould];
            bool left = Math.Abs(sChfAfter) > 0.001f;
            bool? leakOn = ModOn("chessbonusleak"), tunedOn = ModOn("chessbonustuned");
            string verdict = err > 0 ? "NOBUG" : would > 0 && undo == 0 && left ? "BROKEN" : undo > 0 && would == 0 && !left ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "computerwhizchess force (leak " + (leakOn == true ? "on" : "off") + ", tuned " + (tunedOn == true ? "on" : "off") + "): "
                + sChfSim.FullName + "; during +" + sChfMid.ToString("0.###") + " (tuned " + tuned + ", tuned would " + tunedWould + "); left +"
                + sChfAfter.ToString("0.###") + "; undone " + undo + ", would " + would + ", errors " + err + "; verdict: " + verdict;
            res["undone_30660"] = undo; res["would_30661"] = would; res["tuned_30664"] = tuned; res["errors_30666"] = err;
            return res;
        }

        static void ChfUndo()
        {
            if (sChfSim != null && !sChfSim.HasBeenDestroyed && sChfSim.SkillManager != null)
            {
                float d = sChfSim.SkillManager.GetSkillGainModifier(SkillNames.Logic) - sChfV0;
                if (Math.Abs(d) > 0.0001f) sChfSim.SkillManager.ChangeSkillGainModifier(SkillNames.Logic, -d);
            }
            sChfSim = null; sChfDone = false;
        }
    }
}
