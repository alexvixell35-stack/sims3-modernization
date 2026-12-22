using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lovestoswimdraw (tuning kLovesToSwimDraw, ON by default, restores EA intent; docs/2908).
    //
    // [verified, decompiled MotiveTuning.Load / LoadTuning / GetTuning, Sim.UpdateMotiveTunings / GetMotiveTuning, Motives.CreateMotive,
    // TraitManager.AddElement; trait, Motives and ITUN XML read] Motives.CreateMotive is a no-op when Sim.GetMotiveTuning(commodity) is
    // null, and the per-Sim tunings come only from MotiveTuning's table, filled from the Motives XML. Two trait commodities have a trait row
    // (CommodityName set), a CommodityKind in CommodityLists.AllMotives and tuned ITUN advertisers, but no <Motive> entry:
    //   TraitLovesToSwim (Island Paradise LovesToSwim row): 6 advertisers at 200 locked (SwimAroundInOcean, ScubaDive, SkinnyDip,
    //     SwimAround, GetInPool, Sim.GoSwimming). Its motive is never created, so Loves to Swim adds no autonomous pull to swim.
    //   TraitMermaid (MermaidHiddenTrait row): 1 advertiser (OccultMermaid.ShowHiddenCay, 200 locked).
    // Fix: at app startup (and each world load) a tuning for each is registered in MotiveTuning's table, copied at runtime from an EA tuning
    // of the same kind of trait and only its commodity changed; no number is written by us and no EA tuning is changed:
    //   TraitLovesToSwim <- TraitAngler (the "likes an activity" template that 76 EA trait tunings share: not universal, intensity 50,
    //     fixed decay 8, initial -100);
    //   TraitMermaid <- TraitFairy (the occult hidden-trait template EA uses for TraitVampire, TraitFairy and TraitWitch).
    // The commodity type is registered as EA's loader does (Commodities.NewType with the tuning's range). Instantiated Sims with the trait
    // get EA's motive. With the switch turned off at runtime, the tunings this fix added are taken out again (the repro reads both arms).
    // All Sims (an EA-intent restoration; motives are EA's, no save format change: a saved motive whose tuning is gone is dropped by EA's
    // Motives.OnLoadFixup).
    // Left as leads (template not clearly right): SkillScubaDiving, SkillFirewalking, SkillBugEating (EA's skill commodity tunings have
    // intensity 0, so a copied skill template would draw nothing); TraitSailor (no advertiser at all).
    //
    // Counters: [30630] tunings registered, [30631] Sims given the motive, [30632] would (switch off: tuning absent or taken out),
    // [30633] errors. Check: LovesToSwimDrawChecks.cs.
    public static partial class Fixes
    {
        const int kLsdRegistered = 30630, kLsdSims = 30631, kLsdWould = 30632, kLsdErrors = 30633;

        internal struct LsdRow { public CommodityKind Kind; public CommodityKind Template; public TraitNames Trait; }
        internal static readonly LsdRow[] kLsdRows = {
            new LsdRow { Kind = CommodityKind.TraitLovesToSwim, Template = CommodityKind.TraitAngler, Trait = TraitNames.LovesToSwim },
            new LsdRow { Kind = CommodityKind.TraitMermaid, Template = CommodityKind.TraitFairy, Trait = TraitNames.MermaidHiddenTrait },
        };

        static readonly FieldInfo sLsdTable = typeof(MotiveTuning).GetField("sTuning", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sLsdCommodity = typeof(MotiveTuning).GetField("mCommodity", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sLsdClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Dictionary<CommodityKind, MotiveTuning> sLsdOurs = new Dictionary<CommodityKind, MotiveTuning>();
        static bool sLsdInstalled;

        static void ApplyLovesToSwimDraw()
        {
            if (!ShortcutOn("lovestoswimdraw")) return;
            if (sLsdTable == null || sLsdCommodity == null || sLsdClone == null) { AppliedLog().Add("lovestoswimdraw: MotiveTuning table not found, not applied"); return; }
            sLsdInstalled = true;
            LovesToSwimDrawSync();
            LovesToSwimDrawSweep();
            World.OnWorldLoadFinishedEventHandler += delegate { try { LovesToSwimDrawSync(); LovesToSwimDrawSweep(); } catch (Exception) { } };
        }

        // Pure (also used by the check): 1 = register, -1 = take ours out, 2 = would (off, none there), 0 = nothing
        // (EA or a mod has a tuning, no template, or already in the wanted state).
        internal static int LsdAction(bool on, bool hasTuning, bool ours, bool hasTemplate)
        {
            if (on) return !hasTuning && hasTemplate ? 1 : 0;
            if (hasTuning && ours) return -1;
            return hasTuning ? 0 : 2;
        }

        // The tuning table follows the runtime switch (also called by the forced repro). Returns rows changed.
        public static int LovesToSwimDrawSync()
        {
            if (!sLsdInstalled) return 0;
            int[] c = PatchCounters();
            int changed = 0;
            IDictionary table = sLsdTable.GetValue(null) as IDictionary;
            if (table == null) { c[kLsdErrors]++; return 0; }
            foreach (LsdRow r in kLsdRows)
            {
                try
                {
                    MotiveTuning cur = MotiveTuning.GetTuning(r.Kind), tmpl = MotiveTuning.GetTuning(r.Template);
                    MotiveTuning ours;
                    bool isOurs = sLsdOurs.TryGetValue(r.Kind, out ours) && cur != null && object.ReferenceEquals(cur, ours);
                    int act = LsdAction(ShortcutOn("lovestoswimdraw"), cur != null, isOurs, tmpl != null);
                    if (act == 1)
                    {
                        // every entry of the template (EA keeps one per age / species set), each copied with only the commodity changed
                        List<MotiveTuning> list = new List<MotiveTuning>();
                        IList src = table[(int)r.Template] as IList;
                        if (src != null) foreach (object o in src) { MotiveTuning e = o as MotiveTuning; if (e == null) continue; MotiveTuning cp = (MotiveTuning)sLsdClone.Invoke(e, null); sLsdCommodity.SetValue(cp, r.Kind); list.Add(cp); }
                        if (list.Count == 0) continue;
                        MotiveTuning copy = list[0];
                        table[(int)r.Kind] = list;
                        bool typed = false;
                        foreach (object k in Commodities.Types) if (k is int && (int)k == (int)r.Kind) { typed = true; break; }
                        if (!typed) Commodities.NewType(r.Kind, 1, copy.Min, copy.Max, 0f, true, -100f, 100f); // as EA's LoadTuning
                        sLsdOurs[r.Kind] = copy;
                        c[kLsdRegistered]++; changed++;
                    }
                    else if (act == -1)
                    {
                        table.Remove((int)r.Kind);
                        sLsdOurs.Remove(r.Kind);
                        c[kLsdWould]++; changed++;
                    }
                    else if (act == 2) c[kLsdWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kLsdErrors]++; }
            }
            return changed;
        }

        // Instantiated Sims with the trait get EA's motive (per-Sim tunings refreshed first, as EA's OnTraitAddition does).
        public static int LovesToSwimDrawSweep()
        {
            if (!sLsdInstalled || !ShortcutOn("lovestoswimdraw")) return 0;
            int[] c = PatchCounters();
            int given = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.TraitManager == null || s.Autonomy == null || s.Motives == null) continue;
                foreach (LsdRow r in kLsdRows)
                {
                    if (!sLsdOurs.ContainsKey(r.Kind) || !s.TraitManager.HasElement(r.Trait) || s.Motives.HasMotive(r.Kind)) continue;
                    try
                    {
                        if (s.GetMotiveTuning(r.Kind) == null) s.UpdateMotiveTunings();
                        s.Motives.CreateMotive(r.Kind);
                        if (s.Motives.HasMotive(r.Kind)) { c[kLsdSims]++; given++; }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kLsdErrors]++; }
                }
            }
            return given;
        }
    }
}
