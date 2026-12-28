using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of LessGarbage.cs (docs/12586): force = for every Sim in town the answer of each function through the hook against EA's own body, and the
    // script memory used by both (GC.GetTotalMemory; a turn in which a collection ran is left out). Motive bars move by 0 minutes, so nothing changes for a Sim.
    public static partial class Fixes
    {
        public static object LessgarbageCheck(string what)
        {
            string line;
            try { line = what == "result" ? LgResult() : what == "force" ? LgForce() : "lessgarbage <force|result>"; }
            catch (Exception ex) { line = "lessgarbage " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        static string LgResult()
        {
            int[] c = PatchCounters(); int s = kLgSlot;
            return "lessgarbage result (switch " + (ShortcutOn("lessgarbage") ? "on" : "off") + "): would " + s + "=" + c[s] + ", walk " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 6) + "=" + c[s + 6]
                + ", bars " + c[s + 2] + ", panel " + c[s + 3] + ", town " + c[s + 4] + ", tables " + c[s + 5] + ", motivebuf " + c[2729] + " differ " + c[2731] + " errors " + c[2732];
        }
        static bool LgSame(SimInfo.SimOccultInfo a, SimInfo.SimOccultInfo b)
        {
            if (a.OccultType != b.OccultType || a.OccultProductVersion != b.OccultProductVersion || a.ShowGenderIcon != b.ShowGenderIcon || a.ShowAgeIcon != b.ShowAgeIcon
                || a.ShowMotiveOverlays != b.ShowMotiveOverlays || a.MagicMotiveValue != b.MagicMotiveValue) return false;
            for (int i = 0; i < SimInfo.kMaxMotives; i++)
                if (a.MotiveNameID[i] != b.MotiveNameID[i] || a.MotiveDescriptionID[i] != b.MotiveDescriptionID[i] || a.MotiveIconPNGKey[i, 0] != b.MotiveIconPNGKey[i, 0]
                    || a.MotiveIconPNGKey[i, 1] != b.MotiveIconPNGKey[i, 1]) return false;
            return true;
        }
        delegate void LgDo();
        static void LgEa(LgDo f) { sLgAsEa = true; try { f(); } finally { sLgAsEa = false; } }
        static long LgEaBytes(LgDo f, int times) { sLgAsEa = true; try { return LgBytes(f, times); } finally { sLgAsEa = false; } }
        static long LgBytes(LgDo f, int times) // the middle one of 5 turns, bytes a call
        {
            List<long> all = new List<long>();
            f();
            for (int k = 0; k < 15 && all.Count < 5; k++)
            {
                long before = GC.GetTotalMemory(false);
                for (int i = 0; i < times; i++) f();
                long used = GC.GetTotalMemory(false) - before;
                if (used >= 0) all.Add(used / times);
            }
            all.Sort();
            return all.Count == 0 ? -1 : all[all.Count / 2];
        }
        static string LgForce()
        {
            bool on = ShortcutOn("lessgarbage");
            int sims = 0, walk = 0, bars = 0, panel = 0, table = 0, held = 0, occult = 0;
            Sim one = null;
            foreach (Sim each in new List<Sim>(LotManager.Actors))
            {
                Sim s = each;
                if (s == null || s.HasBeenDestroyed || s.SimRoutingComponent == null || s.Motives == null || s.OccultManager == null) continue;
                sims++;
                if (one == null && s.SimDescription.IsHuman) one = s;
                SimRoutingComponent r = s.SimRoutingComponent;
                Sim.WalkStyle was = r.SimWalkStyle;
                LgEa(delegate { r.UpdateWalkStyle(); }); Sim.WalkStyle ea = r.SimWalkStyle;
                r.SimWalkStyle = Sim.WalkStyle.Run; r.UpdateWalkStyle();
                if (r.SimWalkStyle != ea) walk++;
                r.SimWalkStyle = was;
                Dictionary<int, float> shown = new Dictionary<int, float>();
                foreach (Motive m in s.Motives.AllMotives) shown[(int)m.Commodity] = m.UIValue;
                s.Motives.UpdateMotiveLerp(0f);
                foreach (Motive m in s.Motives.AllMotives) { float v; if (!shown.TryGetValue((int)m.Commodity, out v) || v != m.UIValue) bars++; }
                SimInfo.SimOccultInfo a = null;
                LgEa(delegate { a = s.OccultManager.GetSimOccultInfo(); });
                SimInfo.SimOccultInfo b = s.OccultManager.GetSimOccultInfo(), b2 = s.OccultManager.GetSimOccultInfo();
                if (!LgSame(a, b) || !LgSame(a, b2)) panel++;
                if (ReferenceEquals(b, b2)) held++;
                if (a.OccultType != OccultTypes.None) occult++;
            }
            if (one == null) return "lessgarbage force (switch " + (on ? "on" : "off") + "): no Sim; verdict: NO STAGE";
            List<SimDescription> t1 = null;
            LgEa(delegate { t1 = Household.EveryHumanSimDescription(); });
            List<SimDescription> t2 = Household.EveryHumanSimDescription();
            int town = t1.Count == t2.Count ? 0 : 1;
            for (int i = 0; town == 0 && i < t1.Count; i++) if (!ReferenceEquals(t1[i], t2[i])) town = 1;
                        ((Dictionary<int, MotiveTuning>)sLgTunings.GetValue(one)).Clear();
            LgEa(delegate { one.UpdateMotiveTunings(); });
            Dictionary<int, MotiveTuning> d1 = new Dictionary<int, MotiveTuning>((Dictionary<int, MotiveTuning>)sLgTunings.GetValue(one));
            ((Dictionary<int, MotiveTuning>)sLgTunings.GetValue(one)).Clear();
            one.UpdateMotiveTunings();
            Dictionary<int, MotiveTuning> d2 = (Dictionary<int, MotiveTuning>)sLgTunings.GetValue(one);
            if (d1.Count != d2.Count) table++;
            foreach (KeyValuePair<int, MotiveTuning> kv in d1) { MotiveTuning x; if (!d2.TryGetValue(kv.Key, out x) || !ReferenceEquals(x, kv.Value)) table++; }
            string bytes = "bytes a call, EA/now: walk " + LgEaBytes(delegate { one.SimRoutingComponent.UpdateWalkStyle(); }, 40) + "/" + LgBytes(delegate { one.SimRoutingComponent.UpdateWalkStyle(); }, 40)
                + ", bars " + LgEaBytes(delegate { one.Motives.UpdateMotiveLerp(0f); }, 40) + "/" + LgBytes(delegate { one.Motives.UpdateMotiveLerp(0f); }, 40)
                + ", panel " + LgEaBytes(delegate { one.OccultManager.GetSimOccultInfo(); }, 40) + "/" + LgBytes(delegate { one.OccultManager.GetSimOccultInfo(); }, 40)
                + ", town " + LgEaBytes(delegate { Household.EveryHumanSimDescription(); }, 8) + "/" + LgBytes(delegate { Household.EveryHumanSimDescription(); }, 8);
            int wrong = walk + bars + panel + town + table;
            return "lessgarbage force (switch " + (on ? "on" : "off") + "): Sims " + sims + ", with a life state " + occult + ", differ: walk " + walk + " bars " + bars + " panel " + panel + " town " + town + " table " + table
                + " (" + d1.Count + " rows), same object twice " + held + "; " + bytes + "; verdict: " + (sims < 5 ? "NO STAGE" : wrong + held > 0 ? "WRONG" : on ? "FIXED" : "BROKEN");
        }
    }
}
