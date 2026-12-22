using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // celeblimo_force (repro celeblimoworld-force, docs/2740): the player path of Sim.GetVehicle gives a Sim of limo level
    // a limo with a driver in China, Egypt, France and at University, where Vehicle.CreateTaxi gives everyone else a taxi
    // bicycle or scooter. One call per arm, for the switch state it finds:
    //   the active Sim (throws outside a world with special car rules, with a vehicle of its own that EA would pick, or
    //   with something in its right hand: the case cannot be shown then); its queue cleared; its celebrity level raised
    //   to EA's limo level for the call only (the CelebrityManager field, no level-up events), then EA's real
    //   sim.GetVehicle(lot, false); the vehicle (and a limo's driver) destroyed again, the level put back.
    //   Line "celeblimoworld force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = a car came back and
    //   would (29901) is up; FIXED = the world's taxi came back and fixed (29900) is up.
    public static partial class Handlers
    {
        const int kClfFixed = 29900, kClfWould = 29901, kClfErr = 29902, kClfSeen = 29903;

        static void RegisterForceCelebLimo() { Dispatcher.Register("celeblimo_force", ForceCelebLimo); }

        static object ForceCelebLimo(Args a)
        {
            RequireLive();
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.SimDescription == null) throw new McpException("celeblimo_force: no active Sim in the world");
            WorldName world = GameUtils.GetCurrentWorld();
            if (!Vehicle.WorldHasSpecialCarRules(world)) throw new McpException("celeblimo_force: world " + world + " has no special car rules (needs China, Egypt, France or University): the case cannot be shown here");
            if (sim.IsNPC) throw new McpException("celeblimo_force: the active Sim counts as an NPC");
            FieldInfo minF = typeof(Sim).GetField("kMinCelebrityLevelForLimo", any), lvlF = typeof(CelebrityManager).GetField("mLevel", any);
            CelebrityManager cm = sim.SimDescription.CelebrityManager;
            if (minF == null || lvlF == null || cm == null) throw new McpException("celeblimo_force: Sim.kMinCelebrityLevelForLimo / CelebrityManager.mLevel not found");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kClfSeen) throw new McpException("celeblimo_force: ts3fixes counters too short (this ts3fixes build has no celeblimoworld)");
            if (sim.InteractionQueue != null) sim.InteractionQueue.CancelAllInteractions();
            if (sim.GetObjectInRightHand() != null) throw new McpException("celeblimo_force: the Sim carries something (EA skips own vehicles then; put it down first)");
            Vehicle own = sim.GetOwnedAndUsableVehicle(sim.LotCurrent, false, true, false, false);
            if (own != null) throw new McpException("celeblimo_force: the Sim has a vehicle of its own here (" + own.GetType().Name + "): EA picks it before any taxi or limo, the case cannot be shown");
            int min = Convert.ToInt32(minF.GetValue(null));
            object oldLevel = lvlF.GetValue(cm);
            int fixd0 = c[kClfFixed], would0 = c[kClfWould], err0 = c[kClfErr], seen0 = c[kClfSeen];
            string got = "null";
            bool isCar = false, isNull = true;
            try
            {
                if (Convert.ToInt32(oldLevel) < min) lvlF.SetValue(cm, Convert.ChangeType(min, lvlF.FieldType));
                Vehicle v = sim.GetVehicle(sim.LotCurrent, false);
                if (v != null)
                {
                    isNull = false; isCar = v is Car; got = v.GetType().Name;
                    CarNpcWithNpcDriver limo = v as CarNpcWithNpcDriver;
                    Sim driver = limo == null ? null : limo.Driver;
                    if (driver != null && !driver.HasBeenDestroyed)
                    {
                        NpcDriversManager dm = CarNpcManager.Singleton == null ? null : CarNpcManager.Singleton.NpcDriversManager;
                        if (dm != null && dm.IsNpcDriver(driver)) dm.ReleaseNpcDriver(driver);
                        driver.Destroy();
                    }
                    if (!v.HasBeenDestroyed) v.Destroy();
                }
            }
            finally { lvlF.SetValue(cm, oldLevel); }
            int fixd = c[kClfFixed] - fixd0, would = c[kClfWould] - would0, err = c[kClfErr] - err0, seen = c[kClfSeen] - seen0;
            bool? on = ModOn("celeblimoworld");
            string verdict = err > 0 || isNull ? "NOBUG" : on == true ? (!isCar && fixd > 0 ? "FIXED" : "NOBUG") : (isCar && would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "celeblimoworld force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", world " + world + ", celebrity level " + Math.Max(min, Convert.ToInt32(oldLevel)) + " for the call (limo from " + min
                + ", own level " + oldLevel + "), GetVehicle gave " + got + (isCar ? " (a car)" : "") + "; seen " + seen + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kClfWould] = would; res["fixed_" + kClfFixed] = fixd; res["errors_" + kClfErr] = err;
            return res;
        }
    }
}
