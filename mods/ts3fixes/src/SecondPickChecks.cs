using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness checks of SecondPick.cs (docs/12680). "make" makes Sims, animals and things of our own, "force" comes some seconds later (EA's searches do not find
    // them before), "clean" takes everything away. Test game only, never saved.
    //   askawake        EA's menu test of the horse and EA's choice of the one to ask. Forced: the mark "asleep", for this step.
    //   freestation     EA's order on the stylist with the near station taken; then the order with it free, taken before the walk ends. look: where the customer went.
    //   freepethouse    EA's step after two pets agreed, with the near house free, taken, and both taken. Forced: who is in the houses, for this step.
    //   coolnesspets    EA's menu test and list. Forced: who is whose friend.
    //   cakelittleones  on an empty lot: EA's call of the guests, then one step of EA's wait, with a toddler there, and (look) with a grown guest too.
    //   caughtworker    one step of EA's visit with the caught roll at 100 %, the partner at work, then a partner on a visit. Forced: what the two are doing.
    public static partial class Fixes
    {
        delegate bool SckVoidBool();
        delegate bool SckHorseTest(Sim a, Sim horse, bool autonomous, ref GreyedOutTooltipCallback tip);
        delegate Sim SckWhom(Sim rider, Sim horse);
        delegate bool SckAny(Sim actor, Sim target);
        delegate List<SimDescription> SckList(Sim actor, Sim target);
        delegate bool SckCall(Sim cutter);
        static readonly List<Sim> sSckSims = new List<Sim>();
        static readonly List<GameObject> sSckThings = new List<GameObject>();
        static Household sSckHome;
        static StylingStation sSckNear, sSckFar;
        static bool sSckFarSeen, sSckReady;
        static string sSckLine = "";
        static Lot sSckLot;

        static Sim SckAdd(SimDescription d, Vector3 near)
        {
            if (d == null) return null;
            if (sSckHome == null) sSckHome = Household.Create(false);
            sSckHome.Add(d);
            Sim s = d.Instantiate(near);
            if (s == null) return null;
            sSckSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // no shy, no never nude, no untrained horse
            SckSpot(s, near);
            return s;
        }

        static Sim SckPerson(CASAgeGenderFlags age, CASAgeGenderFlags gender, Vector3 near)
        {
            return SckAdd(Genetics.MakeSim(age, gender, GameUtils.GetCurrentWorld(), uint.MaxValue), near);
        }

        static Sim SckPet(CASAgeGenderFlags species, CASAgeGenderFlags gender, Vector3 near) { return SckAdd(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, gender, species), near); }

        static void SckSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) return;
            o.SetPosition(pos);
            o.SetForward(fwd);
        }

        // Another one like this bought one (a real one has its slots and looks).
        static T SckLike<T>(T real, Vector3 near) where T : GameObject
        {
            T o = GlobalFunctions.CreateObjectOutOfWorld(real.GetResourceKey()) as T;
            if (o == null) return null;
            sSckThings.Add(o);
            o.SetPosition(near);  // when there is no good place
            SckSpot(o, near);
            o.AddToWorld();
            return o;
        }

        static string SckClean()
        {
            int bad = 0;
            foreach (Sim s in sSckSims)
                try
                {
                    SimDescription d = s.SimDescription;
                    if (d == null) continue;
                    d.Partner = null;
                    if (!s.HasBeenDestroyed) s.Destroy();
                    if (d.Household != null) d.Household.RemoveSimKeepHousehold(d);
                    d.Dispose();
                }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            foreach (GameObject g in sSckThings) try { if (!g.HasBeenDestroyed) g.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sSckSims.Clear();
            sSckThings.Clear();
            sSckOrders.Clear();
            sSckHome = null;
            sSckNear = sSckFar = sSckWatch = null;
            sSckWhy = "";
            sSckFarSeen = sSckReady = false;
            sSckLine = "";
            return "test Sims and things taken away, failed " + bad;
        }

        static T SckNewest<T>(Lot lot) where T : GameObject
        {
            T[] all = lot.GetObjects<T>();
            return all.Length == 0 ? null : all[all.Length - 1];
        }

        static bool SckAllIn(int want)
        {
            if (sSckSims.Count < want) return false;
            foreach (Sim s in sSckSims) if (s.HasBeenDestroyed || s.SimDescription == null || s.LotCurrent == null) return false;
            return true;
        }

        static string SckMade(int want, bool things)
        {
            sSckReady = things && SckAllIn(want);
            return "test Sims " + sSckSims.Count + " of " + want + ", things there " + things + "; ready " + sSckReady + (sSckReady ? "" : "; verdict: SETUP");
        }

        // ---- askawake ------------------------------------------------------------------------------------------------------

        static string SckAskMake(Sim me)
        {
            SckPet(CASAgeGenderFlags.Horse, CASAgeGenderFlags.Female, me.Position);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            return SckMade(3, true);
        }

        static string SckAskOne(Sim rider, Sim horse, Sim near, Sim far, out bool offered, out int who)
        {
            Type ask = typeof(BorrowHorseSituation.AskForPermissionToRideHorse);
            object def = BorrowHorseSituation.AskForPermissionToRideHorse.Singleton;
            GreyedOutTooltipCallback tip = null;
            offered = ((SckHorseTest)Bind(typeof(SckHorseTest), def, def.GetType().GetMethod("Test", kSckAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null)))(rider, horse, false, ref tip);
            Sim s = ((SckWhom)Bind(typeof(SckWhom), null, ask.GetMethod("GetClosestSimInHorseHousehold", kSckAll)))(rider, horse);
            who = s == null ? 0 : s == near ? 1 : s == far ? 2 : 3;
            bool nobody = tip != null && tip() == Localization.LocalizeString("Gameplay/Situations/BorrowHorseSituation:NoSimsAroundToAsk", rider);
            return "offered " + offered + (nobody ? " (nobody around to ask)" : "") + ", asked " + (who == 0 ? "nobody" : who == 1 ? "the nearest" : who == 2 ? "the other one" : "somebody else");
        }

        static string SckAskForce(Sim me)
        {
            Sim horse = sSckSims[0], near = sSckSims[1], far = sSckSims[2];
            if (me.GetDistanceToObjectSquared(far) < me.GetDistanceToObjectSquared(near)) { near = sSckSims[2]; far = sSckSims[1]; }
            bool same = near.LotCurrent == horse.LotCurrent && far.LotCurrent == horse.LotCurrent, stands = horse.Posture is Sim.StandingPosture;
            FieldInfo asleep = typeof(Sim).GetField("mIsSleeping", kInstAll);
            if (!same || !stands || asleep == null || near.IsSleeping || far.IsSleeping) return "all on one lot " + same + ", horse stands " + stands + ", field found " + (asleep != null) + "; verdict: SETUP";
            bool o1, o2, o3;
            int w1, w2, w3;
            string line = "both awake: " + SckAskOne(me, horse, near, far, out o1, out w1);
            try
            {
                asleep.SetValue(near, true);
                line += "; the nearest asleep: " + SckAskOne(me, horse, near, far, out o2, out w2);
                asleep.SetValue(far, true);
                line += "; both asleep: " + SckAskOne(me, horse, near, far, out o3, out w3);
            }
            finally { asleep.SetValue(near, false); asleep.SetValue(far, false); }
            return line + "; verdict: " + (!o1 || w1 != 1 ? "SETUP" : o2 && w2 == 1 && o3 && w3 != 0 ? "BROKEN" : o2 && w2 == 2 && !o3 && w3 == 0 ? "FIXED" : "WRONG");
        }

        // ---- freestation ---------------------------------------------------------------------------------------------------

        static string SckStationMake(Sim me)
        {
            StylingStation real = SckNewest<StylingStation>(me.LotHome);
            if (real == null) return "no styling station at home; verdict: SETUP";
            StylingStation two = SckLike<StylingStation>(real, real.Position);
            for (int i = 0; i < 3; i++) SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, real.Position);
            return SckMade(3, two != null);
        }

        static StylingStation SckGoesTo(Sim customer)
        {
            foreach (InteractionInstance i in customer.InteractionQueue.InteractionList) if (i is StylingStation.GetMakeover) return ((StylingStation.GetMakeover)i).Target;
            return null;
        }

        static bool SckOrderIt(Sim customer, Sim stylist)
        {
            InteractionInstance order = ((InteractionDefinition)sSckNpcRun.GetField("Singleton", kSckAll).GetValue(null)).CreateInstance(stylist, customer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return ((SckVoidBool)Bind(typeof(SckVoidBool), order, sSckNpcRun.GetMethod("Run", kInstAll)))();
        }

        static string SckStationForce(Sim me)
        {
            Sim stylist = sSckSims[0], customer = sSckSims[1], other = sSckSims[2];
            StylingStation[] all = Sims3.Gameplay.Queries.GetObjects<StylingStation>(stylist.LotCurrent);
            bool free = true;
            foreach (StylingStation s in all) if (s.InUse) free = false;
            bool may = Styling.CanSimReceiveMakeover(customer, stylist, false);
            if (all.Length != 2 || !free || !may) return "stations on the lot " + all.Length + ", all free " + free + ", makeover allowed " + may + "; verdict: SETUP";
            sSckNear = GlobalFunctions.GetClosestObject<StylingStation>(all, stylist);
            sSckFar = sSckNear == all[0] ? all[1] : all[0];
            sSckNear.AddToUseList(other);
            bool given = SckOrderIt(customer, stylist);
            StylingStation first = SckGoesTo(customer);
            customer.InteractionQueue.PurgeInteractions(sSckNear);
            customer.InteractionQueue.PurgeInteractions(sSckFar);
            sSckNear.RemoveFromUseList(other);
            bool again = SckOrderIt(customer, stylist);
            StylingStation second = SckGoesTo(customer);
            sSckNear.AddToUseList(other);  // taken before the customer is there
            sSckWhy = "no order has ended";
            sSckWatch = sSckNear;
            sSckReady = given && again && second == sSckNear && first != null;
            sSckLine = "nearest station taken: sent to the free one " + (first == sSckFar) + "; nearest free: sent to it " + (second == sSckNear);
            return sSckLine + ", ready " + sSckReady + (sSckReady ? "" : "; verdict: SETUP");
        }

        static string SckStationLook(Sim me)
        {
            Sim customer = sSckSims[1];
            if (sSckNear == null || customer.HasBeenDestroyed) return "no order was given; verdict: SETUP";
            StylingStation now = SckGoesTo(customer);
            if (now == sSckFar) sSckFarSeen = true;
            bool first = sSckLine.IndexOf("free one True", StringComparison.Ordinal) >= 0;
            int seen = PatchCounters()[ShortcutOn("freestation") ? kSckStation + 1 : kSckStation];  // 1 = the first order, 2 = also the customer standing at the taken one
            string line = sSckLine + "; taken during the walk: ";
            if (!sSckFarSeen && now == sSckNear) return line + "still walking; verdict: SETUP";
            return line + "went on to the free one " + sSckFarSeen + ", taken stations met " + seen + (seen == 2 ? "" : " (" + sSckWhy + "; the stylist does " + (sSckSims[0].CurrentInteraction == null ? "nothing" : sSckSims[0].CurrentInteraction.GetType().Name) + ")") + "; verdict: " + (!sSckReady || seen != 2 ? "SETUP" : first && sSckFarSeen ? "FIXED" : !first && !sSckFarSeen ? "BROKEN" : "WRONG");
        }

        // ---- freepethouse --------------------------------------------------------------------------------------------------

        static string SckHouseMake(Sim me)
        {
            GameObject real = null;
            foreach (IPetHouse h in me.LotHome.GetObjects<IPetHouse>()) real = h as GameObject;
            if (real == null) return "no pet house at home; verdict: SETUP";
            GameObject two = SckLike<GameObject>(real, real.Position);
            sSckHome = me.Household;  // the game allows this only to pets at their own home
            SckPet(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Male, real.Position);
            SckPet(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Female, real.Position);
            SckPet(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Female, real.Position);
            return SckMade(3, two != null);
        }

        static IPetHouse SckAgreed(Sim a, Sim b)
        {
            InteractionInstance social = ((InteractionDefinition)sSckWoohoo.GetField("Singleton", kSckAll).GetValue(null)).CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            SocialCallback.OnPetWoohooAccepted(a, b, "", null, social);
            InteractionInstance got = null;
            foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i.GetType() == sSckWoohoo) got = i;
            if (got == null) return null;
            IPetHouse house = (IPetHouse)sSckWoohoo.GetField("WoohooHouse", kSckAll).GetValue(got);
            a.InteractionQueue.PurgeInteractions(b);
            return house;
        }

        static readonly Type sSckWoohoo = typeof(Sims3.Gameplay.Objects.Pets.PetHouse).GetNestedType("WoohooPetHouse", kSckAll);

        static string SckHouseForce(Sim me)
        {
            Sim a = sSckSims[0], b = sSckSims[1], third = sSckSims[2];
            List<IPetHouse> all = new List<IPetHouse>(a.LotCurrent.GetObjects<IPetHouse>());
            bool free = true;
            foreach (IPetHouse h in all) if (h.InUse) free = false;
            if (all.Count != 2 || !free || sSckWoohoo == null) return "pet houses on the lot " + all.Count + ", both free " + free + ", order found " + (sSckWoohoo != null) + "; verdict: SETUP";
            IPetHouse near = SckNearest(all, a), far = near == all[0] ? all[1] : all[0];
            IPetHouse plain = SckAgreed(a, b), taken, both;
            ((GameObject)near).AddToUseList(third);
            try
            {
                taken = SckAgreed(a, b);
                ((GameObject)far).AddToUseList(third);
                both = SckAgreed(a, b);
            }
            finally { ((GameObject)near).RemoveFromUseList(third); ((GameObject)far).RemoveFromUseList(third); }
            return "both free: the nearest " + (plain == near) + "; a third dog in the nearest: the nearest " + (taken == near) + ", the free one " + (taken == far) + "; both taken: the nearest " + (both == near)
                + "; verdict: " + (plain != near || both != near ? "SETUP" : taken == near ? "BROKEN" : taken == far ? "FIXED" : "WRONG");
        }

        // ---- coolnesspets --------------------------------------------------------------------------------------------------

        static string SckCoolMake(Sim me)
        {
            for (int i = 0; i < 3; i++) SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            SckPet(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Male, me.Position);
            return SckMade(4, true);
        }

        static bool SckFriends(Sim a, Sim b)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
            return r.AreFriendsOrRomantic();
        }

        static string SckCoolOne(Sim actor, Sim target, out bool any, out int people, out int pets)
        {
            Type def = typeof(Sim.AskToEndorseCoolness.Definition);
            any = ((SckAny)Bind(typeof(SckAny), null, def.GetMethod("TargetHasIntroducableFriends", kSckAll)))(actor, target);
            people = pets = 0;
            foreach (SimDescription d in ((SckList)Bind(typeof(SckList), null, def.GetMethod("BuildIntroducableList", kSckAll)))(actor, target)) if (d.IsPet) pets++; else people++;
            return "offered " + any + ", people " + people + ", pets " + pets;
        }

        static string SckCoolForce(Sim me)
        {
            Sim actor = me, target = sSckSims[1], friend = sSckSims[2], dog = sSckSims[3];  // me: the others share a house and know each other
            foreach (Sim s in new Sim[] { sSckSims[0], friend, dog }) Relationship.Get(target, s, true).LTR.ForceChangeState(LongTermRelationshipTypes.Acquaintance);
            bool any1, any2, petFriend = SckFriends(target, dog);
            int people1, pets1, people2, pets2;
            string line = "her friends are a dog " + petFriend + ": " + SckCoolOne(actor, target, out any1, out people1, out pets1);
            bool personFriend = SckFriends(target, friend);
            line += "; and a woman " + personFriend + ": " + SckCoolOne(actor, target, out any2, out people2, out pets2);
            bool set = petFriend && personFriend && people1 == 0 && people2 == 1 && any2;
            return line + "; verdict: " + (!set ? "SETUP" : any1 && pets1 == 1 && pets2 == 1 ? "BROKEN" : !any1 && pets1 == 0 && pets2 == 0 ? "FIXED" : "WRONG");
        }

        // ---- cakelittleones ------------------------------------------------------------------------------------------------

        static string SckCakeMake(Sim me)
        {
            WeddingCake[] cakes = Sims3.Gameplay.Queries.GetObjects<WeddingCake>();  // the bought one has no place yet: it is for a table
            if (cakes.Length == 0) return "no wedding cake in the game; verdict: SETUP";
            WeddingCake real = cakes[cakes.Length - 1];
            sSckLot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.IsWorldLot || l == me.LotHome || l.Household != null) continue;
                bool empty = true;
                foreach (Sim s in l.GetSims()) { empty = false; break; }
                if (empty) { sSckLot = l; break; }
            }
            if (sSckLot == null) return "no lot without people; verdict: SETUP";
            Vector3 at = sSckLot.GetCenterPosition();
            WeddingCake cake = SckLike<WeddingCake>(real, at);
            Sim a = SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, at), b = SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, at);
            SckPerson(CASAgeGenderFlags.Toddler, CASAgeGenderFlags.Female, at);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            if (a != null && b != null) { a.SimDescription.Partner = b.SimDescription; b.SimDescription.Partner = a.SimDescription; }
            return SckMade(4, cake != null);
        }

        // EA's call of the guests, then the first look of EA's wait after the partner has come: does she cut now?
        static string SckCakeOne(out bool called, out bool cuts, out int others)
        {
            WeddingCake cake = (WeddingCake)sSckThings[0];
            Sim a = sSckSims[0], b = sSckSims[1];
            others = 0;
            foreach (Sim s in cake.LotCurrent.GetSims()) if (s != a && s != b && !s.SimDescription.ToddlerOrBelow) others++;
            InteractionInstance cut = cake.GetCutWeddingCakeDefinition().CreateInstance(cake, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            called = ((SckCall)Bind(typeof(SckCall), cake, typeof(WeddingCake).GetMethod("SetPreWeddingCakeSituation", kInstAll)))(a);
            sSckGuests.SetValue(cut, called);
            sSckJoined.SetValue(cut, true);
            a.RemoveExitReason(ExitReason.Finished);
            InteractionInstance.LoopData now = new InteractionInstance.LoopData();
            now.mLifeTime = 1f;
            ((InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), cut, sSckCut.GetMethod("CutCakeDelegate", kInstAll)))(null, now);
            cuts = a.HasExitReason(ExitReason.Finished);
            a.RemoveExitReason(ExitReason.Finished);
            foreach (Sim s in sSckSims) s.InteractionQueue.PurgeInteractions(cake);
            return "guests called " + called + ", cuts at once " + cuts;
        }

        static string SckCakeForce(Sim me)
        {
            WeddingCake cake = (WeddingCake)sSckThings[0];
            Sim a = sSckSims[0], b = sSckSims[1], toddler = sSckSims[2];
            bool there = cake.LotCurrent == sSckLot && a.LotCurrent == sSckLot && b.LotCurrent == sSckLot && toddler.LotCurrent == sSckLot, couple = a.Partner == b.SimDescription;
            if (!there || !couple) return "all on the empty lot " + there + ", a couple " + couple + "; verdict: SETUP";
            bool called, cuts;
            int others;
            sSckLine = "a toddler there: " + SckCakeOne(out called, out cuts, out others);
            if (!called || others > 0) return sSckLine + ", others on the lot " + others + "; verdict: SETUP";
            sSckReady = true;
            sSckFarSeen = cuts;
            SckSpot(sSckSims[3], cake.Position);
            return sSckLine + "; ready True";
        }

        static string SckCakeLook(Sim me)
        {
            if (sSckLine.Length == 0) return "the first part did not run; verdict: SETUP";
            bool called, cuts;
            int others;
            string line = sSckLine + "; a grown guest there too: " + SckCakeOne(out called, out cuts, out others);
            if (!called || others != 1) return line + ", grown guests on the lot " + others + "; verdict: SETUP";
            return line + "; verdict: " + (cuts ? "WRONG" : sSckFarSeen ? "FIXED" : "BROKEN");
        }

        // ---- caughtworker --------------------------------------------------------------------------------------------------

        static string SckCaughtMake(Sim me)
        {
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, me.Position);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, me.Position);
            SckPerson(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, me.Position);
            return SckMade(4, Sims3.Gameplay.Queries.GetObjects<RabbitHole>().Length > 0);
        }

        static readonly FieldInfo sSckQueue = typeof(InteractionQueue).GetField("mInteractionList", kInstAll), sSckActive = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll);

        // Sim.CurrentInteraction is the first in the queue, when it is marked as running. Returns the old mark.
        static bool SckStart(Sim s, InteractionInstance doing)
        {
            bool was = (bool)sSckActive.GetValue(s.InteractionQueue);
            ((List<InteractionInstance>)sSckQueue.GetValue(s.InteractionQueue)).Insert(0, doing);
            sSckActive.SetValue(s.InteractionQueue, true);
            return was;
        }

        static void SckStop(Sim s, InteractionInstance doing, bool was)
        {
            ((List<InteractionInstance>)sSckQueue.GetValue(s.InteractionQueue)).Remove(doing);
            sSckActive.SetValue(s.InteractionQueue, was);
        }

        static RabbitHole.VisitRabbitHole SckVisit(RabbitHole hole, Sim s, RabbitHole.VisitRabbitHoleTuningClass tuning, Sim er, Sim ee)
        {
            RabbitHole.VisitRabbitHole v = (RabbitHole.VisitRabbitHole)new RabbitHole.VisitRabbitHole.Definition("Gameplay/Objects/RabbitHoles/CityHall:VisitInteraction", tuning, Origin.FromCityHall)
                .CreateInstance(hole, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            typeof(RabbitHole.VisitRabbitHoleBase<RabbitHole.VisitRabbitHole>).GetField("mReceivedWooHooMotiveDeltas", kInstAll).SetValue(v, true);
            v.IsGettingItOn = true;
            v.WooHooer = er;
            v.WooHooee = ee;
            v.RomanticType = RabbitHoleRomanticType.WooHoo;
            return v;
        }

        // The order of somebody at work. The usual way asks for the icon of a career, which the test Sim has not got.
        static InteractionInstance SckWork(RabbitHole hole, Sim b)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(new WorkInRabbitHole.Definition(), hole), b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            InteractionInstance i = new WorkInRabbitHole();
            i.Init(ref p);
            return i;
        }

        // One step of EA's visit. good: EA's step ran to its end and the field names the partner.
        static string SckCaughtOne(RabbitHole hole, Sim a, Sim b, bool works, out bool good, out bool left, out bool premise)
        {
            RabbitHole.VisitRabbitHoleTuningClass tuning = new RabbitHole.VisitRabbitHoleTuningClass();
            tuning.VisitWooHooChanceForCaught = 100f;
            RabbitHole.VisitRabbitHole mine = SckVisit(hole, a, tuning, a, b), his = works ? null : SckVisit(hole, b, tuning, a, b);
            InteractionInstance doing = works ? SckWork(hole, b) : his;
            string error = "no error";
            bool current, wasA = SckStart(a, mine), wasB = SckStart(b, doing);
            try
            {
                current = a.CurrentInteraction == mine && b.CurrentInteraction == doing;
                premise = current && !b.BuffManager.HasElement(BuffNames.Embarrassed) && b.CurrentOutfitCategory != OutfitCategories.Naked && a.CurrentOutfitCategory != OutfitCategories.Naked;
                InteractionInstance.LoopData now = new InteractionInstance.LoopData();
                now.mLifeTime = 11f;
                if (current) try { ((InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), mine, typeof(RabbitHole.VisitRabbitHoleBase<RabbitHole.VisitRabbitHole>).GetMethod("LoopDel", kInstAll)))(null, now); }
                catch (ResetException) { throw; }
                catch (Exception ex) { error = ex.GetType().Name; }
            }
            finally { SckStop(a, mine, wasA); SckStop(b, doing, wasB); }
            premise &= mine.Caught && a.CurrentOutfitCategory == OutfitCategories.Naked;
            left = b.HasExitReason(ExitReason.Canceled);
            bool dressed = b.CurrentOutfitCategory != OutfitCategories.Naked, shy = b.BuffManager.HasElement(BuffNames.Embarrassed), kept = mine.WooHooee == b;
            good = error == "no error" && shy && kept && (works ? dressed && !left : !dressed && left && his.Caught);
            a.RemoveExitReason(ExitReason.Canceled);
            b.RemoveExitReason(ExitReason.Canceled);
            return "both at it " + current + ", caught and undressed " + premise + ", step to its end " + (error == "no error") + " (" + error + "), partner embarrassed " + shy + ", stays " + !left + ", dressed " + dressed + ", still the partner " + kept;
        }

        static string SckCaughtForce(Sim me)
        {
            RabbitHole hole = Sims3.Gameplay.Queries.GetObjects<RabbitHole>()[0];
            bool good, left, set, plain, went, set2;
            string line = "partner at work: " + SckCaughtOne(hole, sSckSims[0], sSckSims[1], true, out good, out left, out set);
            line += "; partner on a visit: " + SckCaughtOne(hole, sSckSims[2], sSckSims[3], false, out plain, out went, out set2);
            bool threw = line.IndexOf("NullReferenceException", StringComparison.Ordinal) >= 0;
            return line + "; verdict: " + (!set || !set2 || !plain ? "SETUP" : good ? "FIXED" : threw && !left ? "BROKEN" : "WRONG");
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        static object SckCheck(string sw, string what, int slot, SckStep make, SckStep force, SckStep look)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += SckClean();
                else if (me == null || me.LotHome == null || me.LotCurrent != me.LotHome) line += "the selected Sim is not at home; verdict: SETUP";
                else if (what == "make") { SckClean(); for (int i = 0; i < 3; i++) c[slot + i] = 0; line += make(me); }
                else if (!sSckReady) line += "the set-up is not ready; verdict: SETUP";
                else if (what == "force") line += SckAllIn(1) ? force(me) : "the test Sims are gone; verdict: SETUP";
                else if (what == "look" && look != null) line += look(me);
                else line += "make|force|look|result|clean";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        delegate string SckStep(Sim me);

        public static object AskAwakeCheck(string what) { return SckCheck("askawake", what, kSckAsk, SckAskMake, SckAskForce, null); }
        public static object FreeStationCheck(string what) { return SckCheck("freestation", what, kSckStation, SckStationMake, SckStationForce, SckStationLook); }
        public static object FreePetHouseCheck(string what) { return SckCheck("freepethouse", what, kSckHouse, SckHouseMake, SckHouseForce, null); }
        public static object CoolnessPetsCheck(string what) { return SckCheck("coolnesspets", what, kSckCool, SckCoolMake, SckCoolForce, null); }
        public static object CakeLittleOnesCheck(string what) { return SckCheck("cakelittleones", what, kSckCake, SckCakeMake, SckCakeForce, SckCakeLook); }
        public static object CaughtWorkerCheck(string what) { return SckCheck("caughtworker", what, kSckCaught, SckCaughtMake, SckCaughtForce, null); }
    }
}
