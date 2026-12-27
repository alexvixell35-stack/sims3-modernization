using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four opportunity bugs (docs/12297), all ON by default. Nothing is completed for free, no tuning value changes. [verified, decompiled]
    //
    //   oppphotocount    [116423-116425] photos in a camera or phone are counted at every check, not only at the first one. would / fixed / errors
    //   oppstaylateagain [116426-116428] a stay-late opportunity still open at the next shift keeps the Sim until the end of overtime. would / fixed / errors
    //   oppdoubleall     [116429-116431] the "Opportunistic" reward doubles campus performance and band gig pay too. would / fixed / errors
    //   oppcheapest      [116432-116434] a hand-in without a sort order in EA's data takes the item of the lowest value first. would / fixed / errors
    public static partial class Fixes
    {
        const int kOpiPhoto = 116423, kOpiStay = 116426, kOpiDouble = 116429, kOpiCheap = 116432;
        const BindingFlags kOpiAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sOpiChanged = typeof(Opportunity).GetField("mInventoryChanged", kOpiAll);

        static void ApplyOppItems()
        {
            if (ShortcutOn("oppphotocount"))
            {
                if (sOpiChanged == null) AppliedLog().Add("oppphotocount: not found: Opportunity.mInventoryChanged");
                else Patch(typeof(Opportunity), "HasRequiredTurnInItemsInInventory", Type.EmptyTypes, typeof(OpiPhotoHook), "HasHook", "HasOrig");
            }
            if (ShortcutOn("oppstaylateagain")) Patch(typeof(WorkInRabbitHole), "BeforeEnteringRabbitHole", Type.EmptyTypes, typeof(OpiStayHook), "EnterHook", "EnterOrig");
            if (ShortcutOn("oppdoubleall"))
                Patch(typeof(RewardsManager), "GiveRewards", new Type[] { typeof(ArrayList), typeof(Sim), typeof(GameObject), typeof(List<IGameObject>), typeof(Opportunity), typeof(Origin), typeof(string).MakeByRefType() },
                    typeof(OpiRewardHook), "GiveHook", "GiveOrig");
            if (ShortcutOn("oppcheapest"))
                Patch(typeof(Inventory), "RemoveUpToNumberOfType", new Type[] { typeof(Type), typeof(int), typeof(ItemTestFunction), typeof(object), typeof(InventoryItemSortDelegate), typeof(bool) },
                    typeof(OpiTakeHook), "TakeHook", "TakeOrig");
        }

        // ---- oppphotocount ----

        // EA's NumValidTurnInItemsInInventory returns early when the cameras hold enough photos, without storing the number; the caller then marks the
        // number as up to date, so every later check reads the old one. The stored number is shared by all Sims with that opportunity, so it is not
        // written here: a camera opportunity is simply never marked as counted. That also covers a camera bought after accepting, which EA does not listen to.
        public class OpiPhotoHook
        {
            public bool HasHook()
            {
                bool has = HasOrig();
                try
                {
                    Opportunity o = (Opportunity)(object)this;
                    if (o.DestinationInventoryType != Opportunity.OpportunitySharedData.DestinationInventoryType.CameraInventory) return has;
                    bool on = ShortcutOn("oppphotocount");
                    if (has && OpiStale(o)) PatchCounters()[on ? kOpiPhoto + 1 : kOpiPhoto]++;
                    if (on) sOpiChanged.SetValue(this, true);
                }
                catch (Exception) { PatchCounters()[kOpiPhoto + 2]++; }
                return has;
            }
            public bool HasOrig() { return false; } // receives Opportunity.HasRequiredTurnInItemsInInventory
        }

        internal static bool OpiShort(int stored, int need) { return stored < need; }

        // The check said yes, and the stored number would make the next one say no.
        static bool OpiStale(Opportunity o)
        {
            List<Opportunity.OpportunitySharedData.RequiredItem> need = o.SharedData == null ? null : o.SharedData.mRequiredItems;
            if (need == null) return false;
            foreach (Opportunity.OpportunitySharedData.RequiredItem q in need) if (OpiShort(q.mNumItemsCollected, q.mTargetInteractionNumberItemsRequired)) return true;
            return false;
        }

        // ---- oppstaylateagain ----

        // The longer work stage as StayLateOpportunity.OnAdded sets it, for a shift that starts while the opportunity is still open. Special work days
        // and a Sim who arrives after the end of the shift are left to EA.
        internal static bool OpiStayWanted(bool open, bool special, float overtime, float hoursToEnd, float maxHours)
        {
            return open && !special && overtime > 0f && hoursToEnd <= maxHours;
        }

        static bool OpiStayOpen(Sim s)
        {
            OpportunityManager m = s == null ? null : s.OpportunityManager;
            if (m == null) return false;
            foreach (Opportunity o in m.List) if (o is IStayLateOpportunity) return true;
            return false;
        }

        internal static void OpiStay(WorkInRabbitHole work)
        {
            if (work == null || work.GetType() != typeof(WorkInRabbitHole)) return;
            Sim s = work.InstanceActor;
            Career job = s == null ? null : s.OccupationAsCareer;
            if (job == null || job.CurLevel == null || !OpiStayOpen(s)) return;
            float end = job.CurLevel.FinishTime(), max = job.DayLength + Career.kNumHoursEarlyCanShowUpForWork + job.OvertimeHours;
            if (!OpiStayWanted(true, job.IsSpecialWorkTime, job.OvertimeHours, SimClock.HoursUntil(end), max)) return;
            if (!ShortcutOn("oppstaylateagain")) { PatchCounters()[kOpiStay]++; return; }
            TimeOfDayStage late = new TimeOfDayStage(WorkInRabbitHole.LocalizeString("WorkPastShiftStage"), (end + job.OvertimeHours) % 24f, max);
            work.Stages = new List<Stage>(new Stage[] { late });
            work.ActiveStage = late;
            s.InteractionQueue.FireQueueChanged();
            PatchCounters()[kOpiStay + 1]++;
        }

        public class OpiStayHook
        {
            public bool EnterHook()
            {
                try { OpiStay((object)this as WorkInRabbitHole); }
                catch (Exception) { PatchCounters()[kOpiStay + 2]++; }
                return EnterOrig();
            }
            public bool EnterOrig() { return true; } // receives WorkInRabbitHole.BeforeEnteringRabbitHole
        }

        // ---- oppdoubleall ----

        // EA doubles the amount of every positive reward, but these two kinds read the single one: AddToCommodity adds mAmount, RockBandGigPay takes the pay
        // from mData. The hook hands EA's method a list with doubled copies of just these two, so nothing is doubled twice and EA's lists stay as they are.
        internal static string OpiPay(string pay, int factor)
        {
            string[] part = pay == null ? new string[0] : pay.Split(',');
            if (part.Length != 4) return pay;
            for (int i = 0; i < part.Length; i++)
            {
                int v;
                if (int.TryParse(part[i], out v) && v > 0) part[i] = (v * factor).ToString(CultureInfo.InvariantCulture);
            }
            return string.Join(",", part);
        }

        internal static RewardInfo OpiDouble(RewardInfo r, int factor)
        {
            if (r == null || factor <= 1) return r;
            int amount = r.mAmount;
            string data = r.mData;
            if (r.mType == RewardType.AddToCommodity && amount > 0) amount *= factor;
            else if (r.mType == RewardType.RockBandGigPay) data = OpiPay(data, factor);
            if (amount == r.mAmount && data == r.mData) return r;
            RewardInfo c = new RewardInfo();
            c.mType = r.mType; c.mAmount = amount; c.mGuid = r.mGuid; c.mData = data; c.mData2 = r.mData2; c.mData3 = r.mData3; c.mVariableDelegate = r.mVariableDelegate;
            return c;
        }

        internal static ArrayList OpiRewards(ArrayList list, Sim s, Opportunity o)
        {
            if (list == null || s == null || o == null || !s.HasTrait(TraitNames.Opportunistic)) return list;
            ArrayList made = new ArrayList();
            bool any = false;
            foreach (object x in list)
            {
                RewardInfo r = x as RewardInfo, d = OpiDouble(r, TraitTuning.OpportunisticRewardMultiplier);
                any |= !object.ReferenceEquals(r, d);
                made.Add(r == null ? x : d);
            }
            if (!any) return list;
            bool on = ShortcutOn("oppdoubleall");
            PatchCounters()[on ? kOpiDouble + 1 : kOpiDouble]++;
            return on ? made : list;
        }

        public static class OpiRewardHook
        {
            public static void GiveHook(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity, Origin origin, ref string rewardText)
            {
                ArrayList list = rewardsList;
                try { list = OpiRewards(rewardsList, Actor, opportunity); }
                catch (Exception) { list = rewardsList; PatchCounters()[kOpiDouble + 2]++; }
                GiveOrig(list, Actor, Target, objectList, opportunity, origin, ref rewardText);
            }
            public static void GiveOrig(ArrayList rewardsList, Sim Actor, GameObject Target, List<IGameObject> objectList, Opportunity opportunity, Origin origin, ref string rewardText) { } // receives RewardsManager.GiveRewards (seven arguments)
        }

        // ---- oppcheapest ----

        // The five celebrity contest entries of Late Night name no sort order either; there the better item may be meant, so they stay as they are.
        internal static bool OpiContest(string guid) { return guid.StartsWith("EP3_Celebrity_", StringComparison.Ordinal) && guid.EndsWith("Entry", StringComparison.Ordinal); }

        // A reward worked out from the items handed in: the dearer item pays more, so the order stays EA's.
        internal static bool OpiPaysByItem(ArrayList rewards)
        {
            if (rewards == null) return false;
            foreach (object x in rewards) { RewardInfo r = x as RewardInfo; if (r != null && r.mVariableDelegate != null) return true; }
            return false;
        }

        internal static bool OpiCheapWanted(Opportunity o)
        {
            Opportunity.OpportunitySharedData d = o == null ? null : o.SharedData;
            return d != null && !OpiContest(o.Guid.ToString()) && !OpiPaysByItem(d.mWinRewardsList) && !OpiPaysByItem(d.mLossRewardsList);
        }

        internal static int OpiByValue(InventoryItem x, InventoryItem y)
        {
            GameObject a = x.Object as GameObject, b = y.Object as GameObject;
            return (a == null ? 0 : a.Value).CompareTo(b == null ? 0 : b.Value);
        }

        public class OpiTakeHook
        {
            public List<IGameObject> TakeHook(Type t, int number, ItemTestFunction testFunction, object customData, InventoryItemSortDelegate sortFn, bool bDoDelete)
            {
                InventoryItemSortDelegate sort = sortFn;
                if (sortFn == null && number > 0 && customData is Pair<Opportunity, Opportunity.OpportunitySharedData.RequiredItem>)
                {
                    try
                    {
                        if (OpiCheapWanted(((Pair<Opportunity, Opportunity.OpportunitySharedData.RequiredItem>)customData).First))
                        {
                            bool on = ShortcutOn("oppcheapest");
                            if (on) sort = OpiByValue;
                            PatchCounters()[on ? kOpiCheap + 1 : kOpiCheap]++;
                        }
                    }
                    catch (Exception) { sort = sortFn; PatchCounters()[kOpiCheap + 2]++; }
                }
                return TakeOrig(t, number, testFunction, customData, sort, bDoDelete);
            }
            public List<IGameObject> TakeOrig(Type t, int number, ItemTestFunction testFunction, object customData, InventoryItemSortDelegate sortFn, bool bDoDelete) { return null; } // receives Inventory.RemoveUpToNumberOfType
        }
    }
}
