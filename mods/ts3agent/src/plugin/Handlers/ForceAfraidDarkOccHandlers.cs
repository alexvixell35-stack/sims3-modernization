using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Controllers;

namespace Ts3Agent
{
    // afraiddarkocc_force (docs/2602 forced repro): adds EA's AfraidOfTheDark buff, through BuffManager.AddElement (which asks
    // BuffAfraidOfTheDark.ShouldAdd, our hook when installed), to a Sim holding a trait of EA's tuned
    // LunarCycleManager.kDisableAfraidOfDarkTraitList. Test only.
    //   {op: "setup"}    picks an instantiated teen+ human Sim with a listed trait (else gives the first listed CAS trait the
    //                    Sim takes, NPCs first, and remembers that), takes the buff off, snapshots the counters.
    //   {op: "trigger"}  BuffManager.AddElement(AfraidOfTheDark, Origin.None); records whether the Sim has the buff, then
    //                    takes it off again.
    //   {op: "read"}     line "afraiddarkocc force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    //   {op: "cleanup"}  removes the trait if setup gave it.
    // BROKEN = the listed-trait Sim got the buff; FIXED = our hook refused it; NOBUG = EA refused it for another reason.
    public static partial class Handlers
    {
        static void RegisterForceAfraidDarkOcc() { Dispatcher.Register("afraiddarkocc_force", ForceAfraidDarkOcc); }

        static readonly int[] kFadSlots = { 14340, 13720, 13721, 13722 };
        static readonly string[] kFadNames = { "would", "fixed_npc", "fixed_hh", "errors" };
        static int[] sFadBase;
        static Sim sFadSim, sFadTraitSim;
        static TraitNames sFadTrait, sFadGiven;
        static bool sFadTriggered, sFadHad;

        static int[] FadCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            int[] r = new int[kFadSlots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = c != null && c.Length > kFadSlots[i] ? c[kFadSlots[i]] : 0;
            return r;
        }

        static TraitNames[] FadList()
        {
            FieldInfo f = typeof(LunarCycleManager).GetField("kDisableAfraidOfDarkTraitList", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(null) as TraitNames[];
        }

        // Did EA accept the moodlet? It comes with a delay (Buff.GetDelayTimer), so one that waits counts too. Takes it away again.
        static bool FadTake(Sim s)
        {
            bool had = s.BuffManager.HasElement(BuffNames.AfraidOfTheDark);
            if (had) s.BuffManager.RemoveElement(BuffNames.AfraidOfTheDark);
            FieldInfo f = typeof(BuffManager).GetField("mDelayedBuffs", BindingFlags.Instance | BindingFlags.NonPublic);
            System.Collections.IList waiting = f == null ? null : f.GetValue(s.BuffManager) as System.Collections.IList;
            if (waiting == null) throw new McpException("afraiddarkocc_force: BuffManager.mDelayedBuffs not readable");
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                object buff = FadBuff(waiting[i]);
                if (buff == null || (ulong)buff != (ulong)BuffNames.AfraidOfTheDark) continue;
                waiting.RemoveAt(i);
                had = true;
            }
            return had;
        }

        static object FadBuff(object timer)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo f = timer.GetType().GetField("Buff", all);
            if (f != null) return Convert.ToUInt64(f.GetValue(timer));
            PropertyInfo p = timer.GetType().GetProperty("Buff", all);
            return p == null ? null : (object)Convert.ToUInt64(p.GetValue(timer, null));
        }

        static object ForceAfraidDarkOcc(Args a)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                TraitNames[] list = FadList();
                if (list == null || list.Length == 0) throw new McpException("afraiddarkocc_force: EA's kDisableAfraidOfDarkTraitList is empty or unreadable");
                sFadSim = null; sFadTriggered = false;
                List<Sim> cands = new List<Sim>(), hh = new List<Sim>();
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || !s.SimDescription.TeenOrAbove
                        || s.TraitManager == null || s.BuffManager == null) continue;
                    foreach (TraitNames t in list)
                        if (t != TraitNames.Unknown && s.TraitManager.HasElement(t)) { sFadSim = s; sFadTrait = t; break; }
                    if (sFadSim != null) break;
                    (s.Household != null && s.Household == Sims3.Gameplay.CAS.Household.ActiveHousehold ? hh : cands).Add(s);
                }
                if (sFadSim == null)
                {
                    cands.AddRange(hh);
                    foreach (Sim s in cands)
                    {
                        foreach (TraitNames t in list)
                            if (t != TraitNames.Unknown && s.TraitManager.AddElement(t)) { sFadSim = s; sFadTrait = t; sFadTraitSim = s; sFadGiven = t; break; }
                        if (sFadSim != null) break;
                    }
                }
                if (sFadSim == null) throw new McpException("afraiddarkocc_force: no teen+ human Sim has or takes a listed trait");
                sFadHad = sFadSim.BuffManager.HasElement(BuffNames.AfraidOfTheDark);
                FadTake(sFadSim);
                sFadBase = FadCounters();
                r["sim"] = sFadSim.FullName; r["trait"] = sFadTrait.ToString(); r["given"] = sFadTraitSim == sFadSim;
                return r;
            }
            if (op == "cleanup")
            {
                bool rm = sFadTraitSim != null && !sFadTraitSim.HasBeenDestroyed && sFadTraitSim.TraitManager != null;
                if (rm) sFadTraitSim.TraitManager.RemoveElement(sFadGiven);
                r["removed_trait"] = rm; sFadTraitSim = null;
                return r;
            }
            if (sFadSim == null || sFadBase == null) throw new McpException("afraiddarkocc_force: run op setup first");
            if (op == "trigger")
            {
                sFadSim.BuffManager.AddElement(BuffNames.AfraidOfTheDark, Origin.None);
                sFadHad = FadTake(sFadSim);
                sFadTriggered = true;
                r["got_buff"] = sFadHad;
                return r;
            }
            bool? on = ModOn("afraiddarkocc");
            int[] now = FadCounters();
            string deltas = "";
            for (int i = 0; i < now.Length; i++)
            {
                int dv = now[i] - sFadBase[i];
                r[kFadNames[i] + "_delta"] = dv;
                deltas += (i > 0 ? ", " : "") + kFadNames[i] + " " + kFadSlots[i] + " +" + dv;
            }
            // FIXED only when our hook refused it (a refusal by EA's own ShouldAdd tests shows nothing)
            int fixedDelta = now[1] - sFadBase[1] + now[2] - sFadBase[2];
            string verdict = !sFadTriggered ? "NOBUG" : sFadHad ? "BROKEN" : fixedDelta > 0 ? "FIXED" : "NOBUG";
            r["line"] = "afraiddarkocc force (switch " + (on == true ? "on" : "off") + "): " + sFadSim.FullName + " with listed trait " + sFadTrait
                + (sFadHad ? " got" : " did not get") + " AfraidOfTheDark; " + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
