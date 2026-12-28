using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // lessgarbage (docs/12586, on): five EA functions that throw away the most script memory during play (measured with [GcWho], docs/12585) do the same work
    // without the throw-away copies. About every 270 MB of them the game stops for 0.7-1.4 s to clean up.
    //   walk style: SortedList.Values makes a new object at each read, and the loop reads it 129 times a call. Read once.
    //   motive bars: the Sim's motives are walked in place instead of through a copy (the update itself keeps its copy in a kept list: motivebuf, MotiveBuf.cs, on now too).
    //   Sim panel: each motive change builds 24 strings and 12 icon keys that depend only on the species. Built once per species, then copied into a kept object.
    //   all Sims in town: the list starts at the size it had last time, so it does not grow step by step.
    //   motive tunings of a new Sim: the table starts at the size it had last time.
    // Counters [120717] would (off) / [120718] walk style / [120719] motive bars / [120720] Sim panel / [120721] town list / [120722] motive tables / [120723] errors.
    public static partial class Fixes
    {
        const int kLgSlot = 120717;
        static FieldInfo sLgWalk, sLgOccults, sLgOwner, sLgTunings;
        static int sLgTown, sLgTable;
        static readonly Dictionary<int, SimInfo.SimOccultInfo> sLgPlain = new Dictionary<int, SimInfo.SimOccultInfo>();     // by species, never handed out
        static readonly Dictionary<OccultManager, SimInfo.SimOccultInfo[]> sLgKept = new Dictionary<OccultManager, SimInfo.SimOccultInfo[]>();

        static void ApplyLessGarbage()
        {
            const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
            sLgWalk = typeof(SimRoutingComponent).GetField("mWalkStyleRequests", f);
            sLgOccults = typeof(OccultManager).GetField("mOccultList", f);
            sLgOwner = typeof(OccultManager).GetField("mOwnerDescription", f);
            sLgTunings = typeof(Sim).GetField("mMotiveTuning", f);
            sLgMotives = typeof(Motives).GetField("mMotives", f);
            if (sLgWalk != null) Patch(typeof(SimRoutingComponent), "UpdateWalkStyle", Type.EmptyTypes, typeof(LgWalkHook), "WalkHook", "WalkOrig");
            if (sLgMotives != null) Patch(typeof(Motives), "UpdateMotiveLerp", new Type[] { typeof(float) }, typeof(LgLerpHook), "LerpHook", "LerpOrig");
            if (sLgOccults != null && sLgOwner != null) Patch(typeof(OccultManager), "GetSimOccultInfo", Type.EmptyTypes, typeof(LgOccultHook), "InfoHook", "InfoOrig");
            Patch(typeof(Household), "EveryHumanSimDescription", Type.EmptyTypes, typeof(LgTownHook), "TownHook", "TownOrig");
            if (sLgTunings != null) Patch(typeof(Sim), "UpdateMotiveTunings", Type.EmptyTypes, typeof(LgTableHook), "TableHook", "TableOrig");
            World.OnWorldLoadStartedEventHandler += LgForget;
            World.OnWorldQuitEventHandler += LgForget;
        }
        static void LgForget(object sender, EventArgs e) { sLgKept.Clear(); }
        static FieldInfo sLgMotives;

        static bool sLgAsEa;   // the harness check asks for EA's own answer
        static bool LgOn()
        {
            if (sLgAsEa) return false;
            if (ShortcutOn("lessgarbage")) return true;
            PatchCounters()[kLgSlot]++;
            return false;
        }

        // EA's object for this manager with the content of a new one. Two objects take turns, so the one the Sim panel shows is not the one filled next.
        static SimInfo.SimOccultInfo LgFresh(OccultManager m, CASAgeGenderFlags species)
        {
            SimInfo.SimOccultInfo plain;
            if (!sLgPlain.TryGetValue((int)species, out plain)) sLgPlain[(int)species] = plain = new SimInfo.SimOccultInfo(species);
            SimInfo.SimOccultInfo[] two;
            if (!sLgKept.TryGetValue(m, out two))
            {
                if (sLgKept.Count >= 64) sLgKept.Clear();
                sLgKept[m] = two = new SimInfo.SimOccultInfo[] { new SimInfo.SimOccultInfo(species), new SimInfo.SimOccultInfo(species) };
            }
            SimInfo.SimOccultInfo r = two[1];
            two[1] = two[0]; two[0] = r;
            r.OccultType = plain.OccultType;
            r.OccultProductVersion = plain.OccultProductVersion;
            r.ShowGenderIcon = plain.ShowGenderIcon;
            r.ShowAgeIcon = plain.ShowAgeIcon;
            r.ShowMotiveOverlays = plain.ShowMotiveOverlays;
            r.MagicMotiveValue = plain.MagicMotiveValue;
            Array.Copy(plain.MotiveNameID, r.MotiveNameID, plain.MotiveNameID.Length);
            Array.Copy(plain.MotiveDescriptionID, r.MotiveDescriptionID, plain.MotiveDescriptionID.Length);
            for (int i = 0; i < SimInfo.kMaxMotives; i++) { r.MotiveIconPNGKey[i, 0] = plain.MotiveIconPNGKey[i, 0]; r.MotiveIconPNGKey[i, 1] = plain.MotiveIconPNGKey[i, 1]; }
            return r;
        }

        public class LgWalkHook
        {
            public void WalkHook()
            {
                if (!LgOn()) { WalkOrig(); return; }
                int[] c = PatchCounters();
                try
                {
                    SimRoutingComponent me = (SimRoutingComponent)(object)this;
                    SortedList<Sim.WalkStyle, int> l = sLgWalk.GetValue(me) as SortedList<Sim.WalkStyle, int>;
                    if (l != null)
                    {
                        IList<int> wanted = l.Values;
                        int i = l.Count - 1;
                        while (i >= 0 && wanted[i] <= 0) i--;
                        me.SimWalkStyle = i >= 0 ? l.Keys[i] : Sim.WalkStyle.AutoSelect;
                        c[kLgSlot + 1]++;
                        return;
                    }
                }
                catch (Exception) { c[kLgSlot + 6]++; }
                WalkOrig();
            }
            public void WalkOrig() { } // receives SimRoutingComponent.UpdateWalkStyle
        }

        public class LgLerpHook
        {
            public void LerpHook(float simMinutesPassed)
            {
                if (!LgOn()) { LerpOrig(simMinutesPassed); return; }
                Dictionary<int, Motive> d = sLgMotives.GetValue(this) as Dictionary<int, Motive>;
                if (d == null) { LerpOrig(simMinutesPassed); return; }
                foreach (KeyValuePair<int, Motive> kv in d) // no pause and no change to the table in here: UpdateMotiveLerp of a motive only moves its own shown value
                {
                    switch (kv.Value.Commodity)
                    {
                        case CommodityKind.Bladder:
                        case CommodityKind.Hunger:
                        case CommodityKind.Energy:
                        case CommodityKind.Hygiene:
                        case CommodityKind.Fun:
                        case CommodityKind.Social:
                        case CommodityKind.MagicFatigue:
                        case CommodityKind.VampireThirst:
                        case CommodityKind.AlienBrainPower:
                        case CommodityKind.MermaidDermalHydration:
                        case CommodityKind.AuraPower:
                            kv.Value.UpdateMotiveLerp(simMinutesPassed);
                            break;
                    }
                }
                PatchCounters()[kLgSlot + 2]++;
            }
            public void LerpOrig(float simMinutesPassed) { } // receives Motives.UpdateMotiveLerp
        }

        public class LgOccultHook
        {
            public SimInfo.SimOccultInfo InfoHook()
            {
                if (!LgOn()) return InfoOrig();
                int[] c = PatchCounters();
                try
                {
                    OccultManager me = (OccultManager)(object)this;
                    SimDescription owner = sLgOwner.GetValue(me) as SimDescription;
                    if (owner != null)
                    {
                        SimInfo.SimOccultInfo info = LgFresh(me, owner.Species);
                        List<OccultBaseClass> l = sLgOccults.GetValue(me) as List<OccultBaseClass>;
                        if (l != null && l.Count > 0) l[0].UpdateSimOccultInfo(ref info);
                        else if (owner.IsAlienEvolved) AlienUtils.GetAlienOccultInfo(ref info);
                        c[kLgSlot + 3]++;
                        return info;
                    }
                }
                catch (Exception) { c[kLgSlot + 6]++; }
                return InfoOrig();
            }
            public SimInfo.SimOccultInfo InfoOrig() { return null; } // receives OccultManager.GetSimOccultInfo
        }

        public static class LgTownHook
        {
            public static List<SimDescription> TownHook()
            {
                if (!LgOn()) return TownOrig();
                List<SimDescription> list = new List<SimDescription>(sLgTown + 8);
                foreach (Household h in Household.sHouseholdList) if (!h.IsPreviousTravelerHousehold) list.AddRange(h.SimDescriptions);
                sLgTown = list.Count;
                PatchCounters()[kLgSlot + 4]++;
                return list;
            }
            public static List<SimDescription> TownOrig() { return null; } // receives Household.EveryHumanSimDescription
        }

        public class LgTableHook
        {
            public void TableHook()
            {
                bool on = LgOn();
                Dictionary<int, MotiveTuning> d = null;
                try
                {
                    d = sLgTunings.GetValue(this) as Dictionary<int, MotiveTuning>;
                    if (on && sLgTable > 0 && d != null && d.Count == 0) { sLgTunings.SetValue(this, d = new Dictionary<int, MotiveTuning>(sLgTable + 8)); PatchCounters()[kLgSlot + 5]++; }
                }
                catch (Exception) { PatchCounters()[kLgSlot + 6]++; }
                TableOrig();
                if (d != null && d.Count > sLgTable) sLgTable = d.Count;
            }
            public void TableOrig() { } // receives Sim.UpdateMotiveTunings
        }
    }
}
