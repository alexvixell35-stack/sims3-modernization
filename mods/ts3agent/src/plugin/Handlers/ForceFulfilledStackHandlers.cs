using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.DreamsAndPromises;

namespace Ts3Agent
{
    // fulfilledstack_force (repro fulfilledstack-force, docs/2901): a promised wish completed while the Sim has the Fulfilled
    // moodlet at its highest value (shipped: the tuned value + 5 x 5) does not renew its timer.
    //   {op: "setup"}   picks a selectable Sim (preferably not the active one, so no wish UI fires), remembers its lifetime-wish flag,
    //                   sets HasCompletedLifetimeWish (the state after the LTW; its multiplier is 1 in the shipped tuning, 2.5 in the
    //                   code) and gives it a Fulfilled moodlet through EA's AddElement, at the cap and with half of its time gone.
    //   {op: "trigger"} EA's DreamsAndPromisesManager.CreateOneOffDream (fulfilment 0: no lifetime happiness is added) marked promised,
    //                   then EA's ActiveDreamNode.OnCompletion for it (the fix runs after its body). The one-off node is in no slot;
    //                   its listener is removed afterwards.
    //   {op: "read"}    line "fulfilledstack force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the counter deltas and the
    //                   moodlet value before/after. BROKEN = value and timer unchanged; FIXED = timer full again.
    //   {op: "undo"}    restores the lifetime-wish flag and removes the test Fulfilled moodlet.
    public static partial class Handlers
    {
        static void RegisterForceFulfilledStack() { Dispatcher.Register("fulfilledstack_force", ForceFulfilledStack); }

        static Sim sFsfSim;
        static bool sFsfLtwBefore, sFsfSet;
        static int[] sFsfBase, sFsfAfter;
        static int sFsfV0 = -1, sFsfV1 = -1;
        static float sFsfT0, sFsfT1;
        static string sFsfInfo = "";
        const int kFsfStacked = 30410, kFsfRefreshed = 30411, kFsfWould = 30412, kFsfErr = 30413;

        static int[] FsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int FsfValue()
        {
            BuffInstance bi = sFsfSim == null || sFsfSim.BuffManager == null ? null : sFsfSim.BuffManager.GetElement(BuffNames.Fulfilled);
            return bi == null ? -1 : bi.mEffectValue;
        }

        static float FsfTime()
        {
            BuffInstance bi = sFsfSim == null || sFsfSim.BuffManager == null ? null : sFsfSim.BuffManager.GetElement(BuffNames.Fulfilled);
            return bi == null ? -1f : bi.mTimeoutCount;
        }

        static object ForceFulfilledStack(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                FsfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.DreamsAndPromisesManager == null || s.BuffManager == null || s.SimDescription == null || s.IsEP11Bot) continue;
                    if (pick == null || (pick == Sim.ActiveActor && s != Sim.ActiveActor)) pick = s;
                }
                if (pick == null) throw new McpException("fulfilledstack_force: no selectable Sim with a wish manager");
                sFsfSim = pick; sFsfLtwBefore = pick.SimDescription.HasCompletedLifetimeWish; sFsfSet = true;
                pick.SimDescription.HasCompletedLifetimeWish = true;
                pick.BuffManager.RemoveElement(BuffNames.Fulfilled);
                pick.BuffManager.AddElement(BuffNames.Fulfilled, Origin.FromCompletingPromisedWish); // EA's: OnAddition multiplies by kFulfilledMultiplier
                BuffInstance at = pick.BuffManager.GetElement(BuffNames.Fulfilled);
                if (at == null) throw new McpException("fulfilledstack_force: EA did not give the Fulfilled moodlet");
                at.mEffectValue = (int)Math.Ceiling((at.mBuff.EffectValue + BuffFulfilled.kFulfilledBuffStackTimes * BuffFulfilled.kFulfilledBuffStackMoodValue)
                    * (double)DreamsAndPromisesManager.kFulfilledMultiplier * Sims3.Gameplay.TuningValues.TraitTuning.OverEmotionalTraitMoodMultiplier); // the cap for any Sim
                at.mTimeoutCount *= 0.5f;
                sFsfV0 = FsfValue(); sFsfV1 = -1; sFsfAfter = null;
                sFsfInfo = pick.FullName + (pick == Sim.ActiveActor ? " (active Sim)" : "");
                sFsfBase = (int[])FsfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sFsfInfo; r["fulfilled_value"] = sFsfV0;
                return r;
            }
            if (op == "undo") { bool had = sFsfSet; FsfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sFsfSim == null || sFsfBase == null) throw new McpException("fulfilledstack_force: run op setup first");
            if (op == "trigger")
            {
                uint prim = 0;
                foreach (ActiveNodeBase n in sFsfSim.DreamsAndPromisesManager.ActiveNodes)
                {
                    ActiveDreamNode d = n as ActiveDreamNode;
                    if (d != null && !d.IsTimerNode && d.NodeInstance != null && !d.IsMajorWish) { prim = d.NodeInstance.PrimitiveId; break; }
                }
                if (prim == 0) throw new McpException("fulfilledstack_force: no wish primitive on the Sim to build a one-off wish from");
                ActiveDreamNode node = DreamsAndPromisesManager.CreateOneOffDream(sFsfSim, prim, 0, 0f, ActiveNodeBase.NodeSubject.Create(), SocialNodeInstance.SocialAction.kErrorValue);
                if (node == null) throw new McpException("fulfilledstack_force: EA's CreateOneOffDream returned null");
                node.mPromised = true; // EA's public property (12-22 load: a field lookup found nothing)
                sFsfV0 = FsfValue(); sFsfT0 = FsfTime();
                sFsfBase = (int[])FsfCounters().Clone(); // deltas of this one synchronous call only
                try { node.OnCompletion(); } // EA's (the fix runs after its body)
                finally { node.RemoveListenerFromTracker(); }
                sFsfAfter = (int[])FsfCounters().Clone();
                sFsfV1 = FsfValue(); sFsfT1 = FsfTime();
                Dictionary<string, object> t = Util.Obj();
                t["before"] = sFsfV0; t["after"] = sFsfV1;
                return t;
            }
            if (op != "read") throw new McpException("fulfilledstack_force: op setup|trigger|read|undo");
            if (sFsfAfter == null) throw new McpException("fulfilledstack_force: run op trigger before read");
            int[] c = sFsfAfter;
            int would = c[kFsfWould] - sFsfBase[kFsfWould], st = c[kFsfStacked] - sFsfBase[kFsfStacked], rf = c[kFsfRefreshed] - sFsfBase[kFsfRefreshed], err = c[kFsfErr] - sFsfBase[kFsfErr];
            bool? on = ModOn("fulfilledstack");
            string verdict = err > 0 ? "NOBUG" : would > 0 && rf == 0 && sFsfV1 == sFsfV0 && sFsfT1 <= sFsfT0 ? "BROKEN" : rf > 0 && would == 0 && sFsfV1 == sFsfV0 && sFsfT1 > sFsfT0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "fulfilledstack force (switch " + (on == true ? "on" : "off") + "): " + sFsfInfo + ", lifetime wish done; Fulfilled " + sFsfV0 + " -> " + sFsfV1 + ", minutes left " + sFsfT0.ToString("F0") + " -> " + sFsfT1.ToString("F0")
                + "; left (would) " + would + ", stacked " + st + ", refreshed " + rf + ", errors " + err + "; verdict: " + verdict;
            res["would_30412"] = would; res["fixed_30410"] = st; res["refreshed_30411"] = rf; res["errors_30413"] = err;
            return res;
        }

        static void FsfUndo()
        {
            if (sFsfSet && sFsfSim != null && !sFsfSim.HasBeenDestroyed && sFsfSim.SimDescription != null)
            {
                sFsfSim.SimDescription.HasCompletedLifetimeWish = sFsfLtwBefore;
                if (sFsfSim.BuffManager != null) sFsfSim.BuffManager.RemoveElement(BuffNames.Fulfilled);
            }
            sFsfSet = false;
        }
    }
}
