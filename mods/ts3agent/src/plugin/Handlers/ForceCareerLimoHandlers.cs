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
    //   Sim: `sim` if given, else up to 10 NPCs of normal households with a home lot (Political first, then young adults and
    //   adults with no job, who join Political at the nearest City Hall), each promoted (EA's PromoteSim) to
    //   Political.kLevelForLimo, until EA's GetOwnedAndUsableVehicle answers a throwaway CarLimo for one (a Sim with a car
    //   of its own gets that car instead). The step throws, with each skipped Sim's answers, when none does.
    //   A core mod can make this impossible: simler90's Gameplay Core Mod asks the career branches only with bAddPending true,
    //   and the UFO test passes false. There Sim.GetCareerCar still answers a limo but the vehicle answer is null, no route
    //   leaks a limo and careerlimo has nothing to do; the step says so. Run the force without such a core mod.
    //   n 0: no routes; only asks EA's private Sim.GetCareerCar outside the UFO test, as a career ride does, through the
    //   hook when it is installed. Line "careerlimo career car (switch off|on): ...; verdict: KEPT|LOST". Works with that mod.
    //   Else n x EA's sim.CreateRoute(); out-of-world limos counted before and after.
    //   Line "careerlimo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = n new limos and would (41801)
    //   up by n; FIXED = no new limo and fixed (41800) up by n.
    public static partial class Handlers
    {
        delegate Car ClfCarFn();
        static void RegisterForceCareerLimo() { Dispatcher.Register("careerlimo_force", ForceCareerLimo); }

        static int ClfLimosOut()
        {
            int n = 0;
            foreach (CarpoolWithDriver v in Sims3.Gameplay.Queries.GetObjects<CarpoolWithDriver>())
                if (v != null && !v.HasBeenDestroyed && (v is CarLimo || v is HoverCarLimo) && !v.InWorld) n++;
            return n;
        }

        // Candidates in order: `sim` if given; else NPCs of a normal household with a home lot (no service or special
        // household), those already in Political first, then young adults and adults with no job.
        static List<Sim> ClfCandidates(Args a)
        {
            List<Sim> r = new List<Sim>();
            if (a.Has("sim")) { Sim one = Util.FindSimDescription(a, "sim").CreatedSim; if (one != null) r.Add(one); return r; }
            Household active = Household.ActiveHousehold;
            List<Sim> jobless = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.SimDescription == null) continue;
                Household h = s.Household;
                if (h == null || h == active || h.IsSpecialHousehold || s.LotHome == null) continue;
                if (s.Occupation is Political) r.Add(s);
                else if (s.Occupation == null && (s.SimDescription.YoungAdult || s.SimDescription.Adult)) jobless.Add(s);
            }
            r.AddRange(jobless);
            return r;
        }

        // The type of a car answer; a throwaway one is destroyed at once.
        static string ClfTake(Vehicle v)
        {
            if (v == null) return "null";
            string t = v.GetType().Name;
            if (v.DestroyOnRelease && !v.HasBeenDestroyed) v.Destroy();
            return t;
        }

        // EA's private Sim.GetCareerCar (careerlimo's hook target) for one Sim, outside the UFO test.
        static string ClfSimCar(Sim sim)
        {
            MethodInfo m = typeof(Sim).GetMethod("GetCareerCar", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
            if (m == null) throw new McpException("careerlimo_force: Sim.GetCareerCar not found");
            return ClfTake(((ClfCarFn)Delegate.CreateDelegate(typeof(ClfCarFn), sim, m))());  // bind-ok: EA's concrete Sim.GetCareerCar (hooked by a fix: MethodInfo.Invoke throws TargetException)
        }

        // Puts one Sim at the limo level; null when that does not work or (needVehicle) when EA's vehicle answer for it is no
        // throwaway limo, so it cannot show the leak (reason in why).
        static Political ClfMakeLimoSim(Sim sim, int limoLevel, bool needVehicle, out string why)
        {
            why = null;
            if (!(sim.Occupation is Political))
            {
                CareerLocation loc = Career.FindClosestCareerLocation(sim, OccupationNames.Political);
                if (loc == null) { why = "no City Hall"; return null; }
                AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                p.CharacterImportRequest = false;
                if (!sim.AcquireOccupation(p)) { why = "Political job refused"; return null; }
            }
            Political pol = sim.Occupation as Political;
            for (int i = 0; i < 12 && pol != null && pol.Level < limoLevel; i++) pol.PromoteSim();
            if (pol == null || pol.Level < limoLevel) { why = "level " + (pol != null ? pol.Level : 0) + " < " + limoLevel; return null; }
            if (!needVehicle) return pol;
            Vehicle probe = sim.GetOwnedAndUsableVehicle(sim.LotHome, false, false, false, true);
            bool probeLimo = probe != null && probe.DestroyOnRelease && probe is CarLimo;
            string probeType = ClfTake(probe);
            if (probeLimo) return pol;
            // the two answers under it: the hooked Sim method and the career's own
            string simCar = ClfSimCar(sim);
            why = "vehicle answer " + probeType + ", Sim.GetCareerCar answer " + simCar + ", Political.GetCareerCar answer " + ClfTake(pol.GetCareerCar());
            // EA's vehicle method ends in Sim.GetCareerCar, so null above a limo means its body is not EA's
            if (probe == null && simCar == "CarLimo") why += " (a core mod skips the career car in the UFO test: no leak in this install)";
            return null;
        }

        static object ForceCareerLimo(Args a)
        {
            RequireLive();
            if (!GameUtils.IsInstalled(ProductVersion.EP8)) throw new McpException("careerlimo_force: Seasons is not installed (EA's UFO test runs only with it)");
            int n = (int)a.Long("n", 20);
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 41808) throw new McpException("careerlimo_force: ts3fixes counters too short (this ts3fixes build has no careerlimo)");
            FieldInfo lvlF = typeof(Political).GetField("kLevelForLimo", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            int limoLevel = lvlF != null ? Convert.ToInt32(lvlF.GetValue(null)) : 7;
            List<Sim> cands = ClfCandidates(a);
            if (cands.Count == 0) throw new McpException("careerlimo_force: no NPC in Political and no NPC young adult or adult without a job in a normal household with a home");
            Sim sim = null; Political pol = null; List<string> tried = new List<string>();
            for (int k = 0; k < cands.Count && k < 10 && pol == null; k++)
            {
                string why;
                Political p = ClfMakeLimoSim(cands[k], limoLevel, n > 0, out why);
                if (p != null) { sim = cands[k]; pol = p; }
                else tried.Add(cands[k].FullName + ": " + why);
            }
            if (pol == null) throw new McpException("careerlimo_force: no candidate NPC gets a throwaway career limo from EA (the case cannot be shown): " + string.Join("; ", tried.ToArray()));
            bool? on = ModOn("careerlimo");
            if (n <= 0)
            {
                string simCar = ClfSimCar(sim), own = ClfTake(pol.GetCareerCar());
                Dictionary<string, object> car = Util.Obj();
                car["line"] = "careerlimo career car (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + ", Political level " + pol.Level + ", Sim.GetCareerCar answer " + simCar
                    + ", Political.GetCareerCar answer " + own + "; verdict: " + (own != "null" && simCar == own ? "KEPT" : "LOST");
                return car;
            }
            int out0 = ClfLimosOut(), fixd0 = c[41800], would0 = c[41801], err0 = c[41802];
            for (int i = 0; i < n; i++) sim.CreateRoute();
            int made = ClfLimosOut() - out0, fixd = c[41800] - fixd0, would = c[41801] - would0, err = c[41802] - err0;
            string verdict = err > 0 ? "NOBUG" : on == true ? (made <= 0 && fixd >= n ? "FIXED" : "NOBUG") : (made >= n && would >= n ? "BROKEN" : "NOBUG");
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "careerlimo force (switch " + (on == true ? "on" : "off") + "): " + sim.FullName + (tried.Count > 0 ? " (skipped " + tried.Count + ": " + string.Join("; ", tried.ToArray()) + ")" : "") + ", Political level " + pol.Level + " (limo from " + limoLevel + "), " + n
                + " routes created; new out-of-world limos " + made + ", would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["made"] = made; res["would_41801"] = would; res["fixed_41800"] = fixd; res["errors_41802"] = err;
            return res;
        }
    }
}
