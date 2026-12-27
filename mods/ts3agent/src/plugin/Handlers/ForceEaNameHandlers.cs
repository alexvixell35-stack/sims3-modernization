using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/2214, Eiffel Tower half (repro eanamerefs-force; op run prints "eanamerefs force (switch off|on):
    // ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas). An Eiffel Tower made for the test, kept out of the world,
    // turns its woohoo effect on as EA does for a couple inside; the name of the effect it asks for tells the verdict.
    // The future cooking class needs the future world, so it has no step here.
    public static partial class Handlers
    {
        static void RegisterForceEaName() { Dispatcher.Register("eanamerefs_force", EaNameForce); }

        static object EaNameForce(Args a)
        {
            RequireLive();
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 16251) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            EiffelTower tower = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x009897E1, 0x02DC343F, 0x08000000)) as EiffelTower;
            if (tower == null) throw new McpException("no Eiffel Tower (World Adventures missing?)");
            int fixedWas = c[12000], errWas = c[12002], wouldWas = c[16251];
            bool plays;
            string asked;
            try
            {
                tower.TurnOnWooHooEffect();
                VisualEffect fx = typeof(EiffelTower).GetField("mWooHooEffect", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tower) as VisualEffect;
                asked = fx == null ? "none" : fx.EffectName;
                // the effect calls answer alike for a known and a made-up name (run of 2026-12-27), so the packs' effect name table decides (docs/2214)
                plays = asked == "ep1EiffelTowerWooHooPetals";
                tower.TurnOffWooHooEffect();
            }
            finally { tower.Destroy(); }
            int fixd = c[12000] - fixedWas, err = c[12002] - errWas, would = c[16251] - wouldWas;
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && !plays ? "BROKEN" : fixd > 0 && would == 0 && plays ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "eanamerefs force (switch " + (ModOn("eanamerefs") == true ? "on" : "off") + "): the Eiffel Tower asks for the effect " + asked + (plays ? ", which exists" : ", which no pack holds")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }
    }
}
