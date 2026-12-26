using System;
using System.Collections.Generic;
using System.Globalization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // skillgainmult_force (docs/2950 forced repro): a Sim gets a mis-scaled skill buff through EA's BuffManager.AddElement
    // and EA's Skill.ComputeSkillGainMod is read before, with and after the buff, for a skill the buff covers and one it
    // does not. Test only.
    //   {op: "setup"}    picks a human Sim (an NPC first) that holds none of the buffs, makes sure it has Painting and
    //                    Logic (EA's SkillManager.AddElement), snapshots the counters.
    //   {op: "trigger"}  per buff (fairy creative aura effect, Hive Mind): gain before, AddElement, gain with, stored
    //                    sum with, RemoveElement, gain after.
    //   {op: "read"}     line "skillgainmult force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "undo"}     removes a test buff that is still there and the skills setup added.
    // BROKEN = with the buff the covered skill's gain rose by the whole multiplier (EA: 1.5x arrives as 2.5x);
    // FIXED = it rose by multiplier - 1; in both the uncovered skill and the gain after removal are unchanged.
    public static partial class Handlers
    {
        static void RegisterForceSkillGainMult() { Dispatcher.Register("skillgainmult_force", ForceSkillGainMult); }

        static readonly int[] kFsgSlots = { 31001, 31000, 31003, 31002 };
        static readonly string[] kFsgNames = { "would", "fixed", "guard", "errors" };
        static readonly BuffNames[] kFsgBuffs = { BuffNames.FairyAuraEffectCreative, BuffNames.HiveMind };
        static readonly string[] kFsgBuffNames = { "creative aura", "hive mind" };
        static readonly BuffNames[] kFsgAll = { BuffNames.FairyAuraEffectCreative, BuffNames.FairyAuraProjectingCreative, BuffNames.FairyAuraEffectMind,
            BuffNames.FairyAuraProjectingMind, BuffNames.OrganicMidnightMudBuzz, BuffNames.GeniusIQ, BuffNames.HiveMind };
        static int[] sFsgBase;
        static Sim sFsgSim;
        static bool sFsgAddedPainting, sFsgAddedLogic;
        static string sFsgDetail;
        static int sFsgBroken, sFsgFixed, sFsgOther;

        static int[] FsgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFsgSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFsgSlots[i] ? c[kFsgSlots[i]] : 0;
            return r;
        }

        static bool FsgUsable(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.IsHuman || s.BuffManager == null || s.SkillManager == null
                || !s.SimDescription.TeenOrAbove) return false;
            foreach (BuffNames b in kFsgAll) if (s.BuffManager.HasElement(b)) return false;
            return true;
        }

        static string Fsg(float f) { return f.ToString("0.00", CultureInfo.InvariantCulture); }
        static bool FsgNear(float a, float b) { return Math.Abs(a - b) < 0.01f; }

        static void FsgUndo()
        {
            Sim s = sFsgSim;
            sFsgSim = null; sFsgDetail = null;
            if (s == null || s.HasBeenDestroyed) return;
            if (s.BuffManager != null) foreach (BuffNames b in kFsgBuffs) if (s.BuffManager.HasElement(b)) s.BuffManager.RemoveElement(b);
            if (s.SkillManager == null) return;
            if (sFsgAddedPainting) s.SkillManager.RemoveElement(SkillNames.Painting);
            if (sFsgAddedLogic) s.SkillManager.RemoveElement(SkillNames.Logic);
            sFsgAddedPainting = false; sFsgAddedLogic = false;
        }

        static object ForceSkillGainMult(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { bool had = sFsgSim != null; FsgUndo(); r["undone"] = had; return r; }
            if (op == "setup")
            {
                FsgUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (!FsgUsable(s)) continue;
                    if (pick == null || (!s.IsSelectable && pick.IsSelectable)) pick = s;
                    if (!pick.IsSelectable) break;
                }
                if (pick == null) throw new McpException("skillgainmult_force: needs an instantiated human Sim (teen or older) that holds none of the buffs");
                sFsgAddedPainting = pick.SkillManager.GetElement(SkillNames.Painting) == null;
                sFsgAddedLogic = pick.SkillManager.GetElement(SkillNames.Logic) == null;
                if (pick.SkillManager.AddElement(SkillNames.Painting) == null || pick.SkillManager.AddElement(SkillNames.Logic) == null)
                {
                    sFsgSim = pick; FsgUndo();
                    throw new McpException("skillgainmult_force: EA's SkillManager.AddElement gave no Painting / Logic skill");
                }
                sFsgSim = pick;
                sFsgBase = FsgCounters();
                r["sim"] = pick.FullName;
                return r;
            }
            if (sFsgSim == null || sFsgBase == null) throw new McpException("skillgainmult_force: run op setup first");
            if (op == "trigger")
            {
                Sim s = sFsgSim;
                if (s.HasBeenDestroyed || s.BuffManager == null || s.SkillManager == null) throw new McpException("skillgainmult_force: the Sim is gone");
                Skill paint = s.SkillManager.GetElement(SkillNames.Painting), logic = s.SkillManager.GetElement(SkillNames.Logic);
                if (paint == null || logic == null) throw new McpException("skillgainmult_force: the Sim lost its Painting / Logic skill");
                sFsgBroken = 0; sFsgFixed = 0; sFsgOther = 0;
                string d = "";
                for (int i = 0; i < kFsgBuffs.Length; i++)
                {
                    // creative aura covers Painting, not Logic; Hive Mind covers both (the uncovered test is the aura's)
                    bool both = kFsgBuffs[i] == BuffNames.HiveMind;
                    float p0 = paint.ComputeSkillGainMod(), l0 = logic.ComputeSkillGainMod(), raw0 = s.SkillManager.GetSkillGainModifier(SkillNames.Painting);
                    if (!s.BuffManager.AddElement(kFsgBuffs[i], Origin.None))
                    {
                        d += (d.Length > 0 ? "; " : "") + kFsgBuffNames[i] + ": not added (pack missing or refused)";
                        continue;
                    }
                    float p1 = paint.ComputeSkillGainMod(), l1 = logic.ComputeSkillGainMod();
                    float mult = s.SkillManager.GetSkillGainModifier(SkillNames.Painting) - raw0;   // what EA's OnAddition added
                    s.BuffManager.RemoveElement(kFsgBuffs[i]);
                    float p2 = paint.ComputeSkillGainMod(), l2 = logic.ComputeSkillGainMod();
                    bool back = FsgNear(p2, p0) && FsgNear(l2, l0);
                    bool otherOk = both ? FsgNear(l1 - l0, p1 - p0) : FsgNear(l1, l0);
                    string v = !back || !otherOk || mult < 1f ? "NOBUG" : FsgNear(p1 - p0, mult) ? "BROKEN" : FsgNear(p1 - p0, mult - 1f) ? "FIXED" : "NOBUG";
                    if (v == "BROKEN") sFsgBroken++; else if (v == "FIXED") sFsgFixed++; else sFsgOther++;
                    d += (d.Length > 0 ? "; " : "") + kFsgBuffNames[i] + ": EA added " + Fsg(mult) + ", Painting gain " + Fsg(p0) + " -> " + Fsg(p1) + " -> " + Fsg(p2)
                        + ", Logic gain " + Fsg(l0) + " -> " + Fsg(l1) + " -> " + Fsg(l2) + " (" + v + ")";
                }
                sFsgDetail = d;
                r["detail"] = d; r["broken"] = sFsgBroken; r["fixed"] = sFsgFixed; r["other"] = sFsgOther;
                return r;
            }
            if (op != "read") throw new McpException("skillgainmult_force: op setup|trigger|read|undo");
            bool? on = ModOn("skillgainmult");
            int[] now = FsgCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFsgBase[i];
                r[kFsgNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFsgNames[i] + " " + kFsgSlots[i] + " +" + dv;
            }
            string verdict = sFsgDetail == null || sFsgOther > 0 ? "NOBUG" : sFsgBroken > 0 && sFsgFixed == 0 ? "BROKEN" : sFsgFixed > 0 && sFsgBroken == 0 ? "FIXED" : "NOBUG";
            r["line"] = "skillgainmult force (switch " + (on == true ? "on" : "off") + "): " + sFsgSim.FullName + "; " + (sFsgDetail ?? "not triggered") + "; " + deltas
                + "; verdict: " + verdict;
            return r;
        }
    }
}
