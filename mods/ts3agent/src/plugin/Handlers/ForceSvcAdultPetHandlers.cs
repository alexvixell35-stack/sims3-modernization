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

        static Sim sSafPet;
        static SimDescription sSafMade;
        static bool sSafPolice, sSafFire, sSafFireAsked;
        static int[] sSafBase, sSafAfter;
        const int kSafWould = 28608, kSafFixed = 28609, kSafErr = 28610;

        static int[] SafCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSafErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool SafGrownAnimal(Sim s, Household h)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && !s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove
                && s.Household == h && s.InteractionQueue != null;
        }

        static object ForceSvcAdultPet(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sSafMade != null; SafUndo(); Dictionary<string, object> u = Util.Obj(); u["dog_removed"] = had; return u; }
            Sim active = Sim.ActiveActor;
            if (active == null || active.Household == null || active.LotHome == null) throw new McpException("svcadultpet_force: no active Sim with a home lot");
            Household h = active.Household;
            if (op == "setup")
            {
                if (!SafGrownAnimal(sSafPet, h))
                {
                    sSafPet = null;
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (SafGrownAnimal(s, h)) { sSafPet = s; if (s.LotCurrent == active.LotHome) break; }
                }
                if (sSafPet == null)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("svcadultpet_force needs Pets (EP5) for a dog");
                    if (!h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) throw new McpException("svcadultpet_force: the active household has no room for a dog");
                    SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (dog == null) throw new McpException("svcadultpet_force: the game made no dog");
                    GeneticsPet.AssignRandomTraits(dog);
                    h.Add(dog);
                    sSafMade = dog;
                    Sim ds = dog.Instantiate(Service.GetPositionInRandomLot(active.LotHome));
                    if (!SafGrownAnimal(ds, h)) { SafUndo(); throw new McpException("svcadultpet_force: the dog did not instantiate as a grown household animal"); }
                    sSafPet = ds;
                }
                sSafBase = (int[])SafCounters().Clone();
                sSafAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["animal"] = sSafPet.FullName; r["species"] = sSafPet.SimDescription.Species.ToString(); r["age"] = sSafPet.SimDescription.Age.ToString();
                r["on_home_lot"] = sSafPet.LotCurrent == active.LotHome; r["dog_made"] = sSafMade != null;
                return r;
            }
            if (sSafPet == null || sSafBase == null) throw new McpException("svcadultpet_force: run op setup first");
            if (op == "trigger")
            {
                if (!SafGrownAnimal(sSafPet, h)) throw new McpException("svcadultpet_force: the setup no longer holds (run op setup again)");
                MethodInfo fire = typeof(FirefighterSituation.StartBusinessOrChargeFine).GetMethod("IsAdultSimFromServiceRequestingLot", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (fire == null) throw new McpException("svcadultpet_force: IsAdultSimFromServiceRequestingLot not found");
                sSafFireAsked = sSafPet.LotCurrent != null && sSafPet.LotCurrent == sSafPet.LotHome;
                sSafBase = (int[])SafCounters().Clone();  // deltas of these synchronous calls only
                sSafPolice = PoliceSituation.IsHouseholdAdultSim(sSafPet);
                sSafFire = sSafFireAsked && (bool)fire.Invoke(null, new object[] { sSafPet });
                sSafAfter = (int[])SafCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["police_accepts"] = sSafPolice; t["firefighter_asked"] = sSafFireAsked; t["firefighter_accepts"] = sSafFire;
                return t;
            }
            if (op != "read") throw new McpException("svcadultpet_force: op setup|trigger|read|undo");
            if (sSafAfter == null) throw new McpException("svcadultpet_force: run op trigger before read");
            int would = sSafAfter[kSafWould] - sSafBase[kSafWould], fix = sSafAfter[kSafFixed] - sSafBase[kSafFixed], err = sSafAfter[kSafErr] - sSafBase[kSafErr];
            bool? on = ModOn("svcadultpet");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sSafPolice ? "BROKEN" : fix > 0 && would == 0 && !sSafPolice && !sSafFire ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "svcadultpet force (switch " + (on == true ? "on" : "off") + "): " + sSafPet.FullName + " (" + sSafPet.SimDescription.Species + ", "
                + sSafPet.SimDescription.Age + ") as the household adult: police predicate " + (sSafPolice ? "accepts" : "refuses") + ", firefighter predicate "
                + (!sSafFireAsked ? "not asked (animal not on its home lot)" : sSafFire ? "accepts" : "refuses") + "; animal accepted " + would + ", refused " + fix
                + ", errors " + err + "; verdict: " + verdict;
            res["would_28608"] = would; res["fixed_28609"] = fix; res["errors_28610"] = err;
            return res;
        }

        static void SafUndo()
        {
            if (sSafMade != null)
            {
                try { if (sSafMade.Household != null) sSafMade.Household.Remove(sSafMade); sSafMade.Dispose(true, false, true); } catch (Exception) { }
                sSafMade = null;
                sSafPet = null;
            }
        }
    }
}
