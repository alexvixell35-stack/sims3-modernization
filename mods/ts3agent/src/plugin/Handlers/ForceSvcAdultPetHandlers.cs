using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // svcadultpet_force (repro svcadultpet-force, docs/2139): EA's "household adult" predicates of the police and the
    // firefighter situations accept a grown animal of the household.
    //   {op: "setup"}   picks a grown animal of the active household whose Sim object is in the world; with none, makes an
    //                   adult dog (EA's GeneticsPet.MakeRandomPet), adds it to the active household and instantiates it on
    //                   the home lot ("undo" removes it). The bug needs a household member, so this is the one repro
    //                   step that touches the active household. Remembers the counters.
    //   {op: "trigger"} calls EA's PoliceSituation.IsHouseholdAdultSim(animal) and, when the animal stands on its home
    //                   lot, FirefighterSituation+StartBusinessOrChargeFine.IsAdultSimFromServiceRequestingLot(animal):
    //                   the predicates GetNearestHouseholdAdultSim / GetSimToScold run per Sim object on the lot.
    //                   The counters are taken right before these synchronous calls.
    //   {op: "read"}    line "svcadultpet force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the calls' counter deltas.
    //                   BROKEN = the animal is accepted (would up); FIXED = it is refused (fixed up).
    //   {op: "undo"}    removes a dog setup made.
    public static partial class Handlers
    {
        static void RegisterForceSvcAdultPet() { Dispatcher.Register("svcadultpet_force", ForceSvcAdultPet); }

        static Sim sSvaPet;
        static SimDescription sSvaMade;
        static bool sSvaPolice, sSvaFire, sSvaFireAsked;
        static int[] sSvaBase, sSvaAfter;
        const int kSvaWould = 28608, kSvaFixed = 28609, kSvaErr = 28610;

        static int[] SvaCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSvaErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SvaGrownAnimal(Sim s, Household h)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && !s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove
                && s.Household == h && s.InteractionQueue != null;
        }

        static object ForceSvcAdultPet(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSvaMade != null; SvaUndo(); Dictionary<string, object> u = Util.Obj(); u["dog_removed"] = had; return u; }
            Sim active = Sim.ActiveActor;
            if (active == null || active.Household == null || active.LotHome == null) throw new McpException("svcadultpet_force: no active Sim with a home lot");
            Household h = active.Household;
            if (op == "setup")
            {
                if (!SvaGrownAnimal(sSvaPet, h))
                {
                    sSvaPet = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (SvaGrownAnimal(s, h)) { sSvaPet = s; if (s.LotCurrent == active.LotHome) break; }
                }
                if (sSvaPet == null)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("svcadultpet_force needs Pets (EP5) for a dog");
                    if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) throw new McpException("svcadultpet_force: the active household has no room for a dog");
                    SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (dog == null) throw new McpException("svcadultpet_force: the game made no dog");
                    GeneticsPet.AssignRandomTraits(dog);
                    h.Add(dog);
                    sSvaMade = dog;
                    Sim ds = dog.Instantiate(Service.GetPositionInRandomLot(active.LotHome));
                    if (!SvaGrownAnimal(ds, h)) { SvaUndo(); throw new McpException("svcadultpet_force: the dog did not instantiate as a grown household animal"); }
                    sSvaPet = ds;
                }
                sSvaBase = (int[])SvaCounters().Clone();
                sSvaAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["animal"] = sSvaPet.FullName; r["species"] = sSvaPet.SimDescription.Species.ToString(); r["age"] = sSvaPet.SimDescription.Age.ToString();
                r["on_home_lot"] = sSvaPet.LotCurrent == active.LotHome; r["dog_made"] = sSvaMade != null;
                return r;
            }
            if (sSvaPet == null || sSvaBase == null) throw new McpException("svcadultpet_force: run op setup first");
            if (op == "trigger")
            {
                if (!SvaGrownAnimal(sSvaPet, h)) throw new McpException("svcadultpet_force: the setup no longer holds (run op setup again)");
                MethodInfo fire = typeof(FirefighterSituation.StartBusinessOrChargeFine).GetMethod("IsAdultSimFromServiceRequestingLot", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (fire == null) throw new McpException("svcadultpet_force: IsAdultSimFromServiceRequestingLot not found");
                sSvaFireAsked = sSvaPet.LotCurrent != null && sSvaPet.LotCurrent == sSvaPet.LotHome;
                sSvaBase = (int[])SvaCounters().Clone();  // deltas of these synchronous calls only
                sSvaPolice = PoliceSituation.IsHouseholdAdultSim(sSvaPet);
                sSvaFire = sSvaFireAsked && (bool)fire.Invoke(null, new object[] { sSvaPet });
                sSvaAfter = (int[])SvaCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["police_accepts"] = sSvaPolice; t["firefighter_asked"] = sSvaFireAsked; t["firefighter_accepts"] = sSvaFire;
                return t;
            }
            if (op != "read") throw new McpException("svcadultpet_force: op setup|trigger|read|undo");
            if (sSvaAfter == null) throw new McpException("svcadultpet_force: run op trigger before read");
            int would = sSvaAfter[kSvaWould] - sSvaBase[kSvaWould], fix = sSvaAfter[kSvaFixed] - sSvaBase[kSvaFixed], err = sSvaAfter[kSvaErr] - sSvaBase[kSvaErr];
            bool? on = ModOn("svcadultpet");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sSvaPolice ? "BROKEN" : fix > 0 && would == 0 && !sSvaPolice && !sSvaFire ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "svcadultpet force (switch " + (on == true ? "on" : "off") + "): " + sSvaPet.FullName + " (" + sSvaPet.SimDescription.Species + ", "
                + sSvaPet.SimDescription.Age + ") as the household adult: police predicate " + (sSvaPolice ? "accepts" : "refuses") + ", firefighter predicate "
                + (!sSvaFireAsked ? "not asked (animal not on its home lot)" : sSvaFire ? "accepts" : "refuses") + "; animal accepted " + would + ", refused " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_28608"] = would; res["fixed_28609"] = fix; res["errors_28610"] = err;
            return res;
        }

        static void SvaUndo()
        {
            if (sSvaMade != null)
            {
                try { if (sSvaMade.Household != null) sSvaMade.Household.Remove(sSvaMade); sSvaMade.Dispose(true, false, true); } catch (Exception) { }
                sSvaMade = null;
                sSvaPet = null;
            }
        }
    }
}
