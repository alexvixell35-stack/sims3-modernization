using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros of the dead tuning fixes (docs/2024, ts3fixes DeadTuning.cs). Every step reads the counters before and
    // after the one synchronous EA call it makes, so "read" shows only that call's deltas.
    // consignskillcurve_force (repro consignskillcurve-force)
    //   {op: "setup"}   EA's ConsignmentRegister.InitializeData (private static, by reflection): EA's curve from the
    //                   consign-attempts arrays, the bug state. (consignmentskillcurve, which repairs it there, is off in the repro.)
    //   {op: "trigger"} EA's ConsignmentRegister.OnDailyAlarm (private static): the fix's hook runs before it.
    //   {op: "read"}    skill term of the sale chance at Consignment level 0 and 5; BROKEN = falling and would up,
    //                   FIXED = rising and fixed up.
    // studybuffbonus_force / geniusiqboost_force (repros studybuffbonus-force / geniusiqboost-force)
    //   {op: "setup"}   an NPC Sim with the buff (StudiousStudier / GeniusIQ, added with EA's BuffManager.AddElement if
    //                   missing; "undo" removes it) and a fresh, never queued interaction of that Sim that offers an
    //                   AcademicStudyTone and has an AcademicPerformance motive delta (the shape of a textbook study).
    //   {op: "trigger"} EA's InteractionInstance.SetMotiveMultiplier(AcademicPerformance, 1).
    //   {op: "read"}    the multiplier the delta holds; BROKEN = 1 (the tunable unread) and would up, FIXED = changed, fixed up.
    // lunacychance_force (repro lunacychance-force)
    //   {op: "setup"}   an NPC Sim on a lot with the Lunacy buff (EA's AddElement if missing; "undo" removes it).
    //   {op: "trigger"} EA's BuffLunacy.AddRandomSocial for that Sim (the alarm callback).
    //   {op: "read"}    BROKEN = the roll used EA's literal 0.33 (would up); FIXED = it used kChanceFreakOutSocial (fixed up).
    public static partial class Handlers
    {
        static void RegisterForceDeadTuning()
        {
            Dispatcher.Register("consignskillcurve_force", ForceConsignSkillCurve);
            Dispatcher.Register("studybuffbonus_force", delegate(Args a) { return ForceDtfStudy(a, "studybuffbonus", BuffNames.StudiousStudier, 21923, 21924, 21925, 21926); });
            Dispatcher.Register("geniusiqboost_force", delegate(Args a) { return ForceDtfStudy(a, "geniusiqboost", BuffNames.GeniusIQ, 21927, 21928, 21929, 21930); });
            Dispatcher.Register("lunacychance_force", ForceLunacyChance);
        }

        const BindingFlags kDtfAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sDtfB, sDtfA;
        static Sim sDtfS;
        static BuffNames sDtfBuff;
        static bool sDtfBuffAdded;
        static InteractionInstance sDtfIi;
        static MotiveDelta sDtfDelta;
        static float sDtfMult = float.NaN;

        static int[] DtfC()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 21934) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Dictionary<string, object> DtfRead(string sw, string facts, bool broken, bool fixd, int w, int f, int h, int e)
        {
            int would = sDtfA[w] - sDtfB[w], fx = sDtfA[f] - sDtfB[f] + (h >= 0 ? sDtfA[h] - sDtfB[h] : 0), err = sDtfA[e] - sDtfB[e];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : broken && would > 0 && fx == 0 ? "BROKEN" : fixd && fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + facts + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            r["would_" + w] = would; r["fixed_" + f] = fx; r["errors_" + e] = err;
            return r;
        }

        static object ForceConsignSkillCurve(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Type t = typeof(ConsignmentRegister);
            if (op == "setup")
            {
                MethodInfo init = t.GetMethod("InitializeData", kDtfAll, null, Type.EmptyTypes, null);
                if (init == null) throw new McpException("consignskillcurve_force: ConsignmentRegister.InitializeData not found");
                init.Invoke(null, null);
                sDtfB = (int[])DtfC().Clone(); sDtfA = null;
                Dictionary<string, object> r = Util.Obj(); r["term"] = DtfTerm(t); return r;
            }
            if (sDtfB == null) throw new McpException("consignskillcurve_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo daily = t.GetMethod("OnDailyAlarm", kDtfAll, null, Type.EmptyTypes, null);
                if (daily == null) throw new McpException("consignskillcurve_force: ConsignmentRegister.OnDailyAlarm not found");
                sDtfB = (int[])DtfC().Clone();
                daily.Invoke(null, null);
                sDtfA = (int[])DtfC().Clone();
                Dictionary<string, object> r = Util.Obj(); r["term"] = DtfTerm(t); return r;
            }
            if (op != "read") throw new McpException("consignskillcurve_force: op setup|trigger|read");
            if (sDtfA == null) throw new McpException("consignskillcurve_force: run op trigger before read");
            string term = DtfTerm(t);
            return DtfRead("consignskillcurve", "ConsignmentRegister after EA's OnDailyAlarm, skill term level 0/5 = " + term, term.EndsWith("falling"), term.EndsWith("rising"), 21920, 21921, -1, 21922);
        }

        static string DtfTerm(Type reg)
        {
            Curve c = reg.GetField("sSkillVsSaleChanceCurve", kDtfAll).GetValue(null) as Curve;
            float w = (float)reg.GetField("kSaleProbabilitySkillWeight", kDtfAll).GetValue(null);
            if (c == null) return "none";
            float lo = w * c.Fx(0f), hi = w * c.Fx(5f);
            return lo.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "/" + hi.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                + (hi > lo ? " rising" : hi < lo ? " falling" : " flat");
        }

        static void DtfUndo()
        {
            if (sDtfBuffAdded && sDtfS != null && !sDtfS.HasBeenDestroyed && sDtfS.BuffManager != null) sDtfS.BuffManager.RemoveElement(sDtfBuff);
            sDtfBuffAdded = false;
        }

        static Sim DtfNpc(BuffNames buff, bool needLot)
        {
            Sim pick = null, spare = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.BuffManager == null || s.SimDescription == null || !s.SimDescription.IsHuman
                    || s.SimDescription.ChildOrBelow || (s.Household != null && s.Household == Household.ActiveHousehold)) continue;
                if (needLot && (s.LotCurrent == null || s.InteractionQueue == null)) continue;
                if (s.BuffManager.HasElement(buff)) { pick = s; break; }
                if (spare == null) spare = s;
            }
            if (pick != null) return pick;
            if (spare == null) throw new McpException("no adult NPC Sim in the world");
            if (!spare.BuffManager.AddElement(buff, Origin.None) || !spare.BuffManager.HasElement(buff)) throw new McpException("EA's AddElement refused buff " + buff + " (pack not installed?)");
            sDtfBuffAdded = true;
            return spare;
        }

        static object ForceDtfStudy(Args a, string sw, BuffNames buff, int w, int f, int h, int e)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sDtfBuffAdded; DtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                DtfUndo();
                sDtfBuff = buff;
                sDtfS = DtfNpc(buff, true);
                FieldInfo tones = typeof(InteractionInstance).GetField("mAvailableTones", kDtfAll);
                if (tones == null) throw new McpException(sw + "_force: InteractionInstance.mAvailableTones not found");
                sDtfIi = GoToLot.Singleton.CreateInstance(sDtfS.LotCurrent, sDtfS, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (sDtfIi == null) throw new McpException(sw + "_force: could not make an interaction for " + sDtfS.FullName);
                List<Tone> l = new List<Tone>();
                l.Add(new AcademicStudyTone());
                tones.SetValue(sDtfIi, l);
                sDtfDelta = sDtfIi.AddMotiveDelta(CommodityKind.AcademicPerformance, 0f);  // decay 0: EA adds the delta as is
                sDtfB = (int[])DtfC().Clone(); sDtfA = null; sDtfMult = float.NaN;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sDtfS.FullName; r["buff_added"] = sDtfBuffAdded; return r;
            }
            if (sDtfIi == null || sDtfB == null || sDtfBuff != buff) throw new McpException(sw + "_force: run op setup first");
            if (op == "trigger")
            {
                sDtfB = (int[])DtfC().Clone();
                sDtfIi.SetMotiveMultiplier(CommodityKind.AcademicPerformance, 1f);
                sDtfA = (int[])DtfC().Clone();
                sDtfMult = sDtfDelta.Multiplier;
                Dictionary<string, object> r = Util.Obj(); r["multiplier"] = sDtfMult; return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sDtfA == null) throw new McpException(sw + "_force: run op trigger before read");
            return DtfRead(sw, sDtfS.FullName + " with " + buff + ", study interaction, SetMotiveMultiplier(AcademicPerformance, 1) -> " + sDtfMult,
                sDtfMult == 1f, sDtfMult != 1f, w, f, h, e);
        }

        static object ForceLunacyChance(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sDtfBuffAdded; DtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                DtfUndo();
                sDtfBuff = BuffNames.Lunacy;
                sDtfS = DtfNpc(BuffNames.Lunacy, true);
                sDtfB = (int[])DtfC().Clone(); sDtfA = null;
                Dictionary<string, object> r = Util.Obj(); r["sim"] = sDtfS.FullName; r["buff_added"] = sDtfBuffAdded; return r;
            }
            if (sDtfS == null || sDtfB == null || sDtfBuff != BuffNames.Lunacy) throw new McpException("lunacychance_force: run op setup first");
            if (op == "trigger")
            {
                BuffInstance bi = sDtfS.BuffManager.GetElement(BuffNames.Lunacy);
                BuffLunacy buff = bi == null ? null : bi.mBuff as BuffLunacy;
                FieldInfo actor = typeof(BuffLunacy).GetField("mActorSim", kDtfAll);
                if (buff == null || actor == null) throw new McpException("lunacychance_force: " + sDtfS.FullName + " has no BuffLunacy (or mActorSim not found)");
                actor.SetValue(buff, sDtfS);  // EA's buff object is shared; its last OnAddition set this field
                sDtfB = (int[])DtfC().Clone();
                buff.AddRandomSocial();
                sDtfA = (int[])DtfC().Clone();
                Dictionary<string, object> r = Util.Obj(); r["ran"] = true; return r;
            }
            if (op != "read") throw new McpException("lunacychance_force: op setup|trigger|read|undo");
            if (sDtfA == null) throw new McpException("lunacychance_force: run op trigger before read");
            bool own = sDtfA[21932] + sDtfA[21933] > sDtfB[21932] + sDtfB[21933];
            return DtfRead("lunacychance", sDtfS.FullName + " with Lunacy, EA's AddRandomSocial, solo freak-out chance used = "
                + (own ? BuffLunacy.kChanceFreakOutSocial.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (kChanceFreakOutSocial)" : "0.33 (EA's literal)"),
                !own, own, 21931, 21932, 21933, 21934);
        }
    }
}
