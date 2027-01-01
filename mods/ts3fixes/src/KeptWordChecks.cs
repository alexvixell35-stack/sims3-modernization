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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of KeptWord.cs (docs/12694). Steps: make (test Sims, counters to 0), then the switch's own steps, clean (all away, money back), result (the counters).
    // Real: EA's callbacks, queue tests, walks and payments. Forced: the Sims, the liking, the toad moodlet, the orders, the family's money, the draw after the cheer.
    public static partial class Fixes
    {
        delegate string KwdorStep(string what, Sim me);
        delegate bool KwdorRun();

        static readonly List<Sim> sKwdorSims = new List<Sim>();
        static GameObject sKwdorPrey;
        static Sim sKwdorGiver;
        static int sKwdorHad = -1, sKwdorOther;
        static float sKwdorLikedBefore, sKwdorLikedOnce;  // before the gifts, between the first and the second

        [DoesntRequireTuning]
        public class KwdorWait : Interaction<Sim, Sim>  // an order that only takes time
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, KwdorWait>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }
            protected override bool Run() { return DoTimedLoop(240f, ExitReason.Default); }
        }

        [DoesntRequireTuning]
        public class KwdorNote : Interaction<Sim, Sim>  // stands between the two gifts and writes down the liking
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, KwdorNote>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }
            protected override bool Run()
            {
                if (sKwdorSims.Count > 0) sKwdorLikedOnce = Relationship.Get(Actor, sKwdorSims[0], true).LTR.Liking;
                return true;
            }
        }

        static bool KwdorGrownAt(Sim s) { return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent != null && s.LotCurrent == s.LotHome && !s.IsSleeping; }

        static List<Sim> KwdorGrown(Sim me)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in me.Household.Sims) if (KwdorGrownAt(s) && s.IsSelectable) l.Add(s);
            return l;
        }

        static void KwdorPlace(GameObject o, Sim near)
        {
            Vector3 p = near.Position, f = near.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref f)) return;
            o.SetPosition(p);
            o.SetForward(f);
        }

        static Sim KwdorReady(Sim s, Sim near)
        {
            if (s == null) return null;
            sKwdorSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            if (near.LotCurrent != null) s.GreetSimOnLot(near.LotCurrent);
            KwdorPlace(s, near);
            return s;
        }

        static Sim KwdorNpc(Sim near)
        {
            Service v = PizzaDelivery.Instance;
            return v == null ? null : KwdorReady(v.CreateNpcSim(Service.CreateSimDescription(v, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), near.Position), near);
        }

        static Sim KwdorChild(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = "Test";
            d.LastName = "Child";
            Household.NpcHousehold.Add(d);
            return KwdorReady(d.Instantiate(near.Position), near);
        }

        static Sim KwdorCat(Sim near)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            return KwdorReady(d.Instantiate(near.Position), near);
        }

        static void KwdorLiking(Sim a, Sim b, float to)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.MakeAcquaintances();
            r.LTR.SetLiking(to);
        }

        static int KwdorCount(Sim s, string social, Sim at)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i == null ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && d.ActionKey == social && i.Target == at) n++;
            }
            return n;
        }

        static int KwdorCount(Sim s, Type def)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.InteractionDefinition.GetType() == def) n++;
            return n;
        }

        static Sim sKwdorHeld;  // a Sim of the family who stands still for the test
        static bool sKwdorThanked;  // the moodlet came from the test

        static void KwdorHold(Sim s, bool on)
        {
            if (!on && sKwdorHeld == null) return;
            if (on)
            {
                sKwdorHeld = s;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
                Sims3.Gameplay.Autonomy.AutonomyManager.RemoveActor(s);
                s.Autonomy.InAutonomyManagerQueue = true;
                return;
            }
            Sim was = sKwdorHeld;
            sKwdorHeld = null;
            if (was.HasBeenDestroyed) return;
            was.Autonomy.DecrementAutonomyDisabled();
            was.Autonomy.InAutonomyManagerQueue = false;
        }

        // Why the game takes an order or not.
        static InteractionTestResult KwdorWhy(InteractionInstance i)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionInstanceParameters p = i.GetInteractionParameters();
            return i.InteractionDefinition.Test(ref p, ref tip);
        }

        static int KwdorClean()
        {
            int bad = 0;
            try { KwdorHold(null, false); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            if (sKwdorThanked && sKwdorGiver != null && !sKwdorGiver.HasBeenDestroyed) sKwdorGiver.BuffManager.RemoveElement(BuffNames.HonoredPhilanthropist);
            sKwdorThanked = false;
            try { if (sKwdorPrey != null && !sKwdorPrey.HasBeenDestroyed) sKwdorPrey.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sKwdorSims)
                try { if (!s.HasBeenDestroyed) s.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sKwdorSims.Clear();
            sKwdorPrey = null;
            sKwdorGreeting = null;
            if (sKwdorHad >= 0 && sKwdorGiver != null && sKwdorGiver.Household != null) sKwdorGiver.Household.SetFamilyFunds(sKwdorHad, false);
            sKwdorHad = -1;
            sKwdorGiver = null;
            return bad;
        }

        static object KwdorCheck(string sw, string what, int slot, KwdorStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += "test Sims and things taken away, failed " + KwdorClean();
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    if (what == "make") { KwdorClean(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // ---- toadkiss: asks a stranger, a friend, a stranger who is a toad himself, and a child ----------------------------

        static bool KwdorAsked(Sim toad, Sim other, float liking)
        {
            KwdorLiking(toad, other, liking);
            SocialCallback.OnAskForToadKiss(toad, other, "Ask for Toad Kiss", null, null);
            bool there = KwdorCount(other, kKwdorKiss, toad) > 0;
            foreach (InteractionInstance i in new List<InteractionInstance>(other.InteractionQueue.InteractionList))
            {
                SocialInteractionA.Definition d = i == null ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && d.ActionKey == kKwdorKiss) other.InteractionQueue.CancelInteraction(i, false);
            }
            return there;
        }

        // EA's answer to the kiss with the liking left out, as the fix orders it.
        static InteractionTestResult KwdorKissRule(Sim toad, Sim kisser)
        {
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(kKwdorKiss, new string[0], null, false);
            d.ChecksToSkip = ActionData.ChecksToSkip.LTRLevels;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, toad), kisser, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            GreyedOutTooltipCallback why = null;
            return d.Test(ref p, ref why);
        }

        static string KwdorToadStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwdorGrown(me);
                Sim near = grown.Count > 0 ? grown[0] : me;
                for (int i = 0; i < 4; i++) if (KwdorNpc(near) == null) return "no service Sim could be made; verdict: SETUP";
                if (KwdorChild(near) == null) return "no child could be made; verdict: SETUP";
                bool first = sKwdorSims[0].BuffManager.AddElement(BuffNames.ToadSim, Origin.None), second = sKwdorSims[3].BuffManager.AddElement(BuffNames.ToadSim, Origin.None);
                return "test Sims ready " + (first && second && ActionData.Get(kKwdorKiss) != null);
            }
            if (what != "force") return "not found; verdict: SETUP";
            if (sKwdorSims.Count != 5) return "no test Sims; verdict: SETUP";
            Sim toad = sKwdorSims[0], stranger = sKwdorSims[1], friend = sKwdorSims[2], toadToo = sKwdorSims[3], kid = sKwdorSims[4];
            bool isToad = toad.BuffManager.HasElement(BuffNames.ToadSim), isToo = toadToo.BuffManager.HasElement(BuffNames.ToadSim), isNot = !stranger.BuffManager.HasElement(BuffNames.ToadSim);
            string line = "asker is a toad " + isToad + ", the third one too " + isToo + "; ";
            if (!isToad || !isToo || !isNot) return line + "verdict: SETUP";
            bool b = KwdorAsked(toad, friend, 20f), a = KwdorAsked(toad, stranger, 0f), d = KwdorAsked(toad, toadToo, 0f), k = KwdorAsked(toad, kid, 0f);
            InteractionTestResult young = KwdorKissRule(toad, kid);
            line += "kiss ordered: liking 20 " + b + ", liking 0 " + a + ", liking 0 and a toad himself " + d;
            line += ", a child " + k + " because of " + young;
            if (!b) return line + "; the friend's kiss is refused too; verdict: SETUP";
            if (!k && young != InteractionTestResult.Social_AD_ActorAge) return line + "; the child is refused for another reason than the age; verdict: SETUP";
            return line + "; verdict: " + (d || k ? "WRONG" : a ? "FIXED" : "BROKEN");
        }

        public static object ToadKissCheck(string what) { return KwdorCheck("toadkiss", what, kKwdorToad, KwdorToadStep); }

        // ---- fansgreet: two admirers cheer one after the other, then once more with the greeting allowed on its own ---------------------------------------------------------------

        static string KwdorFanStep(string what, Sim me)
        {
            List<Sim> grown = KwdorGrown(me);
            if (what == "make")
            {
                if (grown.Count == 0) return "no grown Sim of the family at home; verdict: SETUP";
                KwdorHold(grown[0], true);
                return "test Sims ready " + (KwdorNpc(grown[0]) != null && KwdorNpc(grown[0]) != null);
            }
            if (what != "force") return "not found; verdict: SETUP";
            if (sKwdorSims.Count != 2) return "no test Sims; verdict: SETUP";
            string social = Celebrity.kSocialsAfterPositiveReaction[0], line = "", rules = "";
            Sim star = null;
            foreach (Sim s in grown)
            {
                InteractionTestResult r = KwdorGreetRule(s, sKwdorSims[0], social), r2 = KwdorGreetRule(s, sKwdorSims[1], social);
                bool busy = KwdorStarBusy(s);
                rules += (rules.Length == 0 ? "" : ", ") + r + (r2 == r ? "" : "/" + r2) + (!busy ? "" : " busy (talks " + (s.Conversation != null) + ", at work " + (s.Occupation != null && s.Occupation.IsAtWork) + ", " + (s.InteractionQueue.GetHeadInteraction() == null ? "no order" : s.InteractionQueue.GetHeadInteraction().GetType().Name) + ")");
                if (!busy && r == InteractionTestResult.Social_AD_Autonomous && r2 == r) { star = s; break; }
            }
            line += "the game's answer to its own greeting: " + (star == null ? rules : InteractionTestResult.Social_AD_Autonomous.ToString());
            if (star == null) return line + "; nobody of the family could be greeted; verdict: SETUP";
            float chance = Celebrity.kChanceOfSimsInteractingAfterReactingPositively, sign = Celebrity.kChanceAskForAutographVsSocialAfterPositiveReaction;
            Celebrity c = new Celebrity(star);
            ActionData data = ActionData.Get(social);
            FieldInfo mark = typeof(ActionDataBase).GetField("mAutonomous", kInstAll);
            if (mark == null || data.Autonomous) return line + "; the mark of the greeting: " + (mark == null ? "not found" : "already allowed") + "; verdict: SETUP";
            int one, two, own, counted;
            bool low;
            try
            {
                Celebrity.kChanceOfSimsInteractingAfterReactingPositively = 1f;
                Celebrity.kChanceAskForAutographVsSocialAfterPositiveReaction = 0f;
                c.OnSimReactedNoticedCelebrityPositive(sKwdorSims[0], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                c.OnSimReactedNoticedCelebrityPositive(sKwdorSims[1], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                one = KwdorCount(sKwdorSims[0], social, star);
                two = KwdorCount(sKwdorSims[1], social, star);
                low = sKwdorGreeting == null || sKwdorGreeting.GetPriority().Level == InteractionPriorityLevel.Autonomous;
                // as with a mod that allows the greeting on its own: EA's order works then, and must still come
                counted = PatchCounters()[kKwdorFan] + PatchCounters()[kKwdorFan + 1];
                mark.SetValue(data, true);
                c.OnSimReactedNoticedCelebrityPositive(sKwdorSims[1], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                own = KwdorCount(sKwdorSims[1], social, star) - two;
                counted = PatchCounters()[kKwdorFan] + PatchCounters()[kKwdorFan + 1] - counted;
            }
            finally
            {
                mark.SetValue(data, false);
                c.Dispose();
                Celebrity.kChanceOfSimsInteractingAfterReactingPositively = chance;
                Celebrity.kChanceAskForAutographVsSocialAfterPositiveReaction = sign;
            }
            return line + "; after the cheers the first comes over " + (one == 1) + ", the second too " + (two > 0) + ", at the lowest priority " + low + "; allowed on its own it comes " + (own == 1) + ", counted " + counted
                + "; verdict: " + (two > 0 || one > 1 || !low || own != 1 || counted != 0 ? "WRONG" : one == 1 ? "FIXED" : "BROKEN");
        }

        public static object FansGreetCheck(string what) { return KwdorCheck("fansgreet", what, kKwdorFan, KwdorFanStep); }

        // ---- catpresentagain: a cat brings a feather to a Sim with two orders ------------------------------------------------

        static string KwdorCatStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwdorGrown(me);
                Sim near = grown.Count > 0 ? grown[0] : me, human = KwdorNpc(near), pet = human == null ? null : KwdorCat(human);
                sKwdorPrey = pet == null ? null : GlobalFunctions.CreateObjectOutOfWorld("catHuntColorfulFeather", ProductVersion.EP5) as GameObject;
                ICatPrey feather = sKwdorPrey as ICatPrey;
                if (feather == null) return "test Sims ready False (cat " + (pet != null) + ", feather False)";
                sKwdorPrey.AddToWorld();
                KwdorPlace(sKwdorPrey, human);
                feather.CatHuntingComponent.SetCatcher(pet);
                feather.CatHuntingComponent.IsUnconscious = true;
                Sims3.Gameplay.Skills.Skill hunt = pet.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.CatHunting);  // the tuning asks for level 1
                if (hunt != null && hunt.SkillLevel < 1) hunt.ForceSkillLevelUp(1);
                KwdorLiking(pet, human, 20f);
                for (int i = 0; i < 2; i++) human.InteractionQueue.Add(KwdorWait.Singleton.CreateInstance(human, human, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                return "test Sims ready " + (KwdorCount(human, typeof(KwdorWait.Definition)) == 2);
            }
            ICatPrey prey = sKwdorPrey as ICatPrey;
            if (sKwdorSims.Count != 2 || prey == null || sKwdorPrey.HasBeenDestroyed) return "no test Sims or feather; verdict: SETUP";
            Sim who = sKwdorSims[0], cat = sKwdorSims[1];
            int orders = KwdorCount(who, typeof(KwdorWait.Definition));
            if (what == "bring")
            {
                InteractionInstance i = ((InteractionDefinition)sKwdorPresent.GetField("Singleton", kKwdorStatic).GetValue(null)).CreateInstance(prey, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sKwdorPresent.GetField("mSimToPresent", kInstAll).SetValue(i, who);  // the Sim the player chose
                InteractionTestResult why = KwdorWhy(i);
                return "her orders " + orders + ", the cat's order taken " + cat.InteractionQueue.Add(i) + " (" + why + ")";
            }
            if (what != "look") return "not found; verdict: SETUP";
            int[] c = PatchCounters();
            bool shown = (bool)sKwdorShown.GetValue(prey.CatHuntingComponent), again = c[kKwdorCat + 1] == 1;
            int left = KwdorCount(cat, sKwdorPresent.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public));
            string line = "cat done " + (left == 0) + ", her orders " + orders + ", nobody reacted " + (again || c[kKwdorCat] == 1) + ", can be presented again " + !shown;
            if (left > 0) return line + "; verdict: WAIT";
            return line + "; verdict: " + (orders < 2 || (!again && c[kKwdorCat] == 0) ? "SETUP, the cat did not get there or she had time" : shown ? "BROKEN" : "FIXED");
        }

        public static object CatPresentAgainCheck(string what) { return KwdorCheck("catpresentagain", what, kKwdorCat, KwdorCatStep); }

        // ---- giftfunds: donations of a test Sim in one step, then two gifts of all the family has ------------------------------

        static InteractionDefinition KwdorSum(Type def, int cost)
        {
            return (InteractionDefinition)def.GetConstructor(new Type[] { typeof(string), typeof(int), typeof(string[]) }).Invoke(new object[] { "test", cost, null });
        }

        // EA's half hour in the city hall, over at once. paid: what left the funds; told: what the record for the statue was told.
        static void KwdorDonate(Sim s, CityHall hall, int funds, int cost, out int paid, out float told)
        {
            float sum = 0f;
            EventListener ear = EventTracker.AddListener(EventTypeId.kDonatedToPlanTheFuture, delegate(Event e) { IncrementalEvent n = e as IncrementalEvent; if (n != null && e.Actor == s) sum += n.Increment; return ListenerAction.Keep; });
            InteractionInstance i = KwdorSum(sKwdorDonateDef, cost).CreateInstance(hall, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            try
            {
                s.Household.SetFamilyFunds(funds, false);
                s.AddExitReason(ExitReason.Finished);
                ((KwdorRun)Bind(typeof(KwdorRun), i, typeof(CityHall.DonateToPlanTheFutureFund).GetMethod("InRabbitHole", kInstAll)))();
                paid = funds - s.Household.FamilyFunds;
                told = sum;
            }
            finally
            {
                s.ClearExitReasons();
                EventTracker.RemoveListener(ear);
                i.Cleanup();
            }
        }

        static string KwdorGiftStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwdorGrown(me);
                if (grown.Count == 0) return "no grown Sim of the family at home; verdict: SETUP";
                sKwdorGiver = grown[0];
                return "test Sims ready " + (KwdorNpc(sKwdorGiver) != null);
            }
            if (sKwdorSims.Count != 1 || sKwdorGiver == null || sKwdorGiver.HasBeenDestroyed) return "no test Sims; verdict: SETUP";
            Sim other = sKwdorSims[0];
            if (what == "donate")
            {
                CityHall[] halls = Sims3.Gameplay.Queries.GetObjects<CityHall>();
                if (halls.Length == 0) return "no city hall; verdict: SETUP";
                int had = other.Household.FamilyFunds, p1, p2;
                float t1, t2;
                try
                {
                    KwdorDonate(other, halls[0], 20000, 1000, out p1, out t1);
                    KwdorDonate(other, halls[0], 500, 10000, out p2, out t2);
                }
                finally { other.Household.SetFamilyFunds(had, false); }
                return "1000 with 20000 there: paid " + p1 + " counted " + t1 + "; 10000 with 500 there: paid " + p2 + " counted " + t2 + "; verdict: "
                    + (p1 != 1000 || t1 != 1000f ? "WRONG" : t2 > p2 ? "BROKEN" : p2 == 0 && t2 == 0f ? "FIXED" : "WRONG");
            }
            int left = KwdorCount(sKwdorGiver, sKwdorGiveDef);
            if (what == "give")
            {
                int[] sums = (int[])sKwdorSums.GetValue(null);
                int cost = sums[sums.Length - 1];
                sKwdorHad = sKwdorGiver.Household.FamilyFunds;
                sKwdorOther = other.Household.FamilyFunds;
                KwdorLiking(sKwdorGiver, other, 0f);
                sKwdorLikedBefore = sKwdorLikedOnce = Relationship.Get(sKwdorGiver, other, true).LTR.Liking;
                sKwdorGiver.InteractionQueue.CancelAllInteractions();
                sKwdorGiver.Household.SetFamilyFunds(cost, false);
                // the game offers the gift only with this moodlet
                if (!sKwdorGiver.BuffManager.HasElement(BuffNames.HonoredPhilanthropist)) sKwdorThanked = sKwdorGiver.BuffManager.AddElement(BuffNames.HonoredPhilanthropist, Origin.None);
                int n = 0;
                string why = "";
                for (int i = 0; i < 2; i++)
                {
                    InteractionInstance gift = KwdorSum(sKwdorGiveDef, cost).CreateInstance(other, sKwdorGiver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    why = " (" + KwdorWhy(gift) + ")";
                    if (sKwdorGiver.InteractionQueue.Add(gift)) n++;
                    if (i == 0 && !sKwdorGiver.InteractionQueue.Add(KwdorNote.Singleton.CreateInstance(sKwdorGiver, sKwdorGiver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return "the note between the gifts was refused; verdict: SETUP";
                }
                return "the family has one gift of " + cost + ", gifts ordered " + n + why;
            }
            if (what != "look" || sKwdorHad < 0) return "not found; verdict: SETUP";
            int[] all = (int[])sKwdorSums.GetValue(null);
            int got = other.Household.FamilyFunds - sKwdorOther, one = all[all.Length - 1];
            float once = sKwdorLikedOnce - sKwdorLikedBefore, twice = Relationship.Get(sKwdorGiver, other, true).LTR.Liking - sKwdorLikedOnce;
            bool up = once > 1f, upAgain = twice > 1f;  // traits change EA's 15 a little; 1 is room for what fades in between
            bool free = KwdorCount(other, Sim.BeGivenSimoleons.Singleton.GetType()) == 0;
            string line = "gifts waiting " + left + ", the other family got " + got + ", ours has " + sKwdorGiver.Household.FamilyFunds + ", liking up after the first " + up + ", after the second " + upAgain + ", the other Sim is free " + free;
            if (left > 0 || !free) return line + "; verdict: WAIT";
            return line + "; verdict: " + (got < one ? "SETUP, no gift arrived" : !up ? "SETUP, the first gift raised nothing (" + once.ToString("0.0") + ")"
                : got == 2 * one && upAgain ? "BROKEN" : got == one && !upAgain && PatchCounters()[kKwdorGift + 1] == 2 ? "FIXED" : "WRONG");
        }

        public static object GiftFundsCheck(string what) { return KwdorCheck("giftfunds", what, kKwdorGift, KwdorGiftStep); }
    }
}
