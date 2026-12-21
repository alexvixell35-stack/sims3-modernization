using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // wolfbladder_force (repro wolfbladder-force, docs/2178, ts3fixes WolfBladder.cs). Switches are set by the repro's
    // patches steps, never here.
    //   {op: "setup"}   a werewolf NPC (Motives.SimIsAWereWolf: Lycanthropy trait or maxed skill), human, in the world, not
    //                   selectable: a resident werewolf first (Moonlight Falls has some); else an NPC made one with EA's
    //                   OccultManager.AddOccultType(Werewolf), removed again by undo. Kept for both arms.
    //   {op: "trigger"} one Bladder decay step: the Sim's Bladder is set to a fixed 50 (EA's decay curves read the value),
    //                   then EA's Motive.UpdateMotiveWithDecay(1 sim hour) runs once (the hooked method, bound delegate),
    //                   and Value and Decay are put back. The step is the returned value minus 50. A Bladder delta on the
    //                   Sim's current interaction means EA takes its delta branch, not the decay one: reported, NOBUG.
    //   {op: "read"}    line "wolfbladder force (switch off|on): <facts>; scaled n, errors n; verdict: ...". EA's intent per
    //                   the tuning (TraitTuning.kLycanthropyWerewolfSlowingBladderMotives, 0.75 shipped): a werewolf's
    //                   decay step is that multiplier times the human step. Off: the step EA returns is the unscaled one,
    //                   the fix's scaled counter (11400) does not move: BROKEN. On (after the off arm): the counter moved
    //                   and on/off steps equal the multiplier within 2 %: FIXED. Else NOBUG.
    //   {op: "undo"}    removes the werewolf occult setup added (a resident werewolf is left as it was).
    public static partial class Handlers
    {
        const float kWbfValue = 50f, kWbfHours = 1f;
        static Sim sWbfSim;
        static bool sWbfMade;
        static float sWbfOffStep = float.NaN, sWbfStep = float.NaN;
        static int[] sWbfBase, sWbfAfter;
        static string sWbfFacts;
        static bool sWbfDelta;

        delegate float WbfDecayFn(float hoursPassed, float currentHours24, Sim sim);

        static void RegisterForceWolfBladder()
        {
            Dispatcher.Register("wolfbladder_force", ForceWolfBladder);
        }

        static int[] WbfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 11402) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool WbfNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.TeenOrAbove && s.Motives != null && s.Motives.GetMotive(CommodityKind.Bladder) != null
                && (s.Household == null || s.Household != Household.ActiveHousehold);
        }

        static void WbfUndo()
        {
            if (sWbfMade && sWbfSim != null && !sWbfSim.HasBeenDestroyed && sWbfSim.SimDescription != null && sWbfSim.SimDescription.OccultManager != null)
                sWbfSim.SimDescription.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
            sWbfMade = false;
        }

        static object ForceWolfBladder(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                WbfUndo();
                sWbfSim = null; sWbfOffStep = float.NaN; sWbfStep = float.NaN; sWbfBase = null; sWbfAfter = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (WbfNpc(s) && s.Motives.SimIsAWereWolf()) { sWbfSim = s; break; }
                if (sWbfSim == null)
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!WbfNpc(s) || s.SimDescription.OccultManager == null || s.SimDescription.OccultManager.CurrentOccultTypes != OccultTypes.None) continue;
                        if (s.SimDescription.OccultManager.AddOccultType(OccultTypes.Werewolf, false, false, false) && s.Motives.SimIsAWereWolf()) { sWbfSim = s; sWbfMade = true; break; }
                        s.SimDescription.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
                    }
                }
                if (sWbfSim == null) throw new McpException("wolfbladder_force: no werewolf NPC, and EA's AddOccultType(Werewolf) made none (Supernatural missing?)");
                r["line"] = "wolfbladder force setup: " + sWbfSim.FullName + (sWbfMade ? " (made a werewolf)" : " (resident werewolf)");
                return r;
            }
            if (op == "undo") { bool made = sWbfMade; WbfUndo(); r["line"] = "wolfbladder force undo: " + (made ? "werewolf occult removed" : "nothing added"); return r; }
            if (sWbfSim == null || sWbfSim.HasBeenDestroyed) throw new McpException("wolfbladder_force: run op setup first");
            bool? on = ModOn("wolfbladder");
            if (op == "trigger")
            {
                Motive m = sWbfSim.Motives.GetMotive(CommodityKind.Bladder);
                MethodInfo mi = typeof(Motive).GetMethod("UpdateMotiveWithDecay", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(float), typeof(float), typeof(Sim) }, null);
                if (m == null || mi == null) throw new McpException("wolfbladder_force: Bladder motive or Motive.UpdateMotiveWithDecay not found");
                sWbfDelta = false;
                InteractionInstance cur = sWbfSim.CurrentInteraction;
                if (cur != null && cur.MotiveDeltas != null)
                    foreach (MotiveDelta d in cur.MotiveDeltas) if (d.Motive == CommodityKind.Bladder) sWbfDelta = true;
                WbfDecayFn decay = (WbfDecayFn)Delegate.CreateDelegate(typeof(WbfDecayFn), m, mi);  // bind-ok: private concrete method of Motive; MethodInfo.Invoke on the swapped body throws TargetException
                float v0 = m.Value, d0 = m.Decay, after;
                sWbfBase = (int[])WbfCounters().Clone();
                try
                {
                    m.Value = kWbfValue;
                    after = decay(kWbfHours, SimClock.HoursPassedOfDay, sWbfSim);
                }
                finally { m.Value = v0; m.Decay = d0; }
                sWbfAfter = (int[])WbfCounters().Clone();
                sWbfStep = after - kWbfValue;
                if (on != true) sWbfOffStep = sWbfStep;
                r["step"] = sWbfStep;
                r["line"] = "wolfbladder force trigger: " + sWbfSim.FullName + " Bladder 50 -> " + after + " over " + kWbfHours + " sim hour" + (sWbfDelta ? " (Bladder delta on " + cur.GetType().Name + ": EA's delta branch)" : "");
                return r;
            }
            if (op != "read") throw new McpException("wolfbladder_force: op setup|trigger|read|undo");
            if (sWbfBase == null || sWbfAfter == null) throw new McpException("wolfbladder_force: run op trigger before read");
            int scaled = sWbfAfter[11400] - sWbfBase[11400], err = sWbfAfter[11402] - sWbfBase[11402];
            float mult = TraitTuning.LycanthropyWerewolfSlowingBladderMotives;
            bool decayStep = !sWbfDelta && sWbfStep < 0f;
            float ratio = float.IsNaN(sWbfOffStep) || sWbfOffStep == 0f ? float.NaN : sWbfStep / sWbfOffStep;
            string verdict = "NOBUG";
            if (err == 0 && decayStep && mult > 0f && mult < 1f)
            {
                if (on != true && scaled == 0) verdict = "BROKEN";
                else if (on == true && scaled > 0 && !float.IsNaN(ratio) && Math.Abs(ratio - mult) <= 0.02f * mult) verdict = "FIXED";
            }
            sWbfFacts = sWbfSim.FullName + " (werewolf " + sWbfSim.Motives.SimIsAWereWolf() + ") Bladder step " + sWbfStep + "/h from 50"
                + (float.IsNaN(sWbfOffStep) ? "" : ", off-arm step " + sWbfOffStep) + (float.IsNaN(ratio) ? "" : ", on/off " + ratio.ToString("0.000"))
                + ", EA's intended werewolf multiplier " + mult + (float.IsNaN(sWbfOffStep) || on != true ? "" : " (intended step " + (sWbfOffStep * mult) + ")")
                + (sWbfDelta ? ", Bladder delta on the current interaction (EA's delta branch)" : "");
            r["line"] = "wolfbladder force (switch " + (on == true ? "on" : "off") + "): " + sWbfFacts + "; scaled " + scaled + ", errors " + err + "; verdict: " + verdict;
            r["scaled_11400"] = scaled; r["errors_11402"] = err;
            return r;
        }
    }
}
