using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Two needs of animals that the game prepares and never uses (docs/12774). Both switches ON by default (EA bugs). No tuning file is changed, no new kind of data in a save.
    // [verified, decompiled and read in the shipped tuning]
    //
    //   petlierest  Motives.CreateMotives gives every dog and cat the need LieDown. None of the 4,128 shipped tunings offers it. Here the game's own lie-downs (floor, pet
    //               bed, pet house) offer it, and a rest, nap or sleep fills it. The numbers are the game's: the need loses its 200 points in 8 hours and is wanted below
    //               -60, so 6.4 hours after it was full; its own curve for animals out of view fills it at 8:00, 14:06 and 21:28. So two rests by day beside the night's
    //               sleep, each up to the hour the game keeps a pet down (kTimeToStayInPeSurfacePosture).
    //               A tuning that offers the need already wins: then nothing is added.
    //   wildgraze   The shipped tuning of grazing, drinking and chasing offers RoleWildHorse to a wild horse; no code gives a horse that need. Deer get theirs through their
    //               role. Here the horses of the wild pool have it while they are in the pool. Digging stays as it was: Sim.HorseDig offers the need too, but a horse
    //               chooses HorseDigAutonomy, which does not, and only that one starts HorseDig. The tuning offers the need for garden plants and picked food as well, and
    //               there something of the player is gone afterwards: those two offers are taken out (PrqSpareFood), so that hunger alone decides as before.
    public static partial class Fixes
    {
        const int kPrqRest = 125510;  // wishes to lie down left without an offer (off) / offers made (on) / errors / needs of an old save given a start / offers held back (urgent need, rain, door)
        const int kPrqWild = 125520;  // wild horses without their need (off) / given it (on) / errors / needs taken away again
        const float kPrqFull = 200f, kPrqUrgent = -40f, kPrqRestMinutes = 60f;

        static readonly string[] kPrqFills = {  // these fill the need and do not offer it
            "Sims3.Gameplay.InteractionsShared.SleepAndNapOnObject+Definition|Sims3.Gameplay.Abstracts.GameObject",
            "Sims3.Gameplay.InteractionsShared.SleepAndNapOnObject+NapDefinition|Sims3.Gameplay.Abstracts.GameObject",
            "Sims3.Gameplay.Objects.Beds.PetBed+SleepPet+Definition|Sims3.Gameplay.Objects.Beds.PetBed",
            "Sims3.Gameplay.Objects.Beds.PetBed+SleepPet+SmallBedDefinition|Sims3.Gameplay.Objects.Beds.PetBed",
            "Sims3.Gameplay.Objects.Pets.PetHouse+Sleep+PetHouseSleepDefinition|Sims3.Gameplay.Objects.Pets.PetHouse" };
        const string kPrqFloor = "Sims3.Gameplay.ActorSystems.PetSurfacePosture+LayDownHere+Definition|Sims3.Gameplay.Abstracts.GameObject";
        static readonly string[] kPrqBeds = {
            "Sims3.Gameplay.Objects.Beds.PetBed+LieDownPet+Definition|Sims3.Gameplay.Objects.Beds.PetBed",
            "Sims3.Gameplay.Objects.Beds.PetBed+LieDownPet+DefinitionPetBedSmall|Sims3.Gameplay.Objects.Beds.PetBedSmall",
            "Sims3.Gameplay.Objects.Pets.PetHouse+LieDown+Definition|Sims3.Gameplay.Objects.Pets.PetHouse" };

        static readonly string[] kPrqFood = {  // of the 12 shipped tunings that name RoleWildHorse the only ones a horse chooses that use something up
            "Sims3.Gameplay.Objects.Gardening.HarvestPlant+EatFromHarvestPlantPet+Definition|Sims3.Gameplay.Objects.Gardening.HarvestPlant",
            "Sims3.Gameplay.Objects.FoodObjects.EatHarvestablePet+Definition|Sims3.Gameplay.Objects.FoodObjects.Ingredient" };

        static readonly List<InteractionTuning> sPrqOffers = new List<InteractionTuning>();  // ours, in the map of needs
        static readonly List<CommodityChange> sPrqOwn = new List<CommodityChange>();
        static ScoringFunctionDelegate sPrqFloorEa;
        static string sPrqSaid = "not read yet";
        static int sPrqFillCount;

        static void ApplyPetRest()
        {
            Patch(typeof(Motives), "CreateMotives", new Type[] { typeof(Sim), typeof(InteractionScorer) }, typeof(PrqMotivesHook), "CreateHook", "CreateOrig");
            Patch(typeof(PetPool), "AddPet", new Type[] { typeof(SimDescription) }, typeof(PrqJoinHook), "AddHook", "AddOrig");
            Patch(typeof(WildHorsePool), "RemovePet", new Type[] { typeof(SimDescription) }, typeof(PrqPoolHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(PetBed.LieDownPet), "Run", Type.EmptyTypes, typeof(PrqBedHook), "RunHook", "RunOrig");
            Type house = typeof(PetHouse).GetNestedType("LieDown", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (house == null) AppliedLog().Add("petlierest: not found: PetHouse.LieDown");
            else Patch(house, "Run", Type.EmptyTypes, typeof(PrqHouseHook), "RunHook", "RunOrig");
            PrqOffer();  // before the objects of the world are made, as the offers are listed per need when an object comes in
            PrqSpareFood();
            World.OnWorldLoadStartedEventHandler -= PrqLoadStarted;
            World.OnWorldLoadStartedEventHandler += PrqLoadStarted;
            World.OnWorldLoadFinishedEventHandler -= PrqLoadFinished;
            World.OnWorldLoadFinishedEventHandler += PrqLoadFinished;
        }

        static void PrqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void PrqLoadStarted(object sender, EventArgs e) { PrqOffer(); PrqSpareFood(); }

        static void PrqLoadFinished(object sender, EventArgs e)
        {
            try { Simulator.AddObject(new LoopTask(delegate { PrqAtLoad(); })); }
            catch (Exception x) { PrqError("petlierest", kPrqRest, x); }
        }

        static void PrqAtLoad()
        {
            PrqOffer();
            PrqSpareFood();
            PrqList();
            PrqStartAll();
            PrqWildAll();
        }

        // ---- petlierest: the offers --------------------------------------------------------------------------------------

        static InteractionTuning PrqTuning(string both)
        {
            int cut = both.IndexOf('|');
            InteractionTuning t = AutonomyTuning.GetTuning(both.Substring(0, cut), both.Substring(cut + 1));
            return t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null ? null : t;
        }

        static CommodityChange PrqChange(InteractionTuning t)
        {
            foreach (CommodityChange c in t.mTradeoff.mOutputs) if (c.Commodity == CommodityKind.LieDown) return c;
            return null;
        }

        static bool PrqOurs(CommodityChange c)
        {
            foreach (CommodityChange o in sPrqOwn) if (object.ReferenceEquals(o, c)) return true;
            return false;
        }

        static void PrqAdd(InteractionTuning t, float offered)
        {
            CommodityChange c = new CommodityChange(CommodityKind.LieDown, offered, true, kPrqFull, OutputUpdateType.ImmediateDelta, false, true, UpdateAboveAndBelowZeroType.Either);
            sPrqOwn.Add(c);
            t.mTradeoff.mOutputs.Add(c);
        }

        // All or nothing: when any of these tunings names the need already, somebody else has set it up.
        static void PrqOffer()
        {
            try
            {
                InteractionTuning floor = PrqTuning(kPrqFloor);
                if (floor == null) { sPrqSaid = "tunings not loaded yet"; return; }
                CommodityChange had = PrqChange(floor);
                if (had != null && PrqOurs(had)) return;
                List<InteractionTuning> beds = new List<InteractionTuning>(), fills = new List<InteractionTuning>();
                bool taken = had != null;
                foreach (string s in kPrqBeds) { InteractionTuning t = PrqTuning(s); if (t != null) { beds.Add(t); if (PrqChange(t) != null) taken = true; } }
                foreach (string s in kPrqFills) { InteractionTuning t = PrqTuning(s); if (t != null) { fills.Add(t); if (PrqChange(t) != null) taken = true; } }
                sPrqOwn.Clear(); sPrqOffers.Clear(); sPrqFillCount = 0;
                if (taken) { sPrqSaid = "a tuning offers the need already, left alone"; AppliedLog().Add("petlierest: " + sPrqSaid); return; }

                sPrqFloorEa = floor.ScoringFunction;
                floor.ScoringFunction = new ScoringFunctionDelegate(PrqFloorScore);
                PrqAdd(floor, kPrqFull);
                sPrqOffers.Add(floor);
                foreach (InteractionTuning t in beds)
                {
                    if (t.ScoringFunction != null) continue;  // the shipped ones have none; with another mod's we could not hold the offer back
                    t.ScoringFunction = new ScoringFunctionDelegate(PrqBedScore);
                    t.ScoringFunctionOnlyAppliesToSpecificCommodity = CommodityKind.LieDown;  // the game's own way to weigh one need only
                    PrqAdd(t, kPrqFull);
                    sPrqOffers.Add(t);
                }
                foreach (InteractionTuning t in fills) { PrqAdd(t, 0f); sPrqFillCount++; }
                sPrqSaid = "offered by " + sPrqOffers.Count + ", filled by " + (sPrqOffers.Count + sPrqFillCount);
            }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); }
        }

        // Objects that came in before the offers were there are listed once more. Normally none.
        static void PrqList()
        {
            try
            {
                if (sPrqOffers.Count == 0) return;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.IsPet) PrqListOne(s, s.SimCommodityInteractionMap);
                foreach (PetBed b in Sims3.Gameplay.Queries.GetObjects<PetBed>()) if (!b.InInventory && b.LotCurrent != null) PrqListOne(b, b.LotCurrent.Map);
                foreach (PetHouse h in Sims3.Gameplay.Queries.GetObjects<PetHouse>()) if (!h.InInventory && h.LotCurrent != null) PrqListOne(h, h.LotCurrent.Map);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); }
        }

        static void PrqListOne(GameObject o, CommodityInteractionMap map)
        {
            if (map == null) return;
            foreach (InteractionObjectPair iop in new List<InteractionObjectPair>(o.Interactions))
            {
                if (iop.Tuning == null || !sPrqOffers.Contains(iop.Tuning)) continue;
                List<InteractionObjectPair> l = map.InteractionsForCommodity(CommodityKind.LieDown);
                if (l != null && l.Contains(iop)) continue;
                map.RemoveInteractionForObject(iop);
                map.AddInteractionsForObject(iop);
            }
        }

        // ---- petlierest: who may rest now --------------------------------------------------------------------------------

        // Out of doors and nothing overhead: the same two conditions about the place as in the game's rule for Sims (SeasonsManager.SimShouldRunDueToWeather). The rest differs by
        // our own choice: all snow and bewitching rain count too, and nobody is exempt (there: ghosts, sheltering postures, places taken for indoors). Only the second half, as this was first
        // built, looks for a floor or roof piece over that one tile, so a tile without one in a room that is indoors counted as rain and kept a pet from resting there.
        static bool PrqWet(Sim s)
        {
            if (!SeasonsManager.Enabled) return false;
            Weather w = SeasonsManager.CurrentWeather;
            return (w == Weather.Rain || w == Weather.Hail || w == Weather.Snow || w == Weather.BewitchingRain) && s.IsOutside && !SeasonsManager.IsShelteredFromPrecipitation(s);
        }

        // Rest is for an animal at ease. With a door near, petrelax (on by default) lets the pet walk off first; without petrelax it waits until it stands elsewhere.
        static bool PrqMay(Sim s, bool here)
        {
            Motives m = s.Motives;
            if (m.InMotiveDistress || m.GetValue(CommodityKind.Hunger) < kPrqUrgent || m.GetValue(CommodityKind.Bladder) < kPrqUrgent) return false;
            if (!here) return true;
            return !PrqWet(s) && (ShortcutOn("petrelax") || !ShlNearPortal(s.LotCurrent, s.Position));
        }

        // The share of the need in the score of this order; > 0 only when the need is low.
        static float PrqWish(Sim s, CommodityChange c) { return c == null || !s.Motives.HasMotive(CommodityKind.LieDown) ? 0f : s.Autonomy.InteractionScorer.ScoreCommodityChange(c); }

        static bool PrqWeigh(Sim s, bool here)
        {
            int[] c = PatchCounters();
            if (!ShortcutOn("petlierest")) { c[kPrqRest]++; return false; }
            if (!PrqMay(s, here)) { c[kPrqRest + 4]++; return false; }
            c[kPrqRest + 1]++;
            return true;
        }

        // In place of LayDownHere.LayDownScoringFunction, which it asks. That number weighs the whole order, so a held back need is taken out by its share: what a lazy
        // pet or a raccoon wants stays as it was.
        public static float PrqFloorScore(Sim actor, InteractionObjectPair iop)
        {
            float ea = sPrqFloorEa == null ? 1f : sPrqFloorEa(actor, iop);
            try
            {
                float lie = PrqWish(actor, PrqChange(iop.Tuning));
                if (lie <= 0f) return ea;
                if (PrqWeigh(actor, true)) return ea;
                float rest = 0f;
                foreach (CommodityChange c in iop.Tuning.mTradeoff.mOutputs)
                {
                    if (c.Commodity == CommodityKind.LieDown) continue;
                    float v = actor.Autonomy.InteractionScorer.ScoreCommodityChange(c);
                    if (v > 0f) rest += v;
                }
                return ea * rest / (rest + lie);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); return ea; }
        }

        // Only weighs the need LieDown (ScoringFunctionOnlyAppliesToSpecificCommodity).
        public static float PrqBedScore(Sim actor, InteractionObjectPair iop)
        {
            try { return PrqWish(actor, PrqChange(iop.Tuning)) <= 0f ? 0f : PrqWeigh(actor, false) ? 1f : 0f; }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); return 0f; }
        }

        // ---- petlierest: an old save ---------------------------------------------------------------------------------------

        // The need has sunk to its very bottom because nothing filled it. That is the mark itself: a pet that can rest wants to at -60 and is not seen there again.
        static bool PrqStart(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null || !s.Motives.HasMotive(CommodityKind.LieDown) || s.Motives.GetValue(CommodityKind.LieDown) > -99f) return false;
            s.Motives.SetValue(CommodityKind.LieDown, RandomUtil.GetFloat(-50f, 100f));
            PatchCounters()[kPrqRest + 3]++;
            return true;
        }

        static void PrqStartAll()
        {
            try
            {
                if (!ShortcutOn("petlierest") || sPrqOffers.Count == 0) return;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) PrqStart(s);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); }
        }

        // ---- petlierest: how long in a bed or house ------------------------------------------------------------------------

        // On the floor the game keeps a pet down for an hour. These two orders have no end of their own.
        static void PrqBedTime(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (!i.Autonomous || s == null || sPrqOffers.Count == 0 || !ShortcutOn("petlierest") || s.HasTrait(TraitNames.LazyPet)) return;
                PrqTimed(i, s.AddAlarm(kPrqRestMinutes, TimeUnit.Minutes, delegate { PrqBedEnd(s, i); }, "petlierest", AlarmType.NeverPersisted));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); }
        }

        static void PrqBedEnd(Sim s, InteractionInstance i)
        {
            if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && object.ReferenceEquals(s.CurrentInteraction, i)) { PrqRang(i); s.AddExitReason(ExitReason.Finished); }
        }

        // No locals in these two: the game's own method waits. PrqOver only takes notes for the check.
        public class PrqBedHook
        {
            public bool RunHook() { PrqBedTime((InteractionInstance)(object)this); if (!RunOrig()) { PrqOver((InteractionInstance)(object)this, false); return false; } PrqOver((InteractionInstance)(object)this, true); return true; }
            public bool RunOrig() { return false; }  // receives PetBed.LieDownPet.Run
        }

        public class PrqHouseHook
        {
            public bool RunHook() { PrqBedTime((InteractionInstance)(object)this); if (!RunOrig()) { PrqOver((InteractionInstance)(object)this, false); return false; } PrqOver((InteractionInstance)(object)this, true); return true; }
            public bool RunOrig() { return false; }  // receives PetHouse.LieDown.Run
        }

        // ---- wildgraze -------------------------------------------------------------------------------------------------------

        // Takes the need of wild horses out of the offers of garden plants and picked food. Nobody has that need without this fix, so nothing changes for anyone else, also
        // with the switch off. Objects that came in before are taken off the lists of the need too, otherwise they would stay there after they are gone. Normally none.
        static void PrqSpareFood()
        {
            try
            {
                foreach (string s in kPrqFood)
                {
                    InteractionTuning t = PrqTuning(s);
                    if (t == null) continue;
                    List<CommodityChange> offers = t.mTradeoff.mOutputs;
                    int had = offers.Count;
                    for (int i = had - 1; i >= 0; i--) if (offers[i].Commodity == CommodityKind.RoleWildHorse) offers.RemoveAt(i);
                    if (offers.Count == had) continue;
                    for (int m = CommodityInteractionMap.sAllMaps.Count - 1; m >= 0; m--)
                    {
                        List<InteractionObjectPair> l = CommodityInteractionMap.sAllMaps[m].InteractionsForCommodity(CommodityKind.RoleWildHorse);
                        if (l == null) continue;
                        for (int i = l.Count - 1; i >= 0; i--) if (object.ReferenceEquals(l[i].Tuning, t)) l.RemoveAt(i);
                    }
                }
            }
            catch (Exception e) { PrqError("wildgraze", kPrqWild, e); }
        }

        // After every set-up of a horse's needs, when it joins or leaves the pool, and once per load. Foals too: the tuning itself keeps grazing for grown horses.
        static void PrqWild(Sim s)
        {
            try
            {
                if (s == null || s.SimDescription == null || !s.SimDescription.IsHorse || s.Motives == null) return;
                bool has = s.Motives.HasMotive(CommodityKind.RoleWildHorse);
                if (!WildHorses.IsWildHorse(s.SimDescription)) { if (has) PrqWildOff(s); return; }
                if (has) return;
                if (!ShortcutOn("wildgraze")) { PatchCounters()[kPrqWild]++; return; }
                s.Motives.CreateMotive(CommodityKind.RoleWildHorse);
                if (s.Motives.HasMotive(CommodityKind.RoleWildHorse)) PatchCounters()[kPrqWild + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("wildgraze", kPrqWild, e); }
        }

        // Also with the switch off: what this fix gave never stays with a horse that has a home.
        static void PrqWildOff(Sim s)
        {
            s.Motives.RemoveMotive(CommodityKind.RoleWildHorse);
            PatchCounters()[kPrqWild + 3]++;
        }

        static void PrqWildMoved(SimDescription d)
        {
            try { if (d != null && d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) PrqWild(d.CreatedSim); }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("wildgraze", kPrqWild, e); }
        }

        static void PrqWildAll()
        {
            try { foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) PrqWild(s); }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("wildgraze", kPrqWild, e); }
        }

        public class PrqMotivesHook
        {
            public void CreateHook(Sim sim, InteractionScorer scorer) { CreateOrig(sim, scorer); PrqWild(sim); }
            public void CreateOrig(Sim sim, InteractionScorer scorer) { }  // receives what was in Motives.CreateMotives (the hook of EaFixes.cs or the game's)
        }

        // A horse that is in the world already when it joins, as a ghost brought back to life for whom the family has no room (Urnstone).
        public class PrqJoinHook
        {
            public bool AddHook(SimDescription pet)
            {
                bool r = AddOrig(pet);
                if (r) PrqWildMoved(pet);
                return r;
            }
            public bool AddOrig(SimDescription pet) { return false; }  // receives PetPool.AddPet
        }

        public class PrqPoolHook
        {
            public bool RemoveHook(SimDescription pet)
            {
                bool r = RemoveOrig(pet);
                PrqWildMoved(pet);
                return r;
            }
            public bool RemoveOrig(SimDescription pet) { return false; }  // receives WildHorsePool.RemovePet
        }
    }
}
