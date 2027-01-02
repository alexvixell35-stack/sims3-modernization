using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // A week with a dog, a cat and a horse (docs/11000). Nine switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   petwayout        [97000-97002] a pet that has to go out takes the nearest outside door that works, not only the front door
    //   petpeeoutside    [97003-97005] a pet told to pee while it is outside does it there, it does not roll for "inside"
    //   sniffclock       [97006-97008] the time for sniffing runs from the start of a dog's hunt, not from the click
    //   tricktraits      [97009-97011] Dog Person and Shy Pet speed up the skill of the dog, not of the human
    //   ledhorsestays    [97012-97014] a hungry horse does not tear loose while it is led to the post or where the player wants
    //   puppybowlsound   [97015-97017] a puppy's second bite sounds like the food in the bowl
    //   grazefull        [97018-97020] "Graze Here" goes on until the horse is full or something else waits
    //   dogfindpickup    [97021-97023] the Sim picks up what the dog brings after a hunt the player ordered
    //   feedpetaway      [97024-97026] "Feed Rex" is offered only while Rex is on the lot of the bowl, as "Feed..." is
    public static partial class Fixes
    {
        const int kPwkOut = 97000, kPwkPee = 97003, kPwkSniff = 97006, kPwkTrick = 97009, kPwkLed = 97012, kPwkBowl = 97015, kPwkGraze = 97018, kPwkFind = 97021, kPwkAway = 97024;
        const BindingFlags kPwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PwkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PwkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PwkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PwkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Type sPwkTeach = typeof(Sim).GetNestedType("TeachTrick", kPwkAll), sPwkCommand = typeof(Sim).GetNestedType("CommandTrick", kPwkAll),
            sPwkTieLed = typeof(HitchingPost).GetNestedType("TieUpLeading", kPwkAll), sPwkTieA = typeof(HitchingPost).GetNestedType("TieUpHorseA", kPwkAll),
            sPwkFeed = typeof(PetBowl.FeedPet).GetNestedType("FeedOwnerDefinition", kPwkAll), sPwkFeedWet = typeof(PetBowl.FeedPetGourmet).GetNestedType("FeedOwnerGourmetDefinition", kPwkAll);
        static readonly FieldInfo sPwkTill = typeof(Terrain.SniffOut).GetField("TimeToWanderTill", kPwkAll), sPwkLocateMin = typeof(Terrain.LocateCollectable).GetField("kMinimumTimeToWanderForLocate", kPwkAll),
            sPwkGrazeTime = typeof(Sim.HorseGraze).GetField("kGrazeLoopTime", kPwkAll);

        static void ApplyPetWeek()
        {
            if (ShortcutOn("petwayout"))
            {
                Patch(typeof(Sim.DogPee), "Run", Type.EmptyTypes, typeof(PwkDogOutHook), "RunHook", "RunOrig");
                Patch(typeof(Sim.CatPee), "Run", Type.EmptyTypes, typeof(PwkCatOutHook), "RunHook", "RunOrig");
                Patch(typeof(CatHuntingComponent.LocatePrey), "Run", Type.EmptyTypes, typeof(PwkPreyOutHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("petpeeoutside"))
            {
                Patch(typeof(Sim.DogPeeStart), "ShouldPeeOutside", Type.EmptyTypes, typeof(PwkDogRollHook), "RollHook", "RollOrig");
                Patch(typeof(Sim.CatPeeStart), "ShouldPeeOutside", Type.EmptyTypes, typeof(PwkCatRollHook), "RollHook", "RollOrig");
            }
            if (ShortcutOn("sniffclock") && PwkHave("sniffclock", sPwkTill, "Terrain.SniffOut.TimeToWanderTill") && PwkHave("sniffclock", sPwkLocateMin, "Terrain.LocateCollectable.kMinimumTimeToWanderForLocate"))
                Patch(typeof(Terrain.SniffOut), "Run", Type.EmptyTypes, typeof(PwkSniffHook), "RunHook", "RunOrig");
            if (ShortcutOn("tricktraits") && PwkHave("tricktraits", sPwkTeach, "Sim.TeachTrick") && PwkHave("tricktraits", sPwkCommand, "Sim.CommandTrick"))
            {
                Patch(sPwkTeach, "UpdateCommodityGainIfNeeded", Type.EmptyTypes, typeof(PwkTeachHook), "GainHook", "GainOrig");
                Patch(sPwkCommand, "UpdateCommodityGainIfNeeded", Type.EmptyTypes, typeof(PwkCommandHook), "GainHook", "GainOrig");
            }
            if (ShortcutOn("ledhorsestays") && PwkHave("ledhorsestays", sPwkTieLed, "HitchingPost.TieUpLeading") && PwkHave("ledhorsestays", sPwkTieA, "HitchingPost.TieUpHorseA"))
                Patch(typeof(Motive), "PushBreakLeading", new Type[] { typeof(Sim) }, typeof(PwkLedHook), "BreakHook", "BreakOrig");
            if (ShortcutOn("puppybowlsound"))
                Patch(typeof(PetBowl.EatFood), "AnimationToScriptEventDelegate", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(PwkBowlHook), "SoundHook", "SoundOrig");
            if (ShortcutOn("grazefull") && PwkHave("grazefull", sPwkGrazeTime, "Sim.HorseGraze.kGrazeLoopTime"))
                Patch(typeof(MountedInteraction), "AnimateWithRider", new Type[] { typeof(string), typeof(bool) }, typeof(PwkGrazeHook), "AnimHook", "AnimOrig");
            if (ShortcutOn("dogfindpickup"))
                Patch(typeof(Sim.ReactToDogPresentedObject), "Run", Type.EmptyTypes, typeof(PwkFindHook), "RunHook", "RunOrig");
            if (ShortcutOn("feedpetaway") && PwkHave("feedpetaway", sPwkFeed, "PetBowl.FeedPet.FeedOwnerDefinition") && PwkHave("feedpetaway", sPwkFeedWet, "PetBowl.FeedPetGourmet.FeedOwnerGourmetDefinition"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(PetBowl), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(sPwkFeed, "Test", test, typeof(PwkFeedHook), "TestHook", "TestOrig");
                Patch(sPwkFeedWet, "Test", test, typeof(PwkFeedWetHook), "TestHook", "TestOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this door lead to the ground? level: of the door. floor: the way ends on a built floor (EA's test for a puddle).
        internal static bool PwkYard(int level, bool floor) { return level <= 0 || !floor; }
        // Does the pet have to be asked "inside or outside"? A Piggy pet keeps EA's roll: it may pee where it likes.
        internal static bool PwkStaysOut(bool outside, bool piggy) { return outside && !piggy; }

        // Is so little of the sniffing time left at the start that it cannot be the time EA drew? left and least in minutes.
        internal static bool PwkSpent(float left, float least) { return left < least; }

        // The factor for the dog's trick skill: a Dog Person at the other end, and the Shy pet's favourite Sim.
        internal static float PwkGain(bool dogPerson, bool shyFavourite, float person, float shy) { return (dogPerson ? person : 1f) * (shyFavourite ? shy : 1f); }

        // Does the horse wait with tearing loose? tying: the leader ties it up or is on the way; walk: he walks by order of the player.
        internal static bool PwkLedStays(bool tying, bool walk, bool order) { return tying || walk && order; }

        // Did the player send the horse to graze? "Graze Here", or a click on its Hungry moodlet: EA marks what that click finds as free will,
        // but gives it the rank of an order. What a horse does by itself has a lower rank.
        internal static bool PwkOrdered(bool autonomous, InteractionPriorityLevel level) { return !autonomous || level >= InteractionPriorityLevel.UserDirected; }

        // Another round of grazing? alone: nothing waits in the queue of the horse or its rider.
        internal static bool PwkGrazeOn(bool order, bool full, bool alone, bool stop) { return order && !full && alone && !stop; }

        // Is "Feed Rex" on the menu? here: Rex is on the lot of the bowl. queued: this order is in the Sim's queue already.
        internal static bool PwkFeedOffered(bool may, bool here, bool queued) { return may && (here || queued); }

        // ---- petwayout ---------------------------------------------------------------------------------------------------

        const int kPwkDoors = 3;  // outside doors that are tried, nearest first; then EA's own way (front door, mailbox)

        // The outside doors of the lot by EA's own test (Lot.FindOutsideDoor), nearest first.
        static List<Door> PwkOutsideDoors(Lot lot, Vector3 from)
        {
            List<Door> doors = new List<Door>();
            List<float> far = new List<float>();
            foreach (Door d in lot.GetObjects<Door>())
            {
                if (d.GetAdjoiningRoom(0, eRoomDefinition.LightBlocking) == 36863) continue;  // EA's "no such room"
                float q = (d.Position - from).LengthSqr();
                int i = far.Count;
                while (i > 0 && far[i - 1] > q) i--;
                far.Insert(i, q);
                doors.Insert(i, d);
            }
            return doors;
        }

        // Before EA's method: walks the pet out by the nearest outside door that has a way. EA's method then finds it outside and
        // plans nothing. True: go on with EA's method (also when no door worked, then it does what it always did). False: the
        // action was cancelled on the way.
        static bool PwkWayOut(Sim a)
        {
            try
            {
                Lot lot = a == null ? null : a.LotCurrent;
                if (lot == null || lot.IsWorldLot || a.IsOutside) return true;
                List<Door> doors = PwkOutsideDoors(lot, a.Position);
                Door front = lot.FindFrontDoor();
                if (doors.Count == 0 || doors[0] == front || !PwkTry("petwayout", kPwkOut)) return true;
                for (int i = 0; i < doors.Count && i < kPwkDoors; i++)
                {
                    if (doors[i] == front) return true;  // EA's own way comes now
                    Door used = null;
                    Route r = null;
                    if (!lot.RouteToDoor(doors[i], a, Sim.MinDistanceFromDoorWhenGoingIntoYard, Sim.MaxDistanceFromDoorWhenGoingIntoYard, ref used, true, ref r, false, true, null, float.MaxValue)) continue;
                    // a balcony: EA counts it as outside, but the pet would stay up there and leave a puddle on its floor
                    if (!PwkYard(doors[i].Level, World.GetTerrainType(r.GetDestPoint()) == TerrainType.LotFloor)) continue;
                    bool there = a.DoRoute(r);
                    if (there) { PwkDone(true, kPwkOut); return true; }
                    if (a.HasExitReason(ExitReason.CancelExternal)) return false;
                    a.RemoveExitReason(ExitReason.RouteFailed);  // blocked on the way: EA's own way is still to come
                    return true;
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkOut + 2]++; return true; }
        }

        public class PwkDogOutHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                if (i.InteractionDefinition != Sim.DogPee.PeeIndoorSingleton && !PwkWayOut(i.InstanceActor)) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class PwkCatOutHook
        {
            public bool RunHook()
            {
                Sim.CatPee i = (Sim.CatPee)(object)this;
                if (i.InteractionDefinition != Sim.CatPee.PeeIndoorSingleton && !i.FromLitterBox && !PwkWayOut(i.Actor)) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        public class PwkPreyOutHook
        {
            public bool RunHook()
            {
                CatHuntingComponent.LocatePrey i = (CatHuntingComponent.LocatePrey)(object)this;
                // EA walks to a clicked place outside; only without one it wants to be "just outside"
                bool place = i.Hit.mType != GameObjectHitType.None && i.Hit.mType != GameObjectHitType.Object && World.IsPositionOutside(i.Hit.mPoint);
                if (!place && !PwkWayOut(i.Actor)) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- petpeeoutside -----------------------------------------------------------------------------------------------

        static bool PwkRoll(Sim a, bool outside)
        {
            if (outside || a == null || !PwkStaysOut(a.IsOutside, a.HasTrait(TraitNames.PiggyPet)) || !PwkTry("petpeeoutside", kPwkPee)) return outside;
            PatchCounters()[kPwkPee + 1]++;
            return true;  // "inside" would be refused by EA's own test: the pet is outside
        }

        public class PwkDogRollHook
        {
            public bool RollHook() { return PwkRoll(((InteractionInstance)(object)this).InstanceActor, RollOrig()); }
            public bool RollOrig() { return true; }
        }

        public class PwkCatRollHook
        {
            public bool RollHook() { return PwkRoll(((InteractionInstance)(object)this).InstanceActor, RollOrig()); }
            public bool RollOrig() { return true; }
        }

        // ---- sniffclock --------------------------------------------------------------------------------------------------

        static float PwkSniffLeast(InteractionInstance i)
        {
            if (i is Terrain.LocateCollectable) return (float)sPwkLocateMin.GetValue(null);
            FieldInfo f = i.InteractionDefinition.GetType().GetField("MinTimeToWander");
            return f == null ? 0f : (float)f.GetValue(i.InteractionDefinition);
        }

        static float PwkSniffLeft(object i) { return SimClock.ElapsedTime(TimeUnit.Minutes, SimClock.CurrentTime(), (DateAndTime)sPwkTill.GetValue(i)); }

        static void PwkSniffStart(InteractionInstance i)
        {
            try
            {
                if ((DateAndTime)sPwkTill.GetValue(i) == DateAndTime.Invalid) return;  // EA's method gives up on it
                float least = PwkSniffLeast(i);
                if (!PwkSpent(PwkSniffLeft(i), least) || !PwkTry("sniffclock", kPwkSniff)) return;
                // EA's own set-up once more: the same place, distance and kind of find, and a time drawn from now on
                i.GetType().GetMethod("SetupInteractionVars", kPwkAll).Invoke(i, null);
                PwkDone(!PwkSpent(PwkSniffLeft(i), least - 1f), kPwkSniff);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkSniff + 2]++; }
        }

        public class PwkSniffHook
        {
            public bool RunHook()
            {
                PwkSniffStart((InteractionInstance)(object)this);
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- tricktraits -------------------------------------------------------------------------------------------------

        static void PwkTrickGain(InteractionInstance i)
        {
            try
            {
                Sim human = i.InstanceActor, dog = i.Target as Sim;
                InteractionInstance dogs = i.LinkedInteractionInstance;
                if (human == null || dog == null || dogs == null || dogs.InstanceActor != dog) return;
                float gain = PwkGain(human.HasTrait(TraitNames.DogPerson), dog.HasTrait(TraitNames.ShyPet) && Relationship.GetBFFOrSimWithHighestLikingForPet(dog) == human, TraitTuning.kPreferredPetSkillGainBoost, TraitTuning.ShyPetSkillGainMod);
                if (gain == 1f || !PwkTry("tricktraits", kPwkTrick)) return;
                dogs.ModifyCommodityUpdate(CommodityKind.SkillTrick, gain);  // as EA does it for hunting lessons (Sim.TrainToHunt)
                PwkDone(dogs.GetCommodityUpdate(CommodityKind.SkillTrick) != 0f, kPwkTrick);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkTrick + 2]++; }
        }

        public class PwkTeachHook
        {
            public void GainHook()
            {
                GainOrig();
                PwkTrickGain((InteractionInstance)(object)this);
            }
            public void GainOrig() { }
        }

        public class PwkCommandHook
        {
            public void GainHook()
            {
                GainOrig();
                PwkTrickGain((InteractionInstance)(object)this);
            }
            public void GainOrig() { }
        }

        // ---- ledhorsestays -----------------------------------------------------------------------------------------------

        static bool PwkLedWaits(Sim horse)
        {
            HorseBeingLedPosture led = horse == null ? null : horse.Posture as HorseBeingLedPosture;
            Sim leader = led == null ? null : led.Container as Sim;
            if (leader == null || leader.InteractionQueue == null) return false;
            InteractionInstance head = leader.InteractionQueue.GetHeadInteraction();
            if (head == null || head is IPutLedHorseInBoxStallInteraction) return false;  // EA's own exception
            bool tying = false;
            foreach (InteractionInstance i in leader.InteractionQueue.InteractionList)
                if (i != null && (i.GetType() == sPwkTieLed || i.GetType() == sPwkTieA && i.Target == horse)) tying = true;
            return PwkLedStays(tying, head is Terrain.GoHere, !head.Autonomous);
        }

        public class PwkLedHook
        {
            public void BreakHook(Sim sim)
            {
                bool waits = false;
                try
                {
                    waits = PwkLedWaits(sim) && PwkTry("ledhorsestays", kPwkLed);
                    if (waits) PatchCounters()[kPwkLed + 1]++;  // asked again at the next change of the need
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPwkLed + 2]++; }
                if (!waits) BreakOrig(sim);
            }
            public void BreakOrig(Sim sim) { }
        }

        // ---- puppybowlsound ----------------------------------------------------------------------------------------------

        public class PwkBowlHook
        {
            public void SoundHook(StateMachineClient sender, IEvent evt)
            {
                PetBowl bowl = ((InteractionInstance)(object)this).Target as PetBowl;
                if (evt.EventId != 1011u || bowl == null || !PwkTry("puppybowlsound", kPwkBowl)) { SoundOrig(sender, evt); return; }
                PatchCounters()[kPwkBowl + 1]++;
                Audio.StartObjectSound(bowl.ObjectId, bowl.FilledWithGourmetFood ? "petbowl_wet_norm_lpb_puppy" : "petbowl_dry_norm_lpb_puppy", false);
            }
            public void SoundOrig(StateMachineClient sender, IEvent evt) { }
        }

        // ---- grazefull ---------------------------------------------------------------------------------------------------

        static bool PwkAlone(Sim s, InteractionInstance now)
        {
            if (s == null || s.InteractionQueue == null) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != now && i != now.LinkedInteractionInstance) return false;
            return true;
        }

        static bool PwkGrazeMore(Sim.HorseGraze g)
        {
            Sim h = g.Actor;
            return h != null && h.Motives != null && PwkGrazeOn(PwkOrdered(g.Autonomous, g.GetPriority().Level) && h.IsHorse && (h.IsSelectable || h == sPwkTest), h.Motives.IsMax(CommodityKind.Hunger), PwkAlone(h, g) && PwkAlone(g.GetSyncTarget(), g), h.HasExitReason(ExitReason.Default));
        }

        // Right before EA's end of the action: head down, need still being filled. Each round is EA's own 15 minutes.
        static void PwkGrazeRounds(Sim.HorseGraze g)
        {
            try
            {
                if (!PwkGrazeMore(g) || !PwkTry("grazefull", kPwkGraze)) return;
                PatchCounters()[kPwkGraze + 1]++;
                while (PwkGrazeMore(g) && g.DoTimedLoop((float)sPwkGrazeTime.GetValue(null), ExitReason.Default)) { }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkGraze + 2]++; }
        }

        public class PwkGrazeHook
        {
            public void AnimHook(string stateName, bool hasRider)
            {
                Sim.HorseGraze g = (object)this as Sim.HorseGraze;
                if (g != null && stateName == "Exit") PwkGrazeRounds(g);
                AnimOrig(stateName, hasRider);
            }
            public void AnimOrig(string stateName, bool hasRider) { }
        }

        // ---- dogfindpickup -----------------------------------------------------------------------------------------------

        static void PwkPickUp(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                GameObject find = i.Target as GameObject;
                if (i.Autonomous || s == null || !(s.IsSelectable || s == sPwkTest) || find == null || find.HasBeenDestroyed || !find.InWorld || find.InInventory || find.Parent != null || !PwkAlone(s, i)) return;
                InteractionInstance take = PutInInventory.Singleton.CreateInstance(find, s, i.GetPriority(), false, true);
                if (take == null || !take.Test() || !PwkTry("dogfindpickup", kPwkFind)) return;
                PwkDone(s.InteractionQueue.PushAsContinuation(null, take, false, false), kPwkFind);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkFind + 2]++; }
        }

        public static Sim sPwkTest;  // forced repro: this NPC counts as a Sim of the player

        public class PwkFindHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                if (r) PwkPickUp((InteractionInstance)(object)this);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- feedpetaway -------------------------------------------------------------------------------------------------

        // def: EA's definition of the order. An order that was given while the pet was at home stays, wherever the pet went since.
        static bool PwkFeedTest(bool may, Sim a, PetBowl bowl, object def)
        {
            try
            {
                Sim pet = may && bowl != null ? bowl.Owner : null;
                if (pet == null || pet.LotCurrent == bowl.LotCurrent) return may;
                bool queued = false;
                if (a != null && a.InteractionQueue != null)
                    foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.Target == bowl && i.InteractionDefinition != null && i.InteractionDefinition.GetType() == def.GetType()) queued = true;
                if (PwkFeedOffered(true, false, queued) || !PwkTry("feedpetaway", kPwkAway)) return may;
                PatchCounters()[kPwkAway + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPwkAway + 2]++; }
            return may;
        }

        public class PwkFeedHook
        {
            public bool TestHook(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return PwkFeedTest(TestOrig(a, target, isAutonomous, ref tip), a, target, this); }
            public bool TestOrig(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class PwkFeedWetHook
        {
            public bool TestHook(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return PwkFeedTest(TestOrig(a, target, isAutonomous, ref tip), a, target, this); }
            public bool TestOrig(Sim a, PetBowl target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }
    }
}
