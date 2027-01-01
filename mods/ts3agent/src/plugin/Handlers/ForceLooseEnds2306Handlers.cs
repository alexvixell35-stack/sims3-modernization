using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros of docs/2306 (ts3fixes LooseEnds2306.cs), each in a throwaway load:
    // boatmood_force: two moodlets with a stopped timer (the call of Vehicle.OnCarEntered), then EA's SittingInBoat.OnExitPosture with a real row boat.
    // mummyclone_force: the copy steps of AlchemyCloneDrone on a mummy, then "is it a tomb mummy" and "go home"; a real tomb mummy's flag as control.
    // dadbirth_force: a man's pregnancy comes to its end, and his actions are reset before the birth.
    // poolhome_force {"op":"empty"|"read"}: the only alien leaves the alien household; then whether that household still works.
    public static partial class Handlers
    {
        const BindingFlags Le6All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceLooseEnds2306()
        {
            Dispatcher.Register("boatmood_force", LooseBoat);
            Dispatcher.Register("mummyclone_force", LooseMummy);
            Dispatcher.Register("dadbirth_force", LooseDad);
            Dispatcher.Register("poolhome_force", LoosePool);
        }

        static object Le6Result(string line, bool broken, bool good)
        {
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = line;
            r["verdict"] = broken ? "verdict: BROKEN" : good ? "verdict: FIXED" : "verdict: UNEXPECTED";
            return r;
        }

        static bool Le6Paused(Sim s, BuffNames b)
        {
            BuffInstance e = s.BuffManager.GetElement(b);
            if (e == null) throw new Exception("the Sim has no moodlet " + b);
            return e.mTimeoutPaused;
        }

        static object LooseBoat(Args a)
        {
            RequireLive();
            Sim who = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.SimDescription.YoungAdultOrAbove && !s.BuffManager.HasElement(BuffNames.Carpooling) && !s.BuffManager.HasElement(BuffNames.FeelingAlive)) { who = s; break; }
            if (who == null) throw new Exception("no household adult without the two moodlets");
            Boat boat = GlobalFunctions.CreateObjectOutOfWorld("BoatRowBoat", ProductVersion.EP10) as Boat;
            if (boat == null) throw new Exception("no row boat");
            try
            {
                who.BuffManager.AddElementPaused(BuffNames.Carpooling, Origin.FromCarpooling);
                who.BuffManager.AddElementPaused(BuffNames.FeelingAlive, Origin.FromNiceRide);
                bool c0 = Le6Paused(who, BuffNames.Carpooling), f0 = Le6Paused(who, BuffNames.FeelingAlive);
                new SittingInBoat(boat, who, Slot.None, "").OnExitPosture();
                bool c1 = Le6Paused(who, BuffNames.Carpooling), f1 = Le6Paused(who, BuffNames.FeelingAlive);
                return Le6Result("boatmood: " + who.FullName + ", timers stopped in the boat " + c0 + "/" + f0 + ", after getting out " + c1 + "/" + f1, c0 && f0 && c1 && f1, c0 && f0 && !c1 && !f1);
            }
            finally
            {
                who.BuffManager.RemoveElement(BuffNames.Carpooling);
                who.BuffManager.RemoveElement(BuffNames.FeelingAlive);
                boat.Destroy();
            }
        }

        static object LooseMummy(Args a)
        {
            RequireLive();
            Sim who = null;
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s.SimDescription.YoungAdultOrAbove && s.IsHuman) { who = s; break; }
            if (who == null) throw new Exception("no household adult");
            SimDescription copy = new SimDescription(who.SimDescription);
            copy.OccultManager.AddOccultType(OccultTypes.Mummy, false, false, false);
            Household.NpcHousehold.Add(copy);
            Sim sim = copy.Instantiate(Vector3.OutOfWorld, copy.DefaultOutfitKey, true, false);
            try
            {
                sim.GreetSimOnLot(who.LotCurrent);
                sim.SetPosition(who.Position);
                sim.AddToWorld();
                bool tomb = copy.IsTombMummy, home = Sim.MakeSimGoHome(sim, false), contact = copy.Contactable;
                copy.Contactable = false;   // as Sarcophagus.TombMummyCreate leaves a real one
                bool real = copy.IsTombMummy, realHome = Sim.MakeSimGoHome(sim, false);
                return Le6Result("mummyclone: the copy of " + who.FullName + " can be called " + contact + ", counts as tomb mummy " + tomb + ", goes home " + home + "; a real tomb mummy counts " + real + ", goes home " + realHome,
                    contact && tomb && !home && real, contact && !tomb && home && real && !realHome);
            }
            finally { sim.Destroy(); copy.Dispose(); }
        }

        static object LooseDad(Args a)
        {
            RequireLive();
            Sim dad = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s.IsMale && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotHome != null && !s.OccultManager.HasAnyOccultType() && (dad == null || s.Household == Household.ActiveHousehold)) dad = s;
            if (dad == null) throw new Exception("no man with a home");
            dad.BuffManager.AddElement(BuffNames.MalePregnancy, Origin.None);
            BuffInstance buff = dad.BuffManager.GetElement(BuffNames.MalePregnancy);
            if (buff == null) throw new Exception("the man did not get the pregnancy");
            try
            {
                buff.mTimeoutCount = 1f;
                buff.OnTimeOutUpdated();
                bool queued = false;
                foreach (InteractionInstance i in dad.InteractionQueue.InteractionList) if (i is AlienUtils.MaleHaveBabyHome) queued = true;
                bool stopped = Le6Paused(dad, BuffNames.MalePregnancy);
                dad.InteractionQueue.OnReset();
                bool still = dad.BuffManager.HasElement(BuffNames.MalePregnancy), runs = still && !Le6Paused(dad, BuffNames.MalePregnancy);
                return Le6Result("dadbirth: " + dad.FullName + " is sent home for the birth " + queued + ", timer stopped " + stopped + "; after the reset still pregnant " + still + ", timer runs " + runs, queued && !still, queued && still && runs);
            }
            finally { dad.BuffManager.RemoveElement(BuffNames.MalePregnancy); }
        }

        static object LoosePool(Args a)
        {
            RequireLive();
            FieldInfo f = typeof(Household).GetField("sAlienHousehold", Le6All);
            Household h = (Household)f.GetValue(null);
            if (a.Str("op") == "read")
            {
                bool inList = Household.sHouseholdList.Contains(h), estate = h.RealEstateManager != null;
                return Le6Result("poolhome: the empty alien household is known to the game " + inList + ", has its property list " + estate, !inList && !estate, inList && estate);
            }
            if (h == null || h.RealEstateManager == null) { f.SetValue(null, null); Household.CreateAlienHousehold(); h = (Household)f.GetValue(null); }
            SimDescription alien = Genetics.MakeAlien(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), 1f, true);
            h.Add(alien);
            int n = 0;
            foreach (SimDescription sd in new List<SimDescription>(h.AllSimDescriptions)) { h.Remove(sd); n++; }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["line"] = "poolhome: " + n + " alien(s) left, " + h.NumMembers + " stay";
            return r;
        }
    }
}
