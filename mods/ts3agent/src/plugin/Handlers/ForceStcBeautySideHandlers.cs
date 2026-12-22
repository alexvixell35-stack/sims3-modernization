using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // stcbeautyside_force (repro stcbeautyside-force, docs/3006): which Sim's genie wish "Beauty" (hidden trait
    // WishedForBeauty) scales an Amorous short-term context update.
    //   {op: "run"} picks two human teen-or-older Sims without the trait (perceived A, perceiving B), and with EA's own
    //               ShortTermContext.Set / Update on their relationship measures one Amorous update of +10 from 0 three times:
    //               neither has the trait (d0), only A has it (dA), only B has it (dB). The traits it adds are removed and the
    //               pair's Amorous value is put back. Line "stcbeautyside force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"
    //               BROKEN = dA/d0 is 1 and dB/d0 is the multiplier (EA: the perceiving Sim's wish counts);
    //               FIXED = dA/d0 is the multiplier and dB/d0 is 1, fixed 31645 rose. Counter deltas of the calls only.
    public static partial class Handlers
    {
        static void RegisterForceStcBeautySide() { Dispatcher.Register("stcbeautyside_force", ForceStcBeautySide); }

        const int kSbfWould = 31644, kSbfFixed = 31645, kSbfErr = 31646;

        static bool SbfOk(SimDescription d)
        {
            return d != null && d.IsHuman && d.TeenOrAbove && d.TraitManager != null && !d.HasTrait(TraitNames.WishedForBeauty);
        }

        static float SbfMeasure(Relationship r, SimDescription a, SimDescription b, bool aHas, bool bHas)
        {
            if (aHas) a.TraitManager.AddHiddenElement(TraitNames.WishedForBeauty);
            if (bHas) b.TraitManager.AddHiddenElement(TraitNames.WishedForBeauty);
            try
            {
                if (a.HasTrait(TraitNames.WishedForBeauty) != aHas || b.HasTrait(TraitNames.WishedForBeauty) != bHas) throw new McpException("stcbeautyside_force: the hidden trait did not take");
                r.STC.Set(a, b, CommodityTypes.Amorous, 0f);
                float before = r.STC.GetSTC(CommodityTypes.Amorous, a);
                r.STC.Update(a, b, CommodityTypes.Amorous, 10f);
                return r.STC.GetSTC(CommodityTypes.Amorous, a) - before;
            }
            finally
            {
                if (aHas) a.TraitManager.RemoveElement(TraitNames.WishedForBeauty);
                if (bHas) b.TraitManager.RemoveElement(TraitNames.WishedForBeauty);
            }
        }

        static bool SbfNear(float x, float y) { return Math.Abs(x - y) < 0.01f; }

        static object ForceStcBeautySide(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run") throw new McpException("stcbeautyside_force: op run");
            int[] c0 = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c0 == null || c0.Length <= kSbfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            SimDescription pa = null, pb = null;
            foreach (SimDescription d in Household.EverySimDescription())
            {
                if (!SbfOk(d)) continue;
                if (pa == null) pa = d;
                else if (d != pa) { pb = d; break; }
            }
            if (pa == null || pb == null) throw new McpException("stcbeautyside_force: no two human teen-or-older Sims without the Beauty wish");
            Relationship r = Relationship.Get(pa, pb, true);
            if (r == null || r.STC == null) throw new McpException("stcbeautyside_force: no relationship for the pair");
            float saved = r.STC.GetSTC(CommodityTypes.Amorous, pa);
            int[] baseC = (int[])c0.Clone();
            float d0, dA, dB;
            try
            {
                d0 = SbfMeasure(r, pa, pb, false, false);
                dA = SbfMeasure(r, pa, pb, true, false);
                dB = SbfMeasure(r, pa, pb, false, true);
            }
            finally { try { r.STC.Set(pa, pb, CommodityTypes.Amorous, saved); } catch (Exception) { } }
            int[] c = (int[])c0.Clone();
            int would = c[kSbfWould] - baseC[kSbfWould], fix = c[kSbfFixed] - baseC[kSbfFixed], err = c[kSbfErr] - baseC[kSbfErr];
            float m = OccultGenie.kStcUpdateMultiplerForAmorousContextsFromWishForBeauty;
            float ra = d0 != 0f ? dA / d0 : 0f, rb = d0 != 0f ? dB / d0 : 0f;
            bool? on = ModOn("stcbeautyside");
            string verdict = d0 == 0f || err > 0 || SbfNear(m, 1f) ? "NOBUG"
                : SbfNear(ra, 1f) && SbfNear(rb, m) && would >= 2 && fix == 0 ? "BROKEN"
                : SbfNear(ra, m) && SbfNear(rb, 1f) && fix >= 2 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "stcbeautyside force (switch " + (on == true ? "on" : "off") + "): Amorous +10 for " + pa.FullName + " perceived by " + pb.FullName
                + ": none " + d0.ToString("0.00") + ", perceived has Beauty " + dA.ToString("0.00") + ", perceiving has Beauty " + dB.ToString("0.00")
                + " (multiplier " + m + "); kept " + would + ", moved " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_31644"] = would; res["fixed_31645"] = fix; res["errors_31646"] = err;
            return res;
        }
    }
}
