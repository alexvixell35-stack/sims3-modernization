using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // careerlimo_force {sim?, n?: 20} (repro careerlimo-force, docs/4700): with Seasons installed, every route a Sim creates
    // runs EA's SetRouteOptions UFO test, which builds and drops a career limo for a Sim at limo level with no car.
    //   Sim: `sim` if given, else the first NPC young adult or adult in the world outside the active household with no job
    //   (it joins Political at the nearest City Hall). The Sim is promoted (EA's PromoteSim) until Political.kLevelForLimo.
    //   The step throws when the case cannot be shown: no Seasons, no City Hall, or the Sim has a car of its own (EA's
    //   GetOwnedAndUsableVehicle then answers that car, not a limo).
    //   Then n x EA's sim.CreateRoute(); out-of-world limos counted before and after.
    //   Line "careerlimo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = n new limos and would (41801)
    //   up by n; FIXED = no new limo and fixed (41800) up by n.
    public static partial class Handlers
    {
        static void RegisterForceCareerLimo() { Dispatcher.Register("careerlimo_force", ForceCareerLimo); }

        static int ClfLimosOut()
        {
            int n = 0;
            foreach (CarpoolWithDriver v in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
                if (v != null && !v.HasBeenDestroyed && (v is CarLimo || v is HoverCarLimo) && !v.InWorld) n++;
            return n;
        }

        static Sim ClfPick(Args a)
        {
            if (a.Has("sim")) return Util.FindSimDescription(a, "sim").CreatedSim;
            Household active = Household.ActiveHousehold;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription == null) continue;
                if (active != null && s.Household == active) continue;
                Political p = s.Occupation as Political;
                if (p != null) return s;
                if (s.Occupation == null && (s.SimDescription.YoungAdult || s.SimDescription.Adult)) return s;
            }
            return null;
        }

        static object ForceCareerLimo(Args a)
        {
            RequireLive();
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("careerlimo_force: Seasons is not installed (EA's UFO test runs only with it)");
            int n = (int)a.Long("n", 20);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41808) throw new McpException("careerlimo_force: ts3fixes counters too short (this ts3fixes build has no careerlimo)");
            Sim sim = ClfPick(a);
            if (sim == null) throw new McpException("careerlimo_force: no NPC young adult or adult without a job in the world");
            FieldInfo lvlF = typeof(Political).GetField("kLevelForLimo", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            int limoLevel = lvlF != null ? Convert.ToInt32(lvlF.GetValue(null)) : 7;
            if (!(sim.Occupation is Political))
            {
                CareerLocation loc = Career.FindClosestCareerLocation(sim, OccupationNames.Political);
                if (loc == null) throw new McpException("careerlimo_force: no City Hall in this world");
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                p.CharacterImportRequest = false;
                if (!sim.AcquireOccupation(p)) throw new McpException("careerlimo_force: the game refused the Political job for " + sim.FullName);
            }
            Political pol = sim.Occupation as Political;
            for (int i = 0; i < 12 && pol != null && pol.Level < limoLevel; i++) pol.PromoteSim();
            if (pol == null || pol.Level < limoLevel) throw new McpException("careerlimo_force: " + sim.FullName + " did not reach Political level " + limoLevel);
            // EA's own answer outside the UFO test: a limo built to be thrown away, or the Sim's own car (case not showable)
            Vehicle probe = sim.GetOwnedAndUsableVehicle(sim.LotHome, false, false, false, true);
            string probeType = probe != null ? probe.GetType().Name : "null";
            bool probeLimo = probe != null && probe.DestroyOnRelease && probe is CarLimo;
            if (probe != null && probe.DestroyOnRelease && !probe.HasBeenDestroyed) probe.Destroy();
            if (!probeLimo) throw new McpException("careerlimo_force: " + sim.FullName + "'s vehicle answer is " + probeType + ", not a career limo: the case cannot be shown with this Sim");
            int out0 = ClfLimosOut(), fixd0 = c[41800], would0 = c[41801], err0 = c[41802];
            for (int i = 0; i < n; i++) sim.CreateRoute();
            int made = ClfLimosOut() - out0, fixd = c[41800] - fixd0, would = c[41801] - would0, err = c[41802] - err0;
            bool? on = ModOn("careerlimo");
            string verdict = err > 0 ? "NOBUG" : on == true ? (made <= 0 && fixd >= n ? "FIXED" : "NOBUG") : (made >= n && would >= n ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "careerlimo force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", Political level " + pol.Level + " (limo from " + limoLevel + "), " + n
                + " routes created; new out-of-world limos " + made + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["made"] = made; res["would_41801"] = would; res["fixed_41800"] = fixd; res["errors_41802"] = err;
            return res;
        }
    }
}
