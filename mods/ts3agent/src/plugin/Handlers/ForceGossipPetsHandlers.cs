using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // gossippets_force (repro gossippets-force, docs/2133): EA's made-up gossip draws its subjects from every Sim object
    // in the world (Gossip.FindRandomSimToTalkAbout over LotManager.Actors), grown animals included.
    //   {op: "setup"}   picks a speaker and a listener (two human Sims of different households, NPCs first) and makes sure
    //                   a grown animal outside both households is in the world: one that is there, else an adult dog
    //                   (EA's GeneticsPet.MakeRandomPet) in a townie household, never the active one ("undo" removes it).
    //   {op: "trigger"} calls EA's FindRandomSimToTalkAbout(speaker, listener, null) `draws` times (default 3000; the
    //                   draw is random) and counts the animals it returns. The counters are taken right before.
    //   {op: "read"}    line "gossippets force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the calls' counter deltas.
    //                   BROKEN = animals returned (would up); FIXED = none returned although animals were drawn (fixed up).
    //   {op: "undo"}    removes a dog setup made.
    public static partial class Handlers
    {
        static void RegisterForceGossipPets() { Dispatcher.Register("gossippets_force", ForceGossipPets); }

        static Sim sGpfA, sGpfB;
        static SimDescription sGpfMade;
        static int sGpfAnimals, sGpfHumans, sGpfNone, sGpfDraws, sGpfEligible;
        static int[] sGpfBase, sGpfAfter;
        const int kGpfWould = 28616, kGpfFixed = 28617, kGpfErr = 28618;

        static int[] GpfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool GpfHuman(Sim s) { return s != null && !s.HasBeenDestroyed && s.InWorld && s.SimDescription != null && s.SimDescription.IsHuman && s.Household != null; }

        // grown animals EA's draw accepts for this pair
        static int GpfEligible()
        {
            int n = 0;
            foreach (Sim s in LotManager.Actors)
                if (s != null && s.SimDescription != null && !s.SimDescription.IsHuman && s.SimDescription.TeenOrAbove
                    && s.Household != sGpfA.Household && s.Household != sGpfB.Household) n++;
            return n;
        }

        static object ForceGossipPets(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sGpfMade != null; GpfUndo(); Dictionary<string, object> u = Util.Obj(); u["dog_removed"] = had; return u; }
            if (op == "setup")
            {
                if (!GpfHuman(sGpfA) || !GpfHuman(sGpfB))
                {
                    sGpfA = sGpfB = null;
                    for (int pass = 0; pass < 2 && sGpfB == null; pass++)  // pass 0: NPCs only
                    {
                        sGpfA = null;
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (!GpfHuman(s) || (pass == 0 && (s.IsSelectable || s.Household == Household.ActiveHousehold))) continue;
                            if (sGpfA == null) sGpfA = s;
                            else if (s.Household != sGpfA.Household) { sGpfB = s; break; }
                        }
                    }
                }
                if (sGpfA == null || sGpfB == null) throw new McpException("gossippets_force: no two human Sims of different households in the world");
                sGpfEligible = GpfEligible();
                if (sGpfEligible == 0)
                {
                    if (!GameUtils.IsInstalled(ProductVersion.EP5)) throw new McpException("gossippets_force needs Pets (EP5) for a dog");
                    Household home = null;
                    foreach (Household h in Household.sHouseholdList)
                        if (h != null && !h.IsActive && !h.IsSpecialHousehold && h.LotHome != null && h != sGpfA.Household && h != sGpfB.Household
                            && h.CanAddSpeciesToHousehold(CASAgeGenderFlags.Dog)) { home = h; break; }
                    if (home == null) throw new McpException("gossippets_force: no townie household with room for a dog");
                    SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, RandomUtil.CoinFlip() ? CASAgeGenderFlags.Female : CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (dog == null) throw new McpException("gossippets_force: the game made no dog");
                    GeneticsPet.AssignRandomTraits(dog);
                    home.Add(dog);
                    sGpfMade = dog;
                    if (dog.Instantiate(Service.GetPositionInRandomLot(home.LotHome)) == null) { GpfUndo(); throw new McpException("gossippets_force: the dog did not instantiate"); }
                    sGpfEligible = GpfEligible();
                    if (sGpfEligible == 0) { GpfUndo(); throw new McpException("gossippets_force: the new dog is not among the Sim objects EA's draw reads"); }
                }
                sGpfBase = (int[])GpfCounters().Clone();
                sGpfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["speaker"] = sGpfA.FullName; r["listener"] = sGpfB.FullName; r["grown_animals"] = sGpfEligible; r["actors"] = LotManager.Actors.Count;
                r["dog_made"] = sGpfMade != null;
                return r;
            }
            if (sGpfA == null || sGpfB == null || sGpfBase == null) throw new McpException("gossippets_force: run op setup first");
            if (op == "trigger")
            {
                if (!GpfHuman(sGpfA) || !GpfHuman(sGpfB) || GpfEligible() == 0) throw new McpException("gossippets_force: the setup no longer holds (run op setup again)");
                MethodInfo find = typeof(Gossip).GetMethod("FindRandomSimToTalkAbout", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (find == null) throw new McpException("gossippets_force: Gossip.FindRandomSimToTalkAbout not found");
                sGpfDraws = (int)a.Long("draws", 3000);
                if (sGpfDraws < 1 || sGpfDraws > 20000) throw new McpException("draws must be 1..20000");
                sGpfAnimals = sGpfHumans = sGpfNone = 0;
                object[] args = new object[] { sGpfA, sGpfB, null };
                sGpfBase = (int[])GpfCounters().Clone();  // deltas of these synchronous calls only
                for (int i = 0; i < sGpfDraws; i++)
                {
                    Sim s = find.Invoke(null, args) as Sim;
                    if (s == null) sGpfNone++;
                    else if (s.SimDescription != null && !s.SimDescription.IsHuman) sGpfAnimals++;
                    else sGpfHumans++;
                }
                sGpfAfter = (int[])GpfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["draws"] = sGpfDraws; t["animals"] = sGpfAnimals; t["humans"] = sGpfHumans; t["none"] = sGpfNone;
                return t;
            }
            if (op != "read") throw new McpException("gossippets_force: op setup|trigger|read|undo");
            if (sGpfAfter == null) throw new McpException("gossippets_force: run op trigger before read");
            int would = sGpfAfter[kGpfWould] - sGpfBase[kGpfWould], fix = sGpfAfter[kGpfFixed] - sGpfBase[kGpfFixed], err = sGpfAfter[kGpfErr] - sGpfBase[kGpfErr];
            bool? on = ModOn("gossippets");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && sGpfAnimals > 0 ? "BROKEN" : fix > 0 && would == 0 && sGpfAnimals == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "gossippets force (switch " + (on == true ? "on" : "off") + "): " + sGpfDraws + " made-up gossip subject draws for " + sGpfA.FullName
                + " and " + sGpfB.FullName + " with " + sGpfEligible + " grown animals in the world: animals returned " + sGpfAnimals + ", humans " + sGpfHumans
                + ", nobody " + sGpfNone + "; animal picks kept " + would + ", replaced " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_28616"] = would; res["fixed_28617"] = fix; res["errors_28618"] = err; res["animals_returned"] = sGpfAnimals;
            return res;
        }

        static void GpfUndo()
        {
            if (sGpfMade != null)
            {
                try { if (sGpfMade.Household != null) sGpfMade.Household.Remove(sGpfMade); sGpfMade.Dispose(true, false, true); } catch (Exception) { }
                sGpfMade = null;
            }
        }
    }
}
