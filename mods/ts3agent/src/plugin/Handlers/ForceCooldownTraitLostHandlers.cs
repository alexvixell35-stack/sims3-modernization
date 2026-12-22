using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // cooldowntraitlost_force (repro cooldowntraitlost-force, docs/2138): a Sim keeps EA's hidden KrakenCooldownHiddenTrait when the
    // 12 h alarm that removes it (owned by the Sim object) is gone, as after a trip inside the cooldown.
    //   {op: "setup"}   picks an NPC Sim (not selectable, not in the active household) without the trait and gives it the trait the
    //                   way EA's PlaceInteractionOnCooldown does (TraitManager.AddElement, hidden) but without the alarm: the state a
    //                   lost alarm leaves. Remembers the counters.
    //   {op: "trigger"} EA's own Boat+RewardReleaseTheKraken+Definition.Test for that Sim (the fix runs at its start). The target is a
    //                   boat in the world if there is one, else null: EA's body then stops on the null boat after the fix ran, which
    //                   the handler catches (the result is not used; only the trait and the counters are read).
    //   {op: "read"}    line "cooldowntraitlost force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the trigger's counter
    //                   deltas and the trait after it. BROKEN = stale trait seen and kept; FIXED = removed with EA's RemoveElement.
    //   {op: "undo"}    removes the trait if it is still there.
    public static partial class Handlers
    {
        static void RegisterForceCooldownTraitLost() { Dispatcher.Register("cooldowntraitlost_force", ForceCooldownTraitLost); }

        static Sim sCtfSim;
        static bool sCtfAdded;
        static int[] sCtfBase, sCtfAfter;
        static string sCtfTest = "";
        const int kCtfKraken = 28624, kCtfUni = 28625, kCtfWould = 28626, kCtfErr = 28627;

        static int[] CtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        delegate bool CtfTestFn(Sim a, Boat target, bool isAutonomous, ref GreyedOutTooltipCallback cb);
        static object ForceCooldownTraitLost(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                CtfUndo();
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.TraitManager == null || s.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait)) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    pick = s; break;
                }
                if (pick == null) throw new McpException("cooldowntraitlost_force: no NPC Sim in the world");
                if (!pick.TraitManager.AddElement(TraitNames.KrakenCooldownHiddenTrait, true)) throw new McpException("cooldowntraitlost_force: EA's AddElement refused the hidden trait");
                sCtfSim = pick; sCtfAdded = true;
                sCtfBase = (int[])CtfCounters().Clone();
                sCtfAfter = null; sCtfTest = "";
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["trait_added"] = true;
                return r;
            }
            if (op == "undo") { bool had = sCtfAdded; CtfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sCtfSim == null || sCtfBase == null) throw new McpException("cooldowntraitlost_force: run op setup first");
            if (op == "trigger")
            {
                Type kr = typeof(Boat).GetNestedType("RewardReleaseTheKraken", BindingFlags.Public | BindingFlags.NonPublic);
                Type def = kr == null ? null : kr.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
                if (def == null) throw new McpException("cooldowntraitlost_force: Boat+RewardReleaseTheKraken+Definition not found");
                MethodInfo test = def.GetMethod("Test", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new Type[] { typeof(Sim), typeof(Boat), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
                FieldInfo single = kr.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                object inst = single != null ? single.GetValue(null) : null;
                if (test == null || inst == null) throw new McpException("cooldowntraitlost_force: Definition.Test or Singleton not found");
                Boat boat = null;
                foreach (Boat b in Sims3.Gameplay.Queries.GetObjects<Boat>()) if (b != null && !b.HasBeenDestroyed) { boat = b; break; }
                sCtfBase = (int[])CtfCounters().Clone(); // deltas of this one synchronous call only
                try
                {
                    GreyedOutTooltipCallback cb = null;
                    CtfTestFn fn = (CtfTestFn)Delegate.CreateDelegate(typeof(CtfTestFn), inst, test);  // bind-ok: the hooked EA method; MethodInfo.Invoke on a swapped body throws TargetException
                    sCtfTest = "Test returned " + fn(sCtfSim, boat, false, ref cb);
                }
                catch (Exception e) { sCtfTest = "Test threw " + e.GetType().Name + (boat == null ? " (no boat in the world)" : ""); }
                sCtfAfter = (int[])CtfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["test"] = sCtfTest;
                return t;
            }
            if (op != "read") throw new McpException("cooldowntraitlost_force: op setup|trigger|read|undo");
            if (sCtfAfter == null) throw new McpException("cooldowntraitlost_force: run op trigger before read");
            int[] c = sCtfAfter;
            int would = c[kCtfWould] - sCtfBase[kCtfWould], kraken = c[kCtfKraken] - sCtfBase[kCtfKraken], err = c[kCtfErr] - sCtfBase[kCtfErr];
            bool has = sCtfSim.TraitManager != null && sCtfSim.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait);
            bool? on = ModOn("cooldowntraitlost");
            string verdict = err > 0 ? "NOBUG" : would > 0 && kraken == 0 && has ? "BROKEN" : kraken > 0 && would == 0 && !has ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "cooldowntraitlost force (switch " + (on == true ? "on" : "off") + "): " + sCtfSim.FullName + ", " + sCtfTest
                + "; Kraken cooldown trait after: " + (has ? "kept" : "removed") + "; stale kept " + would + ", removed " + kraken + ", errors " + err
                + "; verdict: " + verdict;
            res["would_28626"] = would; res["fixed_28624"] = kraken; res["errors_28627"] = err;
            return res;
        }

        static void CtfUndo()
        {
            if (sCtfAdded && sCtfSim != null && !sCtfSim.HasBeenDestroyed && sCtfSim.TraitManager != null && sCtfSim.TraitManager.HasElement(TraitNames.KrakenCooldownHiddenTrait))
                sCtfSim.TraitManager.RemoveElement(TraitNames.KrakenCooldownHiddenTrait);
            sCtfAdded = false;
        }
    }
}
