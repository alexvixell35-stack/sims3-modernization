using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros of SpawnPop.cs (docs/2043), each a synchronous call into EA's own code with the counters taken around it.
    // npcanimalbigpark_force (repro npcanimalbigpark-force): NPCAnimal.ScoreLot tests Array.IndexOf(...) > 0, so the first
    //   preferred commercial lot type (kBigPark in the shipped deer tuning) is never weighted.
    //   {op: "trigger"} a fresh Deer role (EA's public constructor, no Sim, never started) scores a big-park lot with Deer's own
    //                   ScoreLot (base.ScoreLot = the hooked NPCAnimal.ScoreLot). A real kBigPark lot when the world has one;
    //                   else a commercial lot's private mCommercialSubType is set to kBigPark for this one call and put back
    //                   (the public setter would write the world's lot data, so it is not used).
    //   {op: "read"}    "npcanimalbigpark force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's counter deltas.
    //                   BROKEN = would up and the score is EA's (weight 1); FIXED = fixed up and the score is EA's times weight[0].
    // occultpopdenom_force (repro occultpopdenom-force): the occult population shares divide Collect's count by every human
    //   of every household (service pool, special households, urn ghosts in).
    //   {op: "trigger"} a fresh Demographics.VampirePopulationDemographic with mVampiresInWorld = 1 (the count Collect would
    //                   make for one vampire), then EA's Value getter (hooked) through a delegate (Invoke on a swapped method
    //                   throws TargetException).
    //   {op: "read"}    "occultpopdenom force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + deltas. BROKEN = would up and
    //                   the share is 1 / EA's denominator; FIXED = fixed up and the share is 1 / the humans Collect counts.
    public static partial class Handlers
    {
        static void RegisterForceSpawnPop()
        {
            Dispatcher.Register("npcanimalbigpark_force", ForceNpcAnimalBigPark);
            Dispatcher.Register("occultpopdenom_force", ForceOccultPopDenom);
        }

        delegate float SpfScoreFn(Lot lot);
        delegate float SpfValueFn();
        const int kSpfLast = 23130;
        static int[] sSpfBase, sSpfAfter;
        static string sSpfFacts;
        static float sSpfGot = float.NaN, sSpfEa = float.NaN, sSpfFix = float.NaN;
        static string sSpfWhich;

        static int[] SpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSpfLast) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceNpcAnimalBigPark(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Deer deer = new Deer();
                NPCAnimal.Tuning tu = deer.NPCAnimalTuning;
                if (tu == null || tu.PreferredCommercialLots == null || tu.PreferredCommercialLots.Length == 0 || tu.PreferredCommercialLotWeights == null
                    || tu.PreferredCommercialLotWeights.Length == 0)
                    throw new McpException("npcanimalbigpark_force: the deer tuning has no preferred commercial lots");
                CommercialLotSubType first = tu.PreferredCommercialLots[0];
                float w0 = tu.PreferredCommercialLotWeights[0];
                if (!(w0 > 1f) && !(w0 < 1f)) throw new McpException("npcanimalbigpark_force: the deer's first preferred lot weight is 1, the bug cannot show (Pets tuning not loaded?)");
                Lot lot = null, spare = null;
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                {
                    if (l == null || l.IsResidentialLot || l.IsWorldLot || l.LotType != LotType.Commercial) continue;
                    if (l.CommercialLotSubType == first) { lot = l; break; }
                    if (spare == null && Array.IndexOf(tu.PreferredCommercialLots, l.CommercialLotSubType) < 0) spare = l;
                }
                FieldInfo sub = typeof(Lot).GetField("mCommercialSubType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                bool temp = false;
                CommercialLotSubType old = first;
                if (lot == null)
                {
                    if (spare == null || sub == null) throw new McpException("npcanimalbigpark_force: no " + first + " lot and no other commercial lot to stand in for one");
                    lot = spare; old = (CommercialLotSubType)sub.GetValue(lot); sub.SetValue(lot, first); temp = true;
                    if (lot.CommercialLotSubType != first) { sub.SetValue(lot, old); throw new McpException("npcanimalbigpark_force: " + lot.Name + " does not read back as " + first); }
                }
                MethodInfo m = typeof(Deer).GetMethod("ScoreLot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new Type[] { typeof(Lot) }, null);
                if (m == null) throw new McpException("npcanimalbigpark_force: Deer.ScoreLot not found");
                SpfScoreFn score = (SpfScoreFn)Delegate.CreateDelegate(typeof(SpfScoreFn), deer, m);  // bind-ok: Deer.ScoreLot is a concrete override (not swapped); it calls the hooked base
                try
                {
                    sSpfBase = (int[])SpfCounters().Clone();
                    sSpfGot = score(lot);
                    sSpfAfter = (int[])SpfCounters().Clone();
                }
                finally { if (temp) sub.SetValue(lot, old); }
                sSpfWhich = "park";
                sSpfFacts = "Deer.ScoreLot on " + lot.Name + " (" + first + (temp ? ", stand-in for this call" : "") + "), weight[0] " + w0;
                sSpfEa = float.NaN; sSpfFix = w0;
                Dictionary<string, object> r = Util.Obj();
                r["score"] = sSpfGot; r["lot"] = lot.Name; r["standin"] = temp;
                return r;
            }
            if (op != "read") throw new McpException("npcanimalbigpark_force: op trigger|read");
            if (sSpfWhich != "park" || sSpfAfter == null) throw new McpException("npcanimalbigpark_force: run op trigger first");
            int would = sSpfAfter[23120] - sSpfBase[23120], fix = sSpfAfter[23121] - sSpfBase[23121], err = sSpfAfter[23122] - sSpfBase[23122];
            bool? on = ModOn("npcanimalbigpark");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 ? "BROKEN" : fix > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "npcanimalbigpark force (switch " + (on == true ? "on" : "off") + "): " + sSpfFacts + ", score " + sSpfGot
                + "; EA's weight skipped and kept " + would + ", weighted " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_23120"] = would; res["fixed_23121"] = fix; res["errors_23122"] = err;
            return res;
        }

        static object ForceOccultPopDenom(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Type t = typeof(Demographics).GetNestedType("VampirePopulationDemographic", BindingFlags.Public | BindingFlags.NonPublic);
                if (t == null) throw new McpException("occultpopdenom_force: Demographics.VampirePopulationDemographic not found");
                object d = Activator.CreateInstance(t, true);
                FieldInfo n = t.GetField("mVampiresInWorld", BindingFlags.Instance | BindingFlags.NonPublic);
                if (n == null) throw new McpException("occultpopdenom_force: mVampiresInWorld not found");
                n.SetValue(d, 1u);
                int eaDen = 0, fixDen = 0;
                foreach (Sims3.Gameplay.CAS.Household h in Sims3.Gameplay.CAS.Household.sHouseholdList)
                {
                    if (h == null || h.IsPreviousTravelerHousehold || h.SimDescriptions == null) continue;
                    eaDen += h.SimDescriptions.Count;
                    if (h.IsSpecialHousehold) continue;
                    foreach (Sims3.Gameplay.CAS.SimDescription sd in h.SimDescriptions) if (sd != null && !(sd.IsGhost && !sd.IsPlayableGhost)) fixDen++;
                }
                if (eaDen <= 0 || fixDen <= 0 || eaDen == fixDen)
                    throw new McpException("occultpopdenom_force: EA's denominator " + eaDen + " and Collect's " + fixDen + " do not differ in this world, the bug cannot show");
                MethodInfo g = t.GetMethod("get_Value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (g == null) throw new McpException("occultpopdenom_force: VampirePopulationDemographic.Value not found");
                SpfValueFn value = (SpfValueFn)Delegate.CreateDelegate(typeof(SpfValueFn), d, g);  // bind-ok: concrete getter; Invoke on the swapped getter throws TargetException
                sSpfBase = (int[])SpfCounters().Clone();
                sSpfGot = value();
                sSpfAfter = (int[])SpfCounters().Clone();
                sSpfEa = 1f / eaDen; sSpfFix = 1f / fixDen;
                sSpfWhich = "occ";
                sSpfFacts = "VampirePopulationDemographic.Value with 1 vampire: EA's denominator " + eaDen + " (share " + sSpfEa + "), Collect's " + fixDen + " (share " + sSpfFix + "), got " + sSpfGot;
                Dictionary<string, object> r = Util.Obj();
                r["share"] = sSpfGot; r["ea_den"] = eaDen; r["fix_den"] = fixDen;
                return r;
            }
            if (op != "read") throw new McpException("occultpopdenom_force: op trigger|read");
            if (sSpfWhich != "occ" || sSpfAfter == null) throw new McpException("occultpopdenom_force: run op trigger first");
            int would = sSpfAfter[23123] - sSpfBase[23123], fix = sSpfAfter[23124] - sSpfBase[23124], err = sSpfAfter[23125] - sSpfBase[23125];
            bool? on = ModOn("occultpopdenom");
            bool eaShare = Math.Abs(sSpfGot - sSpfEa) < 1e-6f, fixShare = Math.Abs(sSpfGot - sSpfFix) < 1e-6f;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && eaShare ? "BROKEN" : fix > 0 && would == 0 && fixShare ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "occultpopdenom force (switch " + (on == true ? "on" : "off") + "): " + sSpfFacts
                + "; EA's share kept " + would + ", share fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_23123"] = would; res["fixed_23124"] = fix; res["errors_23125"] = err;
            return res;
        }
    }
}
