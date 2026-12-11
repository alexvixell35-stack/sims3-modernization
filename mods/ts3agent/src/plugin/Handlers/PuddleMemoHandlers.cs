using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Set-up of the forced reachmemopuddle repro (reachmemo-puddle-force): rain puddles where the repro wants them, and
    // EA's autonomous Splash in Puddle asked and queued as autonomy does. TEST-ONLY.
    public static partial class Handlers
    {
        static void RegisterPuddleMemo()
        {
            Dispatcher.Register("rain_puddle", RainPuddle);
            Dispatcher.Register("splash_puddle", SplashPuddle);
        }

        // rain_puddle {near, rain?: hours} | {scan: true} (below): the lot's rain puddles, as Splash in Puddle sees them. Rain puddles are made only by the
        // weather (native: the weather manager's puddle owner, refreshed with the weather, docs/126 row 6); the RainPuddle floor
        // feature set from script does not reach World.GetRainPuddles (s2839: 3 tiles set, 0 puddles), so rain makes them:
        // rain: SeasonsManager.ForceRequestRainWithIntensity(Heavy, hours), the call the weather cheat uses (EP8). Answers the
        // lot's rain puddles, how many Run's own filter accepts (Terrain.SplashInPuddle.IsPuddleValid, outdoors only), and the
        // three nearest valid ones' distances from near (Run plans those three; distinct distances keep its picks stable).
        // scan: true (rmpuddle1211b: 300 s of rain made 0 puddles on East Tradewinds Shipping Co.): every lot strand_box may use
        // (not a world lot, not the active household's home) with its valid rain puddles, best first; the best one is what
        // lot "rain" names in later steps. [verified, Ghidra 0xD6DEF0] the engine's puddle test samples the weather manager's
        // world puddle grid (+0xB08) at the point times the wetness, after an outdoor-tile test and, on some lots, a sea-level
        // test; [inferred] so where puddles form is set by that grid, not by the lot type: the scan finds where they did.
        static ulong sRainLotId;
        static Lot RainScanLot()
        {
            if (sRainLotId == 0) return null;
            foreach (Lot l in LotManager.AllLots) if (l != null && l.LotId == sRainLotId) return l;
            return null;
        }

        // EA's AutonomousSplashInPuddle tuning (EP8 ITUN): ages C-E, not Hydrophobic, not Frankenstein (SimBot), and every
        // Lot flag false, so Autonomy.CheckAvailabilityOnLot passes outdoors only on the Sim's own home lot (rmpuddle1211c:
        // Lola Belle, a visitor outside on The Gentry, was refused, queued false). A settled resident instantiated now.
        static bool SplashResident(SimDescription sd, Lot home)
        {
            if (sd == null || sd.IsPet || sd.Household == null || sd.Household.LotHome != home || !Util.InWorldNow(sd) || !Settled(sd)) return false;
            if (sd.ToddlerOrBelow || sd.TraitManager == null || sd.TraitManager.HasElement(TraitNames.Hydrophobic)) return false;
            return sd.OccultManager == null || !sd.OccultManager.HasOccultType(OccultTypes.Frankenstein);
        }

        static object RainScan(Args a)
        {
            Household hh = Household.ActiveHousehold;
            bool homes = a.Bool("homes", false);  // only a non-active household's home lot with a SplashResident Sim
            List<KeyValuePair<int, Lot>> found = new List<KeyValuePair<int, Lot>>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || (hh != null && l == hh.LotHome)) continue;
                if (homes)
                {
                    Household lh = l.Household;
                    bool any = false;
                    if (lh != null && lh != hh) foreach (SimDescription sd in lh.AllSimDescriptions) if (SplashResident(sd, l)) { any = true; break; }
                    if (!any) continue;
                }
                int n = 0;
                foreach (Vector3 p in World.GetRainPuddles(l.LotId)) if (Terrain.SplashInPuddle.IsPuddleValid(p, false, true)) n++;
                if (n > 0) found.Add(new KeyValuePair<int, Lot>(n, l));
            }
            found.Sort(delegate(KeyValuePair<int, Lot> x, KeyValuePair<int, Lot> y) { return y.Key.CompareTo(x.Key); });
            List<object> top = new List<object>();
            for (int i = 0; i < found.Count && i < 8; i++) top.Add(found[i].Value.Name + " " + found[i].Key);
            Dictionary<string, object> r = Util.Obj();
            r["best_valid"] = found.Count > 0 ? found[0].Key : 0;  // first: the until line prints the start only
            r["best"] = found.Count > 0 ? found[0].Value.Name : null;
            r["lots_with_puddles"] = found.Count;
            r["top"] = top;
            r["weather"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString();
            sRainLotId = found.Count > 0 ? found[0].Value.LotId : 0;
            return r;
        }

        static object RainPuddle(Args a)
        {
            RequireLive();
            if (a.Bool("scan", false)) return RainScan(a);
            GameObject t = FindTarget(a, "near");
            Dictionary<string, object> r = Util.Obj();
            if (a.Has("rain"))
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("rain_puddle rain needs Seasons (EP8)");
                float hours = (float)a.Double("rain", 6);
                Sims3.Gameplay.Seasons.SeasonsManager.ForceRequestRainWithIntensity(Sims3.SimIFace.Enums.PrecipitationIntensity.Heavy, hours);
                r["rain_hours"] = hours;
            }
            Lot lot = LotManager.GetLotAtPoint(t.Position);
            if (lot == null) throw new McpException("rain_puddle: no lot at " + Pos(t.Position));
            List<Vector3> all = World.GetRainPuddles(lot.LotId);
            List<float> d = new List<float>();
            foreach (Vector3 p in all)
                if (Terrain.SplashInPuddle.IsPuddleValid(p, false, true)) d.Add((p - t.Position).Length());
            d.Sort();
            List<object> near = new List<object>();
            for (int i = 0; i < 3 && i < d.Count; i++) near.Add(Math.Round(d[i], 2));
            r["lot"] = lot.Name;
            r["puddles"] = all.Count;
            r["valid"] = d.Count;
            r["nearest"] = near;
            r["weather"] = Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString();
            return r;
        }

        // splash_puddle {sim, test?: false}: Sim.AutonomousSplashInPuddle as autonomy has it. test: its Definition's Test with
        // autonomous parameters (the call the autonomy search makes, so a patched Test answers); else the interaction is
        // queued with autonomous priority and flag (its Run plans the nearest valid puddles).
        static object SplashPuddle(Args a)
        {
            RequireLive();
            Sim s = Util.FindSim(a, "sim");
            Type ia = typeof(Sim).GetNestedType("AutonomousSplashInPuddle", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo sf = ia != null ? ia.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            InteractionDefinition def = sf != null ? sf.GetValue(null) as InteractionDefinition : null;
            if (def == null) throw new McpException("splash_puddle: Sim.AutonomousSplashInPuddle.Singleton not found");
            InteractionPriority pri = new InteractionPriority(InteractionPriorityLevel.Autonomous);
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName;
            r["lot_puddles"] = s.LotCurrent != null ? World.GetRainPuddles(s.LotCurrent.LotId).Count : 0;
            if (a.Bool("test", false))
            {
                InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(def, s), s, pri, true, true);
                GreyedOutTooltipCallback cb = null;
                r["test"] = def.Test(ref ip, ref cb).ToString();
                return r;
            }
            InteractionInstance i = def.CreateInstance(s, s, pri, true, true);
            bool queued = i != null && s.InteractionQueue.Add(i);
            r["queued"] = queued;
            if (!queued)  // why: EA's test as autonomy asks it (rmpuddle1211c only showed queued false)
            {
                InteractionInstanceParameters ip = new InteractionInstanceParameters(new InteractionObjectPair(def, s), s, pri, true, true);
                GreyedOutTooltipCallback cb = null;
                r["test"] = def.Test(ref ip, ref cb).ToString();
            }
            return r;
        }
    }
}
