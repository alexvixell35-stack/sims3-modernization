using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;

namespace Ts3Agent
{
    // Forced repro for ts3fixes maidinappropriatereg (docs/2510), the cache sibling: MaidSituation.InappropriateActions
    // drops its cached action list only on not alone -> alone, so after the family comes home the maid keeps the "alone
    // only" list. maidinappropriatereg_force {op: "setup"|"trigger"|"read"}:
    //   setup    a MaidSituation without its constructor (no alarms, not in Situation's list) on the active household's home
    //            lot, where a young adult or older household Sim stands (so Maid.MaidIsAlone is false); EA's state of a maid
    //            who was alone: mMaidWasAlone true, mInappropriateActions = a non-empty copy of the alone list.
    //   trigger  reads EA's private InappropriateActions getter (the hooked method) once.
    //   read     "line" = "maidinappropriatereg force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    // BROKEN: the getter returned the cached alone list; FIXED: it returned a new list built from the not-alone list.
    public static partial class Handlers
    {
        delegate object FmirGetFn();
        static void RegisterForceMaidInappropriateReg()
        {
            Dispatcher.Register("maidinappropriatereg_force", ForceMaidInappropriateReg);
        }

        const BindingFlags kFmirInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags kFmirStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int[] sFmirSlots = { 14250, 13241, 13242 };  // would, fixed, errors
        static MaidSituation sFmirSit;
        static object sFmirMarker, sFmirGot;
        static int[] sFmirBase;
        static string sFmirLot;

        static int[] FmirCounters() { return AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[]; }

        static object ForceMaidInappropriateReg(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                Lot lot = hh != null ? hh.LotHome : null;
                if (lot == null) throw new McpException("maidinappropriatereg_force: no active household with a home lot");
                Sim adult = null;
                foreach (Sim s in lot.GetSims())
                    if (s != null && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.Service == null) { adult = s; break; }
                if (adult == null) throw new McpException("maidinappropriatereg_force: no young adult or older Sim on the home lot (run setup_sims first)");
                FieldInfo fLot = typeof(RootSituation).GetField("mLot", kFmirInst);
                FieldInfo fWas = typeof(MaidSituation).GetField("mMaidWasAlone", kFmirInst);
                FieldInfo fList = typeof(MaidSituation).GetField("mInappropriateActions", kFmirInst);
                FieldInfo fAlone = typeof(Maid).GetField("InappropriateActionsWhenAlone", kFmirStatic);
                if (fLot == null || fWas == null || fList == null || fAlone == null)
                    throw new McpException("maidinappropriatereg_force: an EA field is missing (mLot, mMaidWasAlone, mInappropriateActions, InappropriateActionsWhenAlone)");
                MaidSituation sit = (MaidSituation)FormatterServices.GetUninitializedObject(typeof(MaidSituation));
                fLot.SetValue(sit, lot);
                if (Maid.MaidIsAlone(sit)) throw new McpException("maidinappropriatereg_force: EA's MaidIsAlone says alone on the home lot");
                List<Maid.ActionFinder> marker = new List<Maid.ActionFinder>((List<Maid.ActionFinder>)fAlone.GetValue(null));
                if (marker.Count == 0) marker.Add(delegate(MaidSituation s) { return null; });  // EA rebuilds an empty list itself
                fWas.SetValue(sit, true);
                fList.SetValue(sit, marker);
                sFmirSit = sit; sFmirMarker = marker; sFmirGot = null; sFmirLot = lot.Name + " (" + adult.FullName + " home)";
                int[] c = FmirCounters();
                sFmirBase = new int[sFmirSlots.Length];
                for (int i = 0; i < sFmirSlots.Length; i++) sFmirBase[i] = c != null && c.Length > sFmirSlots[i] ? c[sFmirSlots[i]] : 0;
                r["line"] = "maidinappropriatereg force setup: lot " + sFmirLot + ", cached alone list " + marker.Count + " action(s)";
                return r;
            }
            if (sFmirSit == null) throw new McpException("maidinappropriatereg_force: run op setup first");
            if (op == "trigger")
            {
                PropertyInfo p = typeof(MaidSituation).GetProperty("InappropriateActions", kFmirInst);
                if (p == null) throw new McpException("maidinappropriatereg_force: MaidSituation.InappropriateActions not found");
                sFmirGot = ((FmirGetFn)Delegate.CreateDelegate(typeof(FmirGetFn), sFmirSit, p.GetGetMethod(true)))();  // bind-ok: concrete; hooked, so Invoke would throw
                r["line"] = "maidinappropriatereg force trigger: getter read";
                return r;
            }
            if (sFmirGot == null) throw new McpException("maidinappropriatereg_force: run op trigger first");
            bool? on = ModOn("maidinappropriatereg");
            FieldInfo fNot = typeof(Maid).GetField("InappropriateActionsWhenNotAlone", kFmirStatic);
            ICollection notAlone = fNot != null ? fNot.GetValue(null) as ICollection : null;
            ICollection got = sFmirGot as ICollection;
            bool cached = ReferenceEquals(sFmirGot, sFmirMarker);
            string verdict = cached ? "BROKEN" : got != null && notAlone != null && got.Count == notAlone.Count ? "FIXED" : "NOBUG";
            int[] cc = FmirCounters();
            string[] names = { "would", "fixed", "errors" };
            string deltas = "";
            for (int i = 0; i < sFmirSlots.Length; i++)
            {
                int d = (cc != null && cc.Length > sFmirSlots[i] ? cc[sFmirSlots[i]] : 0) - sFmirBase[i];
                r[names[i] + "_delta"] = d;
                deltas += (i > 0 ? ", " : "") + names[i] + " " + sFmirSlots[i] + " +" + d;
            }
            r["line"] = "maidinappropriatereg force (switch " + (on == true ? "on" : "off") + "): family home on " + sFmirLot + ", getter returned "
                + (cached ? "the cached alone list" : "a new list of " + (got != null ? got.Count : -1) + " (not-alone list " + (notAlone != null ? notAlone.Count : -1) + ")")
                + "; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
