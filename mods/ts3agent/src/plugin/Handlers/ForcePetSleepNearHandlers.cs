using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // petsleepnear_force (docs/5601 forced repro): {op: "trigger"|"read"}.
    //   trigger: a cat or dog (any household living in the world, active first) whose household has an instantiated Sim with a
    //            bed on the pet's home lot. That Sim's liking with the pet is set to 80 (> kLikingThresholdToConsiderSleepingNearBed),
    //            the favourite spot is cleared, then EA's CheckForChangeOfFavoriteSleepingSpot(obj, Invalid) runs up to 60 times
    //            with obj = an object on a community lot (case 0 refuses it: not on the home lot; case 2 changes nothing), until the
    //            favourite changes: that can only be case 1. Liking and favourite spot are put back afterwards.
    //   read:    "petsleepnear force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //            BROKEN = the community object became the favourite and would went up; FIXED = the bed position, fixed up.
    public static partial class Handlers
    {
        static void RegisterForcePetSleepNear() { Dispatcher.Register("petsleepnear_force", ForcePetSleepNear); }

        static int[] sPsnfBase, sPsnfAfter;
        static string sPsnfFacts, sPsnfResult, sPsnfName;

        static string PsnfWhy(Household h)
        {
            if (h == null || h.LotHome == null) return "no played household with a home";
            string w = h.Name + ": beds " + h.LotHome.GetObjects<IBed>().Length + ", Sims " + h.Sims.Count;
            foreach (SimDescription d in h.SimDescriptions) if (d != null && !d.IsHuman) w += ", " + d.FullName + " " + d.Species + (d.PetManager == null ? " without a pet manager" : "");
            return w;
        }

        static object ForcePetSleepNear(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 47212) throw new McpException("ts3fixes counters missing or too short (need slot 47212)");
            if (op == "trigger")
            {
                SimDescription pet = null, made0 = null; Sim owner = null, lent = null;
                IGameObject lentWas = null;
                List<Household> hhs = new List<Household>();
                if (Household.ActiveHousehold != null) hhs.Add(Household.ActiveHousehold);
                foreach (Household h in Household.GetHouseholdsLivingInWorld()) if (h != null && !hhs.Contains(h)) hhs.Add(h);
                foreach (Household h in hhs)
                {
                    if (h.LotHome == null) continue;
                    Sim bedSim = null;
                    foreach (Sim s in h.Sims) { IGameObject bed = s == null ? null : s.Bed; if (bed != null && bed.LotCurrent == h.LotHome) { bedSim = s; break; } }
                    if (bedSim == null)  // nobody slept yet: give the first Sim a bed of the house, as EA does when he picks one
                        foreach (IBed b in h.LotHome.GetObjects<IBed>()) { foreach (Sim s in h.Sims) if (s != null && s.IsHuman) { bedSim = s; lent = s; lentWas = s.Bed; s.Bed = b; break; } if (bedSim != null) break; }
                    if (bedSim == null) continue;
                    foreach (SimDescription d in h.SimDescriptions) if (d != null && (d.IsCat || d.IsADogSpecies) && d.PetManager != null) { pet = d; break; }
                    if (pet != null) { owner = bedSim; break; }
                    if (lent != null) { lent.Bed = lentWas; lent = null; }
                }
                Household mine = Household.ActiveHousehold;
                if (pet == null && mine != null && mine.LotHome != null)  // no pet lives with a Sim who has a bed: a dog for this one call
                {
                    IBed[] beds = mine.LotHome.GetObjects<IBed>();
                    foreach (Sim s in mine.Sims) if (s != null && s.IsHuman && beds.Length > 0) { owner = s; if (s.Bed == null || s.Bed.LotCurrent != mine.LotHome) { lent = s; lentWas = s.Bed; s.Bed = beds[0]; } break; }
                    made0 = owner == null ? null : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                    if (made0 != null) { made0.FirstName = "Test"; mine.Add(made0); made0.Instantiate(owner.Position); if (made0.PetManager != null) pet = made0; }
                }
                if (pet == null) throw new McpException("petsleepnear_force: no household with a cat or dog and a Sim with a bed on its home lot; " + PsnfWhy(Household.ActiveHousehold));
                GameObject far = null;
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions)
                {
                    if (l == null || l.IsWorldLot || l.IsResidentialLot) continue;
                    foreach (GameObject o in l.GetObjects<GameObject>()) if (o != null && !o.InInventory && o.LotCurrent == l) { far = o; break; }
                    if (far != null) break;
                }
                if (far == null) throw new McpException("petsleepnear_force: no object on a community lot");
                PetManager pm = pet.PetManager;
                IGameObject oldObj = pm.FavoriteSleepingSpotObject; Vector3 oldPos = pm.FavoriteSleepingSpotPosition;
                Relationship r = Relationship.Get(pet, owner.SimDescription, false);
                bool made = r == null;
                if (made) r = Relationship.Get(pet, owner.SimDescription, true);
                if (r == null) throw new McpException("petsleepnear_force: no relationship could be made");
                float oldLiking = r.LTR.Liking;
                int tries = 0;
                try
                {
                    r.LTR.SetLiking(80f);
                    sPsnfBase = (int[])c.Clone();
                    while (tries < 60)
                    {
                        tries++;
                        pm.ChangeSleepingSpot(null, Vector3.Invalid);
                        pm.CheckForChangeOfFavoriteSleepingSpot(far, Vector3.Invalid);
                        if (pm.FavoriteSleepingSpotObject != null || pm.FavoriteSleepingSpotPosition != Vector3.Invalid) break;
                    }
                    sPsnfAfter = (int[])c.Clone();
                    sPsnfResult = pm.FavoriteSleepingSpotObject == far ? "object" : pm.FavoriteSleepingSpotObject == null && pm.FavoriteSleepingSpotPosition != Vector3.Invalid ? "bed" : "none";
                }
                finally
                {
                    pm.ChangeSleepingSpot(oldObj, oldPos);
                    if (lent != null) lent.Bed = lentWas;
                    if (made) Relationship.RemoveRelationship(r); else r.LTR.SetLiking(oldLiking);
                    sPsnfName = pet.FullName;
                    if (made0 != null)
                    {
                        if (made0.CreatedSim != null) made0.CreatedSim.Destroy();
                        mine.RemoveSimKeepHousehold(made0);
                    }
                }
                sPsnfFacts = sPsnfName + " (" + (pet.IsCat ? "cat" : "dog") + "), " + owner.FullName + "'s bed at home, slept on " + far.GetType().Name
                    + " on " + far.LotCurrent.Name + ": favourite " + sPsnfResult + " after " + tries + " calls";
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "petsleepnear force trigger: " + sPsnfFacts;
                return r0;
            }
            if (op != "read") throw new McpException("petsleepnear_force: op trigger|read");
            if (sPsnfAfter == null) throw new McpException("petsleepnear_force: run op trigger first");
            int would = sPsnfAfter[47211] - sPsnfBase[47211], fix = sPsnfAfter[47210] - sPsnfBase[47210], err = sPsnfAfter[47212] - sPsnfBase[47212];
            bool? on = ModOn("petsleepnear");
            string verdict = err > 0 ? "NOBUG" : sPsnfResult == "object" && would > 0 ? "BROKEN" : on == true && sPsnfResult == "bed" && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "petsleepnear force (switch " + (on == true ? "on" : "off") + "): " + sPsnfFacts
                + "; deltas would 47211=" + would + ", fixed 47210=" + fix + ", errors 47212=" + err + "; verdict: " + verdict;
            res["would"] = would; res["fixed"] = fix; res["errors"] = err; res["verdict"] = verdict;
            sPsnfAfter = null;
            return res;
        }
    }
}
