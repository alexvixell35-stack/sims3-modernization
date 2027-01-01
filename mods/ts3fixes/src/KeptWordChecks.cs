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
        delegate string KwStep(string what, Sim me);
        delegate bool KwRun();

        static readonly List<Sim> sKwSims = new List<Sim>();
        static GameObject sKwPrey;
        static Sim sKwGiver;
        static int sKwHad = -1, sKwOther;
        static float sKwLikedBefore, sKwLikedOnce;  // before the gifts, between the first and the second

        [DoesntRequireTuning]
        public class KwWait : Interaction<Sim, Sim>  // an order that only takes time
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, KwWait>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }
            protected override bool Run() { return DoTimedLoop(240f, ExitReason.Default); }
        }

        [DoesntRequireTuning]
        public class KwNote : Interaction<Sim, Sim>  // stands between the two gifts and writes down the liking
        {
            public static readonly InteractionDefinition Singleton = new Definition();
            [DoesntRequireTuning]
            public sealed class Definition : InteractionDefinition<Sim, Sim, KwNote>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a == target; }
            }
            protected override bool Run()
            {
                if (sKwSims.Count > 0) sKwLikedOnce = Relationship.Get(Actor, sKwSims[0], true).LTR.Liking;
                return true;
            }
        }

        static bool KwGrownAt(Sim s) { return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent != null && s.LotCurrent == s.LotHome && !s.IsSleeping; }

        static List<Sim> KwGrown(Sim me)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in me.Household.Sims) if (KwGrownAt(s) && s.IsSelectable) l.Add(s);
            return l;
        }

        static void KwPlace(GameObject o, Sim near)
        {
            Vector3 p = near.Position, f = near.ForwardVector;
            if (!GlobalFunctions.FindGoodLocationNearby(o, ref p, ref f)) return;
            o.SetPosition(p);
            o.SetForward(f);
        }

        static Sim KwReady(Sim s, Sim near)
        {
            if (s == null) return null;
            sKwSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            if (near.LotCurrent != null) s.GreetSimOnLot(near.LotCurrent);
            KwPlace(s, near);
            return s;
        }

        static Sim KwNpc(Sim near)
        {
            Service v = PizzaDelivery.Instance;
            return v == null ? null : KwReady(v.CreateNpcSim(Service.CreateSimDescription(v, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female), near.Position), near);
        }

        static Sim KwChild(Sim near)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = "Test";
            d.LastName = "Child";
            Household.NpcHousehold.Add(d);
            return KwReady(d.Instantiate(near.Position), near);
        }

        static Sim KwCat(Sim near)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (d == null) return null;
            Household.NpcHousehold.Add(d);
            return KwReady(d.Instantiate(near.Position), near);
        }

        static void KwLiking(Sim a, Sim b, float to)
        {
            Relationship r = Relationship.Get(a, b, true);
            r.MakeAcquaintances();
            r.LTR.SetLiking(to);
        }

        static int KwCount(Sim s, string social, Sim at)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                SocialInteractionA.Definition d = i == null ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && d.ActionKey == social && i.Target == at) n++;
            }
            return n;
        }

        static int KwCount(Sim s, Type def)
        {
            int n = 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.InteractionDefinition.GetType() == def) n++;
            return n;
        }

        static Sim sKwHeld;  // a Sim of the family who stands still for the test
        static bool sKwThanked;  // the moodlet came from the test

        static void KwHold(Sim s, bool on)
        {
            if (!on && sKwHeld == null) return;
            if (on)
            {
                sKwHeld = s;
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();
                Sims3.Gameplay.Autonomy.AutonomyManager.RemoveActor(s);
                s.Autonomy.InAutonomyManagerQueue = true;
                return;
            }
            Sim was = sKwHeld;
            sKwHeld = null;
            if (was.HasBeenDestroyed) return;
            was.Autonomy.DecrementAutonomyDisabled();
            was.Autonomy.InAutonomyManagerQueue = false;
        }

        // Why the game takes an order or not.
        static InteractionTestResult KwWhy(InteractionInstance i)
        {
            GreyedOutTooltipCallback tip = null;
            InteractionInstanceParameters p = i.GetInteractionParameters();
            return i.InteractionDefinition.Test(ref p, ref tip);
        }

        static int KwClean()
        {
            int bad = 0;
            try { KwHold(null, false); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            if (sKwThanked && sKwGiver != null && !sKwGiver.HasBeenDestroyed) sKwGiver.BuffManager.RemoveElement(BuffNames.HonoredPhilanthropist);
            sKwThanked = false;
            try { if (sKwPrey != null && !sKwPrey.HasBeenDestroyed) sKwPrey.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (Sim s in sKwSims)
                try { if (!s.HasBeenDestroyed) s.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception) { bad++; }
            sKwSims.Clear();
            sKwPrey = null;
            sKwGreeting = null;
            if (sKwHad >= 0 && sKwGiver != null && sKwGiver.Household != null) sKwGiver.Household.SetFamilyFunds(sKwHad, false);
            sKwHad = -1;
            sKwGiver = null;
            return bad;
        }

        static object KwCheck(string sw, string what, int slot, KwStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += "test Sims and things taken away, failed " + KwClean();
                else if (me == null || me.Household == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    if (what == "make") { KwClean(); for (int i = 0; i < 3; i++) c[slot + i] = 0; }
                    line += step(what, me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        // ---- toadkiss: asks a stranger, a friend, a stranger who is a toad himself, and a child ----------------------------

        static bool KwAsked(Sim toad, Sim other, float liking)
        {
            KwLiking(toad, other, liking);
            SocialCallback.OnAskForToadKiss(toad, other, "Ask for Toad Kiss", null, null);
            bool there = KwCount(other, kKwKiss, toad) > 0;
            foreach (InteractionInstance i in new List<InteractionInstance>(other.InteractionQueue.InteractionList))
            {
                SocialInteractionA.Definition d = i == null ? null : i.InteractionDefinition as SocialInteractionA.Definition;
                if (d != null && d.ActionKey == kKwKiss) other.InteractionQueue.CancelInteraction(i, false);
            }
            return there;
        }

        // EA's answer to the kiss with the liking left out, as the fix orders it.
        static InteractionTestResult KwKissRule(Sim toad, Sim kisser)
        {
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(kKwKiss, new string[0], null, false);
            d.ChecksToSkip = ActionData.ChecksToSkip.LTRLevels;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, toad), kisser, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            GreyedOutTooltipCallback why = null;
            return d.Test(ref p, ref why);
        }

        static string KwToadStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwGrown(me);
                Sim near = grown.Count > 0 ? grown[0] : me;
                for (int i = 0; i < 4; i++) if (KwNpc(near) == null) return "no service Sim could be made; verdict: SETUP";
                if (KwChild(near) == null) return "no child could be made; verdict: SETUP";
                bool first = sKwSims[0].BuffManager.AddElement(BuffNames.ToadSim, Origin.None), second = sKwSims[3].BuffManager.AddElement(BuffNames.ToadSim, Origin.None);
                return "test Sims ready " + (first && second && ActionData.Get(kKwKiss) != null);
            }
            if (what != "force") return "not found; verdict: SETUP";
            if (sKwSims.Count != 5) return "no test Sims; verdict: SETUP";
            Sim toad = sKwSims[0], stranger = sKwSims[1], friend = sKwSims[2], toadToo = sKwSims[3], kid = sKwSims[4];
            bool isToad = toad.BuffManager.HasElement(BuffNames.ToadSim), isToo = toadToo.BuffManager.HasElement(BuffNames.ToadSim), isNot = !stranger.BuffManager.HasElement(BuffNames.ToadSim);
            string line = "asker is a toad " + isToad + ", the third one too " + isToo + "; ";
            if (!isToad || !isToo || !isNot) return line + "verdict: SETUP";
            bool b = KwAsked(toad, friend, 20f), a = KwAsked(toad, stranger, 0f), d = KwAsked(toad, toadToo, 0f), k = KwAsked(toad, kid, 0f);
            InteractionTestResult young = KwKissRule(toad, kid);
            line += "kiss ordered: liking 20 " + b + ", liking 0 " + a + ", liking 0 and a toad himself " + d;
            line += ", a child " + k + " because of " + young;
            if (!b) return line + "; the friend's kiss is refused too; verdict: SETUP";
            if (!k && young != InteractionTestResult.Social_AD_ActorAge) return line + "; the child is refused for another reason than the age; verdict: SETUP";
            return line + "; verdict: " + (d || k ? "WRONG" : a ? "FIXED" : "BROKEN");
        }

        public static object ToadKissCheck(string what) { return KwCheck("toadkiss", what, kKwToad, KwToadStep); }

        // ---- fansgreet: two admirers cheer one after the other, then once more with the greeting allowed on its own ---------------------------------------------------------------

        static string KwFanStep(string what, Sim me)
        {
            List<Sim> grown = KwGrown(me);
            if (what == "make")
            {
                if (grown.Count == 0) return "no grown Sim of the family at home; verdict: SETUP";
                KwHold(grown[0], true);
                return "test Sims ready " + (KwNpc(grown[0]) != null && KwNpc(grown[0]) != null);
            }
            if (what != "force") return "not found; verdict: SETUP";
            if (sKwSims.Count != 2) return "no test Sims; verdict: SETUP";
            string social = Celebrity.kSocialsAfterPositiveReaction[0], line = "", rules = "";
            Sim star = null;
            foreach (Sim s in grown)
            {
                InteractionTestResult r = KwGreetRule(s, sKwSims[0], social), r2 = KwGreetRule(s, sKwSims[1], social);
                bool busy = KwStarBusy(s);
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
                c.OnSimReactedNoticedCelebrityPositive(sKwSims[0], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                c.OnSimReactedNoticedCelebrityPositive(sKwSims[1], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                one = KwCount(sKwSims[0], social, star);
                two = KwCount(sKwSims[1], social, star);
                low = sKwGreeting == null || sKwGreeting.GetPriority().Level == InteractionPriorityLevel.Autonomous;
                // as with a mod that allows the greeting on its own: EA's order works then, and must still come
                counted = PatchCounters()[kKwFan] + PatchCounters()[kKwFan + 1];
                mark.SetValue(data, true);
                c.OnSimReactedNoticedCelebrityPositive(sKwSims[1], star, ReactionTypes.Cheer, ReactionSpeed.NowOrLater, true);
                own = KwCount(sKwSims[1], social, star) - two;
                counted = PatchCounters()[kKwFan] + PatchCounters()[kKwFan + 1] - counted;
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

        public static object FansGreetCheck(string what) { return KwCheck("fansgreet", what, kKwFan, KwFanStep); }

        // ---- catpresentagain: a cat brings a feather to a Sim with two orders ------------------------------------------------

        static string KwCatStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwGrown(me);
                Sim near = grown.Count > 0 ? grown[0] : me, human = KwNpc(near), pet = human == null ? null : KwCat(human);
                sKwPrey = pet == null ? null : GlobalFunctions.CreateObjectOutOfWorld("catHuntColorfulFeather", ProductVersion.EP5) as GameObject;
                ICatPrey feather = sKwPrey as ICatPrey;
                if (feather == null) return "test Sims ready False (cat " + (pet != null) + ", feather False)";
                sKwPrey.AddToWorld();
                KwPlace(sKwPrey, human);
                feather.CatHuntingComponent.SetCatcher(pet);
                feather.CatHuntingComponent.IsUnconscious = true;
                Sims3.Gameplay.Skills.Skill hunt = pet.SkillManager.AddElement(Sims3.Gameplay.Skills.SkillNames.CatHunting);  // the tuning asks for level 1
                if (hunt != null && hunt.SkillLevel < 1) hunt.ForceSkillLevelUp(1);
                KwLiking(pet, human, 20f);
                for (int i = 0; i < 2; i++) human.InteractionQueue.Add(KwWait.Singleton.CreateInstance(human, human, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
                return "test Sims ready " + (KwCount(human, typeof(KwWait.Definition)) == 2);
            }
            ICatPrey prey = sKwPrey as ICatPrey;
            if (sKwSims.Count != 2 || prey == null || sKwPrey.HasBeenDestroyed) return "no test Sims or feather; verdict: SETUP";
            Sim who = sKwSims[0], cat = sKwSims[1];
            int orders = KwCount(who, typeof(KwWait.Definition));
            if (what == "bring")
            {
                InteractionInstance i = ((InteractionDefinition)sKwPresent.GetField("Singleton", kKwStatic).GetValue(null)).CreateInstance(prey, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sKwPresent.GetField("mSimToPresent", kInstAll).SetValue(i, who);  // the Sim the player chose
                InteractionTestResult why = KwWhy(i);
                return "her orders " + orders + ", the cat's order taken " + cat.InteractionQueue.Add(i) + " (" + why + ")";
            }
            if (what != "look") return "not found; verdict: SETUP";
            int[] c = PatchCounters();
            bool shown = (bool)sKwShown.GetValue(prey.CatHuntingComponent), again = c[kKwCat + 1] == 1;
            int left = KwCount(cat, sKwPresent.GetNestedType("Definition", BindingFlags.NonPublic | BindingFlags.Public));
            string line = "cat done " + (left == 0) + ", her orders " + orders + ", nobody reacted " + (again || c[kKwCat] == 1) + ", can be presented again " + !shown;
            if (left > 0) return line + "; verdict: WAIT";
            return line + "; verdict: " + (orders < 2 || (!again && c[kKwCat] == 0) ? "SETUP, the cat did not get there or she had time" : shown ? "BROKEN" : "FIXED");
        }

        public static object CatPresentAgainCheck(string what) { return KwCheck("catpresentagain", what, kKwCat, KwCatStep); }

        // ---- giftfunds: donations of a test Sim in one step, then two gifts of all the family has ------------------------------

        static InteractionDefinition KwSum(Type def, int cost)
        {
            return (InteractionDefinition)def.GetConstructor(new Type[] { typeof(string), typeof(int), typeof(string[]) }).Invoke(new object[] { "test", cost, null });
        }

        // EA's half hour in the city hall, over at once. paid: what left the funds; told: what the record for the statue was told.
        static void KwDonate(Sim s, CityHall hall, int funds, int cost, out int paid, out float told)
        {
            float sum = 0f;
            EventListener ear = EventTracker.AddListener(EventTypeId.kDonatedToPlanTheFuture, delegate(Event e) { IncrementalEvent n = e as IncrementalEvent; if (n != null && e.Actor == s) sum += n.Increment; return ListenerAction.Keep; });
            InteractionInstance i = KwSum(sKwDonateDef, cost).CreateInstance(hall, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            try
            {
                s.Household.SetFamilyFunds(funds, false);
                s.AddExitReason(ExitReason.Finished);
                ((KwRun)Bind(typeof(KwRun), i, typeof(CityHall.DonateToPlanTheFutureFund).GetMethod("InRabbitHole", kInstAll)))();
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

        static string KwGiftStep(string what, Sim me)
        {
            if (what == "make")
            {
                List<Sim> grown = KwGrown(me);
                if (grown.Count == 0) return "no grown Sim of the family at home; verdict: SETUP";
                sKwGiver = grown[0];
                return "test Sims ready " + (KwNpc(sKwGiver) != null);
            }
            if (sKwSims.Count != 1 || sKwGiver == null || sKwGiver.HasBeenDestroyed) return "no test Sims; verdict: SETUP";
            Sim other = sKwSims[0];
            if (what == "donate")
            {
                CityHall[] halls = Sims3.Gameplay.Queries.GetObjects<CityHall>();
                if (halls.Length == 0) return "no city hall; verdict: SETUP";
                int had = other.Household.FamilyFunds, p1, p2;
                float t1, t2;
                try
                {
                    KwDonate(other, halls[0], 20000, 1000, out p1, out t1);
                    KwDonate(other, halls[0], 500, 10000, out p2, out t2);
                }
                finally { other.Household.SetFamilyFunds(had, false); }
                return "1000 with 20000 there: paid " + p1 + " counted " + t1 + "; 10000 with 500 there: paid " + p2 + " counted " + t2 + "; verdict: "
                    + (p1 != 1000 || t1 != 1000f ? "WRONG" : t2 > p2 ? "BROKEN" : p2 == 0 && t2 == 0f ? "FIXED" : "WRONG");
            }
            int left = KwCount(sKwGiver, sKwGiveDef);
            if (what == "give")
            {
                int[] sums = (int[])sKwSums.GetValue(null);
                int cost = sums[sums.Length - 1];
                sKwHad = sKwGiver.Household.FamilyFunds;
                sKwOther = other.Household.FamilyFunds;
                KwLiking(sKwGiver, other, 0f);
                sKwLikedBefore = sKwLikedOnce = Relationship.Get(sKwGiver, other, true).LTR.Liking;
                sKwGiver.InteractionQueue.CancelAllInteractions();
                sKwGiver.Household.SetFamilyFunds(cost, false);
                // the game offers the gift only with this moodlet
                if (!sKwGiver.BuffManager.HasElement(BuffNames.HonoredPhilanthropist)) sKwThanked = sKwGiver.BuffManager.AddElement(BuffNames.HonoredPhilanthropist, Origin.None);
                int n = 0;
                string why = "";
                for (int i = 0; i < 2; i++)
                {
                    InteractionInstance gift = KwSum(sKwGiveDef, cost).CreateInstance(other, sKwGiver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    why = " (" + KwWhy(gift) + ")";
                    if (sKwGiver.InteractionQueue.Add(gift)) n++;
                    if (i == 0 && !sKwGiver.InteractionQueue.Add(KwNote.Singleton.CreateInstance(sKwGiver, sKwGiver, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return "the note between the gifts was refused; verdict: SETUP";
                }
                return "the family has one gift of " + cost + ", gifts ordered " + n + why;
            }
            if (what != "look" || sKwHad < 0) return "not found; verdict: SETUP";
            int[] all = (int[])sKwSums.GetValue(null);
            int got = other.Household.FamilyFunds - sKwOther, one = all[all.Length - 1];
            float once = sKwLikedOnce - sKwLikedBefore, twice = Relationship.Get(sKwGiver, other, true).LTR.Liking - sKwLikedOnce;
            bool up = once > 1f, upAgain = twice > 1f;  // traits change EA's 15 a little; 1 is room for what fades in between
            bool free = KwCount(other, Sim.BeGivenSimoleons.Singleton.GetType()) == 0;
            string line = "gifts waiting " + left + ", the other family got " + got + ", ours has " + sKwGiver.Household.FamilyFunds + ", liking up after the first " + up + ", after the second " + upAgain + ", the other Sim is free " + free;
            if (left > 0 || !free) return line + "; verdict: WAIT";
            return line + "; verdict: " + (got < one ? "SETUP, no gift arrived" : !up ? "SETUP, the first gift raised nothing (" + once.ToString("0.0") + ")"
                : got == 2 * one && upAgain ? "BROKEN" : got == one && !upAgain && PatchCounters()[kKwGift + 1] == 2 ? "FIXED" : "WRONG");
        }

        public static object GiftFundsCheck(string what) { return KwCheck("giftfunds", what, kKwGift, KwGiftStep); }
    }
}
