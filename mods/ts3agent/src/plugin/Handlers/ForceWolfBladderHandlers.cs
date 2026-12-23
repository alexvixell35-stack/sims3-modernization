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
    //   {op: "setup"}   a werewolf NPC in wolf form, human, in the world, not selectable. EA's SimIsAWereWolf is true only
    //                   with the hidden LycanthropyWerewolf trait (BuffWerewolf.ApplyEffects adds it on the transformation)
    //                   or a maxed Lycanthropy skill (n1221a: no resident werewolf passed it in human form). Order: an NPC
    //                   already in wolf form; else a resident werewolf (occult) given the hidden trait as BuffWerewolf does;
    //                   else an NPC made a werewolf with EA's AddOccultType(Werewolf), then given the trait. Undo takes back
    //                   what setup added (trait and motive as BuffWerewolf.RemoveEffects, then the occult). Kept for both arms.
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
        const float kWlbValue = 50f, kWlbHours = 1f;
        static Sim sWlbSim;
        static bool sWlbMade, sWlbTrait;
        static float sWlbOffStep = float.NaN, sWlbStep = float.NaN;
        static int[] sWlbBase, sWlbAfter;
        static string sWlbFacts;
        static bool sWlbDelta;

        delegate float WlbDecayFn(float hoursPassed, float currentHours24, Sim sim);

        static void RegisterForceWolfBladder()
        {
            Dispatcher.Register("wolfbladder_force", ForceWolfBladder);
        }

        static int[] WlbCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 11402) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool WlbNpc(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.TeenOrAbove && s.Motives != null && s.Motives.GetMotive(CommodityKind.Bladder) != null
                && (s.Household == null || s.Household != Household.ActiveHousehold)
                && !s.SimInRabbitHolePosture && !WlbDelta(s);  // work and school fill Bladder themselves: EA's delta branch, no decay
        }

        static bool WlbDelta(Sim s)
        {
            InteractionInstance cur = s.CurrentInteraction;
            if (cur != null && cur.MotiveDeltas != null)
                foreach (MotiveDelta d in cur.MotiveDeltas) if (d.Motive == CommodityKind.Bladder) return true;
            return false;
        }

        static void WlbUndo()
        {
            if (sWlbTrait && sWlbSim != null && !sWlbSim.HasBeenDestroyed && sWlbSim.TraitManager != null)
            {
                sWlbSim.TraitManager.RemoveElement(TraitNames.LycanthropyWerewolf);  // as BuffWerewolf.RemoveEffects
                if (sWlbSim.Motives != null) sWlbSim.Motives.RemoveMotive(CommodityKind.TraitLycanthropyWerewolf);
            }
            sWlbTrait = false;
            if (sWlbMade && sWlbSim != null && !sWlbSim.HasBeenDestroyed && sWlbSim.SimDescription != null && sWlbSim.SimDescription.OccultManager != null)
                sWlbSim.SimDescription.OccultManager.RemoveOccultType(OccultTypes.Werewolf);
            sWlbMade = false;
        }

        static object ForceWolfBladder(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                WlbUndo();
                sWlbSim = null; sWlbOffStep = float.NaN; sWlbStep = float.NaN; sWlbBase = null; sWlbAfter = null;
                string how = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (WlbNpc(s) && s.Motives.SimIsAWereWolf()) { sWlbSim = s; how = "in wolf form"; break; }
                if (sWlbSim == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (WlbNpc(s) && s.SimDescription.OccultManager != null && s.SimDescription.OccultManager.HasOccultType(OccultTypes.Werewolf)) { sWlbSim = s; how = "resident werewolf"; break; }
                if (sWlbSim == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (!WlbNpc(s) || s.SimDescription.OccultManager == null || s.SimDescription.OccultManager.CurrentOccultTypes != OccultTypes.None) continue;
                        if (s.SimDescription.OccultManager.AddOccultType(OccultTypes.Werewolf, false, false, false)) { sWlbSim = s; sWlbMade = true; how = "made a werewolf"; break; }
                    }
                if (sWlbSim == null) throw new McpException("wolfbladder_force: no werewolf NPC, and EA's AddOccultType(Werewolf) made none (Supernatural missing?)");
                if (!sWlbSim.Motives.SimIsAWereWolf())
                {
                    sWlbTrait = sWlbSim.TraitManager != null && sWlbSim.TraitManager.AddHiddenElement(TraitNames.LycanthropyWerewolf);  // as BuffWerewolf.ApplyEffects
                    how += ", wolf-form trait added";
                }
                if (!sWlbSim.Motives.SimIsAWereWolf())
                {
                    string who = sWlbSim.FullName;
                    WlbUndo();
                    sWlbSim = null;
                    throw new McpException("wolfbladder_force: " + who + " (" + how + ") still fails EA's SimIsAWereWolf");
                }
                r["line"] = "wolfbladder force setup: " + sWlbSim.FullName + " (" + how + ")";
                return r;
            }
            if (op == "undo")
            {
                string what = sWlbTrait && sWlbMade ? "wolf-form trait and werewolf occult removed" : sWlbTrait ? "wolf-form trait removed" : sWlbMade ? "werewolf occult removed" : "nothing added";
                WlbUndo();
                r["line"] = "wolfbladder force undo: " + what;
                return r;
            }
            if (sWlbSim == null || sWlbSim.HasBeenDestroyed) throw new McpException("wolfbladder_force: run op setup first");
            bool? on = ModOn("wolfbladder");
            if (op == "trigger")
            {
                Motive m = sWlbSim.Motives.GetMotive(CommodityKind.Bladder);
                MethodInfo mi = typeof(Motive).GetMethod("UpdateMotiveWithDecay", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(float), typeof(float), typeof(Sim) }, null);
                if (m == null || mi == null) throw new McpException("wolfbladder_force: Bladder motive or Motive.UpdateMotiveWithDecay not found");
                InteractionInstance cur = sWlbSim.CurrentInteraction;
                sWlbDelta = WlbDelta(sWlbSim);
                WlbDecayFn decay = (WlbDecayFn)Delegate.CreateDelegate(typeof(WlbDecayFn), m, mi);  // bind-ok: private concrete method of Motive; MethodInfo.Invoke on the swapped body throws TargetException
                float v0 = m.Value, d0 = m.Decay, after;
                sWlbBase = (int[])WlbCounters().Clone();
                try
                {
                    m.Value = kWlbValue;
                    after = decay(kWlbHours, SimClock.HoursPassedOfDay, sWlbSim);
                }
                finally { m.Value = v0; m.Decay = d0; }
                sWlbAfter = (int[])WlbCounters().Clone();
                sWlbStep = after - kWlbValue;
                if (on != true) sWlbOffStep = sWlbStep;
                r["step"] = sWlbStep;
                r["line"] = "wolfbladder force trigger: " + sWlbSim.FullName + " Bladder 50 -> " + after + " over " + kWlbHours + " sim hour" + (sWlbDelta ? " (Bladder delta on " + cur.GetType().Name + ": EA's delta branch)" : "");
                return r;
            }
            if (op != "read") throw new McpException("wolfbladder_force: op setup|trigger|read|undo");
            if (sWlbBase == null || sWlbAfter == null) throw new McpException("wolfbladder_force: run op trigger before read");
            int scaled = sWlbAfter[11400] - sWlbBase[11400], err = sWlbAfter[11402] - sWlbBase[11402];
            float mult = TraitTuning.LycanthropyWerewolfSlowingBladderMotives;
            bool decayStep = !sWlbDelta && sWlbStep < 0f;
            float ratio = float.IsNaN(sWlbOffStep) || sWlbOffStep == 0f ? float.NaN : sWlbStep / sWlbOffStep;
            string verdict = "NOBUG";
            if (err == 0 && decayStep && mult > 0f && mult < 1f)
            {
                if (on != true && scaled == 0) verdict = "BROKEN";
                else if (on == true && scaled > 0 && !float.IsNaN(ratio) && Math.Abs(ratio - mult) <= 0.02f * mult) verdict = "FIXED";
            }
            sWlbFacts = sWlbSim.FullName + " (werewolf " + sWlbSim.Motives.SimIsAWereWolf() + ") Bladder step " + sWlbStep + "/h from 50"
                + (float.IsNaN(sWlbOffStep) ? "" : ", off-arm step " + sWlbOffStep) + (float.IsNaN(ratio) ? "" : ", on/off " + ratio.ToString("0.000"))
                + ", EA's intended werewolf multiplier " + mult + (float.IsNaN(sWlbOffStep) || on != true ? "" : " (intended step " + (sWlbOffStep * mult) + ")")
                + (sWlbDelta ? ", Bladder delta on the current interaction (EA's delta branch)" : "");
            r["line"] = "wolfbladder force (switch " + (on == true ? "on" : "off") + "): " + sWlbFacts + "; scaled " + scaled + ", errors " + err + "; verdict: " + verdict;
            r["scaled_11400"] = scaled; r["errors_11402"] = err;
            return r;
        }
    }
}
