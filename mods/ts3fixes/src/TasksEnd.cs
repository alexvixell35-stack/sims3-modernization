using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Four actions that end with nothing (docs/12726). Each switch ON by default (EA bugs). No tuning change, nothing new in a save.
    //   eatwithothers  a task "eat at the restaurant" counts a meal in company and a meal at the outdoor tables too
    //   simfindersays  the Sim Finder leaves out who is there already, makes no Sim for nothing, and says when nobody comes
    //   cityhallaward  an award waiting at City Hall is handed over after the job was changed or quit as well, and its ceremony is held
    //   bareblessed    a blessing or Bloom does not make a plant ripe that has nothing on it
    // All hooks are always installed; the switches are read at each call.
    public static partial class Fixes
    {
        const int kTksMeal = 123930, kTksFind = 123940, kTksAward = 123950, kTksPlant = 123960;  // would / done / errors each
        const BindingFlags kTksAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sTksBless = typeof(OccultUnicorn).GetNestedType("UnicornBlessPlant", kTksAll),
            sTksBlessDef = sTksBless == null ? null : sTksBless.GetNestedType("BlessPlantDefinition", kTksAll),
            sTksBloom = typeof(Plant).GetNestedType("Bloom", kTksAll),
            sTksOutside = typeof(Bistro).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatOutside", false),
            sTksOutsideDef = sTksOutside == null ? null : sTksOutside.GetNestedType("EatOutsideDefinition", kTksAll);
        static readonly Type sTksHelper = typeof(RewardsManager.OccupationRewardInfo).GetNestedType("OccupationRewardInfoHelper", kTksAll);
        static readonly MethodInfo sTksSnap = typeof(RewardsManager.OccupationRewardInfo).GetMethod("SnapToDaytime", kTksAll);
        static readonly FieldInfo sTksTimer = typeof(HarvestPlant).GetField("mHarvestStateTimeoutAlarm", kTksAll);

        static bool TksHave(string sw, object m, string name)
        {
            if (m == null) AppliedLog().Add(sw + ": not found: " + name);
            return m != null;
        }

        static void ApplyTasksEnd()
        {
            if (TksHave("eatwithothers", sTksOutsideDef, "EatOutside.EatOutsideDefinition"))
            {
                Patch(typeof(Opportunity), "InteractionCompleteDelegate", new Type[] { typeof(Event) }, typeof(TksMealHook), "MealHook", "MealOrig");
                Patch(typeof(OpportunityInteractionCompleteListener), "InteractionOfType", new Type[] { typeof(InteractionDefinition) }, typeof(TksIconHook), "IconHook", "IconOrig");
            }
            Patch(typeof(SimFinderAppModel), "FindableSims", new Type[] { typeof(Sim) }, typeof(TksListHook), "ListHook", "ListOrig");
            Patch(typeof(SimFinderAppModel), "CreateTownieForVisit", new Type[] { typeof(Sim) }, typeof(TksMakeHook), "MakeHook", "MakeOrig");
            Patch(typeof(SimFinderAppModel), "FindASim", new Type[] { typeof(ObjectGuid) }, typeof(TksFindHook), "FindHook", "FindOrig");
            Patch(typeof(RewardsManager.OccupationRewardInfo), "ProcessEvent", new Type[] { typeof(Event) }, typeof(TksAwardHook), "AwardHook", "AwardOrig");
            if (TksHave("cityhallaward", sTksHelper, "OccupationRewardInfoHelper") && TksHave("cityhallaward", sTksSnap, "OccupationRewardInfo.SnapToDaytime"))
                Patch(sTksHelper, "StartCelebration", Type.EmptyTypes, typeof(TksDayHook), "DayHook", "DayOrig");
            if (TksHave("bareblessed", sTksBlessDef, "UnicornBlessPlant.BlessPlantDefinition") && TksHave("bareblessed", sTksBloom, "Plant.Bloom")
                && TksHave("bareblessed", sTksTimer, "HarvestPlant.mHarvestStateTimeoutAlarm"))
            {
                Patch(sTksBlessDef, "InteractionSpecificTest", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(TksAskHook), "AskHook", "AskOrig");
                Patch(sTksBless, "RunBehavior", Type.EmptyTypes, typeof(TksBlessHook), "BlessHook", "BlessOrig");
                Patch(sTksBloom, "DoBloomAndVFX", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(TksBloomHook), "BloomHook", "BloomOrig");
            }
        }

        // ---- eatwithothers ------------------------------------------------------------------------------------------------

        // A meal at a restaurant that EA has as a class of its own: with others, a date, a group or a pack, or at the tables outside.
        static bool TksOtherMeal(InteractionDefinition d)
        {
            if (d == null || d.GetType() == typeof(EatHere.Definition)) return false;
            return d is EatHere.Definition || sTksOutsideDef.IsInstanceOfType(d);
        }

        public class TksMealHook
        {
            // EA compares the classes exactly. A meal of another class is asked about once more as the plain one; which tasks
            // that ends stays EA's rule. Three tasks ask for a meal, and the text of none says "alone".
            public ListenerAction MealHook(Event e)
            {
                ListenerAction r = MealOrig(e);
                InteractionSuccessEvent s = e as InteractionSuccessEvent;
                if (r != ListenerAction.Keep || s == null || s.IOP == null || !TksOtherMeal(s.IOP.InteractionDefinition)) return r;
                int[] c = PatchCounters();
                try
                {
                    if (MealOrig(new InteractionSuccessEvent(e.Id, e.Actor, e.TargetObject, new InteractionObjectPair(EatHere.Singleton, e.TargetObject))) != ListenerAction.Remove) return r;
                    if (!ShortcutOn("eatwithothers")) { c[kTksMeal]++; return r; }
                    c[kTksMeal + 1]++;
                    return ListenerAction.Remove;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTksMeal + 2]++; return r; }
            }
            public ListenerAction MealOrig(Event e) { return ListenerAction.Keep; }
        }

        public class TksIconHook
        {
            // The mark of a task on the menu entry. Not counted: asked each time a menu opens.
            public bool IconHook(InteractionDefinition d)
            {
                return IconOrig(d) || TksOtherMeal(d) && ShortcutOn("eatwithothers") && IconOrig(EatHere.Singleton);
            }
            public bool IconOrig(InteractionDefinition d) { return false; }
        }

        // ---- simfindersays ------------------------------------------------------------------------------------------------

        static bool sTksLeftOut;   // this press: somebody was left out of the draw
        static Sim sTksGuest;      // this press: the townsperson made for it

        // FindASim sends the guest to the own home as a visitor, anywhere else as to a community lot.
        static bool TksHome(Sim me) { return me.LotCurrent == me.LotHome && !me.LotCurrent.IsCommunityLot; }

        // Would EA refuse the order to come? Only the refusals that hold for a stranger; guest null: one that is still to be made.
        static bool TksRefused(Sim me, Sim guest)
        {
            Lot lot = me.LotCurrent;
            if (lot == null) return true;
            if (!TksHome(me)) return guest == null ? lot.IsWorldLot : guest.LotCurrent == lot;
            // Greeted here: counts for the whole household of the guest, wherever he is now.
            if (guest != null && guest.IsGreetedOnLot(lot)) return true;
            if (guest != null && guest.LotCurrent == lot && !guest.IsOutside && guest.VirtualLotHome != lot) return true;
            return lot.IsCelebrityLot && NpcParty.TryGetNpcPartyOnLot(lot) == null && (guest == null || !lot.CanVisitCelebrityLot(guest));
        }

        static int TksOrders(Sim s, ulong finder)
        {
            int n = 0;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                VisitLot.Definition v = i.InteractionDefinition as VisitLot.Definition;
                GoToCommunityLot.Definition g = i.InteractionDefinition as GoToCommunityLot.Definition;
                if (v != null && v.mSimFinderActorID == finder || g != null && g.mSimFinderActorID == finder) n++;
            }
            return n;
        }

        // Orders to come to this Sim in the whole town, with those of a townsperson just made (who may not be in the list yet).
        static int TksOrders(ulong finder)
        {
            int n = 0;
            bool listed = false;
            foreach (Sim s in LotManager.Actors)
            {
                n += TksOrders(s, finder);
                if (s == sTksGuest) listed = true;
            }
            return listed ? n : n + TksOrders(sTksGuest, finder);
        }

        public class TksListHook
        {
            public List<Sim> ListHook(Sim actor)
            {
                List<Sim> r = ListOrig(actor);
                if (r == null || r.Count == 0 || !ShortcutOn("simfindersays")) return r;
                try
                {
                    for (int i = r.Count - 1; i >= 0; i--)
                        if (TksRefused(actor, r[i])) { r.RemoveAt(i); sTksLeftOut = true; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTksFind + 2]++; }
                return r;
            }
            public List<Sim> ListOrig(Sim actor) { return null; }
        }

        public class TksMakeHook
        {
            public Sim MakeHook(Sim simToVisit)
            {
                bool none = false;
                try { none = ShortcutOn("simfindersays") && TksRefused(simToVisit, null); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTksFind + 2]++; }
                return none ? null : sTksGuest = MakeOrig(simToVisit);
            }
            public Sim MakeOrig(Sim simToVisit) { return null; }
        }

        public class TksFindHook
        {
            public void FindHook(ObjectGuid simGuid)
            {
                int[] c = PatchCounters();
                Sim me = null;
                int before = 0;
                sTksLeftOut = false;
                sTksGuest = null;
                try
                {
                    me = GameObject.GetObject<Sim>(simGuid);
                    if (me != null) before = TksOrders(me.SimDescription.SimDescriptionId);
                }
                catch (ResetException) { throw; }
                catch (Exception) { me = null; c[kTksFind + 2]++; }
                FindOrig(simGuid);
                if (me == null) return;
                try
                {
                    bool comes = TksOrders(me.SimDescription.SimDescriptionId) > before;
                    if (!ShortcutOn("simfindersays")) { if (!comes) c[kTksFind]++; return; }
                    if (comes && !sTksLeftOut) return;
                    // "... couldn't find anything like that right now. Try again later."
                    if (!comes)
                        StyledNotification.Show(new StyledNotification.Format(Localization.LocalizeString(me.IsFemale, "Gameplay/Core/Terrain:NoCollectableFound", me), me.ObjectId, StyledNotification.NotificationStyle.kSystemMessage));
                    c[kTksFind + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTksFind + 2]++; }
                finally { sTksGuest = null; }
            }
            public void FindOrig(ObjectGuid simGuid) { }
        }

        // ---- cityhallaward ------------------------------------------------------------------------------------------------

        delegate float TksDaysFn(float days);

        // EA's words about an award, with the name of the profession it was earned in.
        static string TksText(RewardsManager.OccupationRewardInfo info, string key, Sim a)
        {
            string job = "";
            try { Occupation o = CareerManager.GetStaticOccupation(info.mOccupation); if (o != null) job = o.CareerName; }
            catch (ResetException) { throw; }
            catch (Exception) { }  // only a word of the text
            return Localization.LocalizeString(a.IsFemale, "Gameplay/Excel/Rewards/OccupationRewards:" + key, a,
                Localization.LocalizeString("Gameplay/Excel/Rewards/OccupationRewards:" + info.mAwardNameKey), job ?? "", info.mCount);
        }

        // The reward and EA's words of the presentation, in the name of the profession it was earned in. The points for an active
        // career are left out when he has another one now: they would go to the wrong job.
        static void TksGive(RewardsManager.OccupationRewardInfo info, Sim a)
        {
            bool other = a.Occupation != null && a.Occupation.Guid != info.mOccupation;
            ArrayList list = new ArrayList();
            foreach (RewardInfo r in new RewardInfo[] { info.mRewardInfo0, info.mRewardInfo1 })
                if (r != null && !(other && r.mType == RewardType.ActiveCareerPerformance)) list.Add(r);
            string got = null;
            RewardsManager.GiveRewards(list, a, null, null, null, Origin.None, ref got);
            string text = TksText(info, info.mAwardMessageKey, a);
            List<RabbitHole> halls = RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall);
            a.ShowTNSAndPlayStingIfSelectable(text, StyledNotification.NotificationStyle.kGameMessagePositive, halls != null && halls.Count > 0 ? halls[0].ObjectId : a.ObjectId, a.ObjectId, "sting_good_event");
        }

        public class TksAwardHook
        {
            // Sent when he takes an award, at the desk or at the ceremony. EA asks for the job first, and the desk drops the entry either way.
            public ListenerAction AwardHook(Event e)
            {
                if (e == null || e.Id != EventTypeId.kSimAcceptedReward) return AwardOrig(e);
                int[] c = PatchCounters();
                try
                {
                    RewardsManager.OccupationRewardInfo info = (RewardsManager.OccupationRewardInfo)(object)this;
                    GuidEvent<uint> g = e as GuidEvent<uint>;
                    Sim a = e.Actor as Sim;
                    if (g != null && a != null && g.Guid == info.mGuid)
                    {
                        Occupation o = a.Occupation;
                        if (o == null || o.Guid != info.mOccupation || o.Level < info.mMinLevel)
                        {
                            if (!ShortcutOn("cityhallaward")) c[kTksAward]++;
                            else
                            {
                                TksGive(info, a);
                                c[kTksAward + 1]++;
                                return ListenerAction.Keep;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTksAward + 2]++; return ListenerAction.Keep; }
                return AwardOrig(e);
            }
            public ListenerAction AwardOrig(Event e) { return ListenerAction.Keep; }
        }

        // The day of the ceremony for a Sim without a job: EA reads the name of his job for the notice and stops with an error,
        // so there is no ceremony and no award. Here EA's steps with the name of the old job. False: EA's own method runs.
        static bool TksDay(object helper)
        {
            Sim a = sTksHelper.GetField("Sim").GetValue(helper) as Sim;
            RewardsManager.OccupationRewardInfo info = sTksHelper.GetField("Reward").GetValue(helper) as RewardsManager.OccupationRewardInfo;
            Occupation job = sTksHelper.GetField("Occupation").GetValue(helper) as Occupation;
            if (a == null || a.HasBeenDestroyed || a.Occupation != null || info == null || job == null) return false;
            List<RabbitHole> halls = RabbitHole.GetRabbitHolesOfType(RabbitHoleType.CityHall);
            if (halls == null || halls.Count == 0) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("cityhallaward")) { c[kTksAward]++; return false; }
            ICityHall hall = RandomUtil.GetRandomObjectFromList(halls) as ICityHall;
            if (hall == null) return true;
            try
            {
                string text = TksText(info, info.mNotifyMessageKey, a);
                if (a.IsSelectable)
                    StyledNotification.Show(new StyledNotification.Format(text, ObjectGuid.InvalidObjectGuid, a.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive), job.CareerIconColored);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTksAward + 2]++; }  // the ceremony is held without the notice
            if (hall.CreateCelebration(a, (uint)sTksHelper.GetField("Guid").GetValue(helper))) { c[kTksAward + 1]++; return true; }
            // Something else is going on at City Hall: again as EA does. He has no work days, so tomorrow.
            float days = ((TksDaysFn)Bind(typeof(TksDaysFn), null, sTksSnap))(1f);
            AlarmManager.Global.AddAlarm(days, TimeUnit.Days, (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), helper, sTksHelper.GetMethod("StartCelebration")), "Start Celebration", AlarmType.AlwaysPersisted, a);
            return true;
        }

        public class TksDayHook
        {
            public void DayHook()
            {
                bool done;
                try { done = TksDay(this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTksAward + 2]++; return; }
                if (!done) DayOrig();
            }
            public void DayOrig() { }
        }

        // ---- bareblessed --------------------------------------------------------------------------------------------------

        // Ripe, alive, nothing hanging, no timer that ends the ripe state, not used up: nothing moves such a plant on. Money trees have rules of their own.
        static bool TksBare(HarvestPlant p)
        {
            if (p == null || p is MoneyTree || p.HasBeenDestroyed || !p.Alive || p.GrowthState != PlantGrowthState.Harvest || p.Barren || p.HarvestableDeletionInProgress || !p.CanProduceMoreHarvestables()) return false;
            foreach (Slot s in p.GetContainmentSlots()) if (p.GetContainedObject(s) != null) return false;
            return (AlarmHandle)sTksTimer.GetValue(p) == AlarmHandle.kInvalidHandle;
        }

        // Back to the stage it had, with the growth it had. Frost, bare trees and an unfed Omni Plant come out the same.
        static void TksAfter(Plant plant, bool alive, PlantGrowthState stage, float growth)
        {
            int[] c = PatchCounters();
            try
            {
                HarvestPlant p = plant as HarvestPlant;
                if (!alive || stage == PlantGrowthState.Harvest || !TksBare(p)) return;
                if (!ShortcutOn("bareblessed")) { c[kTksPlant]++; return; }
                p.SetGrowthState(stage);
                p.GrowthProgress = growth;
                c[kTksPlant + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTksPlant + 2]++; }
        }

        public class TksAskHook
        {
            // EA's Bloom refuses a full-grown Omni Plant. Here only one that has not been fed: a fed one bears fruit.
            public bool AskHook(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback why)
            {
                if (!AskOrig(a, target, isAutonomous, ref why)) return false;
                OmniPlant p = target as OmniPlant;
                return p == null || !p.Alive || p.GrowthState != PlantGrowthState.Mature || p.FedObject != null || !ShortcutOn("bareblessed");
            }
            public bool AskOrig(Sim a, GameObject target, bool isAutonomous, ref GreyedOutTooltipCallback why) { return false; }
        }

        public class TksBlessHook
        {
            public void BlessHook()
            {
                Plant p = ((InteractionInstance)(object)this).Target as Plant;
                bool alive = p != null && p.Alive;
                PlantGrowthState stage = p == null ? PlantGrowthState.Harvest : p.GrowthState;
                float growth = p == null ? 0f : p.GrowthProgress;
                BlessOrig();
                TksAfter(p, alive, stage, growth);
            }
            public void BlessOrig() { }
        }

        public class TksBloomHook
        {
            public void BloomHook(StateMachineClient sender, IEvent evt)
            {
                Plant p = ((InteractionInstance)(object)this).Target as Plant;
                bool alive = p != null && p.Alive;
                PlantGrowthState stage = p == null ? PlantGrowthState.Harvest : p.GrowthState;
                float growth = p == null ? 0f : p.GrowthProgress;
                BloomOrig(sender, evt);
                TksAfter(p, alive, stage, growth);
            }
            public void BloomOrig(StateMachineClient sender, IEvent evt) { }
        }
    }
}
