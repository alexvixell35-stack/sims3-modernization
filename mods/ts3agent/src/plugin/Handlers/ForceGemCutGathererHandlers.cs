using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.TuningValues;

namespace Ts3Agent
{
    // gemcutgatherer_force (repro gemcutgatherer-force, docs/2070): EA's mail cut (Gem.GetCut.MailedSuccesfully) calls
    // Gem.CutGem(data, null), so the Gatherer trait's TraitTuning.GathererTraitGemCutQualityModifier is never added.
    //   {op: "setup"}   picks an NPC Sim (not selectable, not in the active household) with the Gatherer trait; if none has it, gives
    //                   one NPC the trait with EA's TraitManager.AddElement (removed by "undo"). Makes one uncut, collected Emerald out
    //                   of the world with EA's RockGemMetalBase.Make and picks one cut of EA's sCutData (not Gemdust, multiplier > 0).
    //   {op: "trigger"} builds EA's own GetCut interaction (its Definition with that cut, CreateInstance with the Sim as actor) and
    //                   runs its MailedSuccesfully(null, gem): the mail cut's real body, which passes a null actor to CutGem.
    //   {op: "read"}    line "gemcutgatherer force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the trigger's counter deltas.
    //                   BROKEN = stored cost is EA's uncut cost x multiplier (no Gatherer bonus) and the would counter rose;
    //                   FIXED = cost x (multiplier + modifier) and the fixed counter rose. The gem is destroyed after reading.
    //   {op: "undo"}    removes a Gatherer trait setup added and destroys a gem left over.
    public static partial class Handlers
    {
        static void RegisterForceGemCutGatherer() { Dispatcher.Register("gemcutgatherer_force", ForceGemCutGatherer); }

        delegate void GcgMailedFn(Sims3.Gameplay.Core.Mailbox box, Sims3.Gameplay.Interfaces.IGameObject obj);  // EA's protected GetCut.MailedSuccesfully called like the game calls it, so the swapped hook runs
        static Sim sGcgSim;
        static bool sGcgAdded;
        static Gem sGcgGem;
        static RockGemMetalBase.CutData sGcgCut;
        static int[] sGcgBase, sGcgAfter;
        static int sGcgBefore = -1, sGcgCost = -1;
        const int kGcgWould = 24080, kGcgNpc = 24081, kGcgHh = 24082, kGcgErr = 24083;

        static int[] GcgCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGcgErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceGemCutGatherer(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                GcgUndo();
                Sim pick = null, spare = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.TeenOrAbove || s.TraitManager == null || s.SkillManager == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    if (s.TraitManager.HasElement(TraitNames.GathererTrait)) { pick = s; break; }
                    if (spare == null && !s.TraitManager.TraitsMaxed()) spare = s;
                }
                if (pick == null && spare != null && spare.TraitManager.AddElement(TraitNames.GathererTrait)) { pick = spare; sGcgAdded = true; }
                if (pick == null) throw new McpException("gemcutgatherer_force: no NPC Sim in the world has (or could take) the Gatherer trait");
                sGcgSim = pick;
                if (TraitTuning.GathererTraitGemCutQualityModifier == 0f) throw new McpException("gemcutgatherer_force: tuned GathererTraitGemCutQualityModifier is 0, EA's number cannot differ");
                sGcgCut = null;
                foreach (RockGemMetalBase.CutData d in RockGemMetalBase.sCutData)
                    if (d != null && d.Multiplier > 0f && d.CutName != "Gemdust" && d.CutName != "Egg" && d.CutName != "Skull") { sGcgCut = d; break; }
                if (sGcgCut == null) throw new McpException("gemcutgatherer_force: no usable cut in RockGemMetalBase.sCutData");
                sGcgGem = RockGemMetalBase.Make(RockGemMetal.Emerald, true) as Gem;
                if (sGcgGem == null) throw new McpException("gemcutgatherer_force: RockGemMetalBase.Make(Emerald) made no Gem");
                sGcgBefore = sGcgGem.Cost;
                sGcgCost = -1;
                sGcgBase = (int[])GcgCounters().Clone();
                sGcgAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = pick.FullName; r["gatherer_added"] = sGcgAdded; r["cut"] = sGcgCut.CutName; r["multiplier"] = sGcgCut.Multiplier; r["cost_before"] = sGcgBefore;
                return r;
            }
            if (op == "undo") { bool had = sGcgAdded; GcgUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (sGcgSim == null || sGcgBase == null || sGcgGem == null) throw new McpException("gemcutgatherer_force: run op setup first");
            if (op == "trigger")
            {
                Type getCut = typeof(Gem).GetNestedType("GetCut", BindingFlags.NonPublic | BindingFlags.Public);
                Type defT = getCut == null ? null : getCut.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public);
                MethodInfo mailed = getCut == null ? null : getCut.GetMethod("MailedSuccesfully", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (defT == null || mailed == null) throw new McpException("gemcutgatherer_force: Gem.GetCut / Definition / MailedSuccesfully not found");
                InteractionDefinition def = (InteractionDefinition)Activator.CreateInstance(defT, true);
                FieldInfo data = defT.GetField("Data", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (data == null) throw new McpException("gemcutgatherer_force: GetCut.Definition.Data not found");
                data.SetValue(def, sGcgCut);
                InteractionInstance ii = def.CreateInstance(sGcgGem, sGcgSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (ii == null || ii.InstanceActor != sGcgSim) throw new McpException("gemcutgatherer_force: GetCut instance not made for the Sim");
                sGcgBase = (int[])GcgCounters().Clone(); // deltas of this one synchronous call only
                GcgMailedFn call = (GcgMailedFn)Delegate.CreateDelegate(typeof(GcgMailedFn), ii, mailed);  // bind-ok: protected override declared on GetCut, the target's own sealed class; MethodInfo.Invoke on the swapped body throws TargetException
                try { call(null, sGcgGem); }
                catch (Exception e) { throw new McpException("gemcutgatherer_force: MailedSuccesfully threw " + e.GetType().Name + ": " + e.Message); }
                sGcgAfter = (int[])GcgCounters().Clone();
                sGcgCost = sGcgGem.Cost;
                Dictionary<string, object> t = Util.Obj();
                t["cost_after"] = sGcgCost;
                return t;
            }
            if (op != "read") throw new McpException("gemcutgatherer_force: op setup|trigger|read|undo");
            if (sGcgAfter == null) throw new McpException("gemcutgatherer_force: run op trigger before read");
            int[] c = sGcgAfter;
            int would = c[kGcgWould] - sGcgBase[kGcgWould], npc = c[kGcgNpc] - sGcgBase[kGcgNpc], hh = c[kGcgHh] - sGcgBase[kGcgHh], err = c[kGcgErr] - sGcgBase[kGcgErr];
            float mod = TraitTuning.GathererTraitGemCutQualityModifier;
            int eaCost = (int)((float)sGcgBefore * sGcgCut.Multiplier), fixedCost = (int)((float)sGcgBefore * (sGcgCut.Multiplier + mod));
            bool? on = ModOn("gemcutgatherer");
            string verdict = err > 0 ? "NOBUG" : sGcgCost == eaCost && would > 0 && npc + hh == 0 ? "BROKEN" : sGcgCost == fixedCost && npc + hh > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "gemcutgatherer force (switch " + (on == true ? "on" : "off") + "): " + sGcgSim.FullName + " (Gatherer" + (sGcgAdded ? ", added" : "")
                + ") mail cut " + sGcgCut.CutName + " x" + sGcgCut.Multiplier + ", modifier " + mod + ": cost " + sGcgBefore + " -> " + sGcgCost
                + " (EA without bonus " + eaCost + ", with bonus " + fixedCost + "); would " + would + ", fixed " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_24080"] = would; res["fixed_npc_24081"] = npc; res["fixed_hh_24082"] = hh; res["errors_24083"] = err;
            GcgDestroyGem();
            return res;
        }

        static void GcgDestroyGem()
        {
            if (sGcgGem != null && !sGcgGem.HasBeenDestroyed) sGcgGem.Destroy();
            sGcgGem = null;
        }

        static void GcgUndo()
        {
            GcgDestroyGem();
            if (sGcgAdded && sGcgSim != null && !sGcgSim.HasBeenDestroyed && sGcgSim.TraitManager != null) sGcgSim.TraitManager.RemoveElement(TraitNames.GathererTrait);
            sGcgAdded = false;
        }
    }
}
