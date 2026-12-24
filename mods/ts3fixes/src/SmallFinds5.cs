using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Rewards;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12337: small finds, fifth part. Read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   robotclapend     [117501-117503] ON: a Sim stops watching a Plumbot that no longer dances
    //   devicedoorstep   [117504-117506] ON: the order with the mysterious key counts as done once the key is used and the device is open
    //   sciencefairprize [117507-117509] OFF: the Science Fair pays the cash its win text promises; the amount is borrowed from two other tasks
    public static partial class Fixes
    {
        const int kSfvqClap = 117501, kSfvqDoor = 117504, kSfvqPrize = 117507;
        const BindingFlags kSfvqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sSfvqKeyOrder = typeof(MysteriousDeviceDoor).GetNestedType("InsertMysteriousKey", kSfvqAll);
        static readonly FieldInfo sSfvqOpened = sSfvqKeyOrder == null ? null : sSfvqKeyOrder.GetField("mOpenedDoor", kSfvqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool SfvqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SfvqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplySmallFinds5()
        {
            Patch(typeof(Sim.WatchRobotDance), "Run", Type.EmptyTypes, typeof(SfvqWatchHook), "Hook", "Orig");
            Patch(typeof(Sim.WatchRobotDance), "WatchLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SfvqWatchLoopHook), "Hook", "Orig");
            if (sSfvqOpened != null) Patch(sSfvqKeyOrder, "Run", Type.EmptyTypes, typeof(SfvqKeyHook), "Hook", "Orig");
            else AppliedLog().Add("devicedoorstep: MysteriousDeviceDoor.InsertMysteriousKey.mOpenedDoor not found, not patched");
            Patch(typeof(Opportunity), "ShowCompletionText", new Type[] { typeof(bool), typeof(string) }, typeof(SfvqWinHook), "Hook", "Orig");
        }

        // ---- robotclapend

        static bool SfvqDances(Sim bot)
        {
            return bot != null && !bot.HasBeenDestroyed && bot.InteractionQueue != null && bot.InteractionQueue.GetCurrentInteraction() is Sim.RobotDance;
        }

        // The dance is over before the watching starts: the order ends and does not count, there was nothing to see.
        public class SfvqWatchHook
        {
            protected bool Hook()
            {
                try
                {
                    // the switch off: the first look of the loop counts it
                    if (ShortcutOn("robotclapend") && !SfvqDances(((InteractionInstance<Sim, Sim>)(object)this).Target))
                    {
                        PatchCounters()[kSfvqClap + 1]++;
                        return false;
                    }
                }
                catch (Exception e) { SfvqError("robotclapend", kSfvqClap, e); }
                return Orig();
            }
            protected bool Orig() { return false; }  // receives Sim.WatchRobotDance.Run's original body
        }

        // The watching began while the Plumbot was still taking its bow, after EA's word to the watcher: he has seen the end of the dance, so the order ends as done.
        public class SfvqWatchLoopHook
        {
            public void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                try
                {
                    InteractionInstance<Sim, Sim> order = (InteractionInstance<Sim, Sim>)(object)this;
                    if (!SfvqDances(order.Target) && SfvqCase("robotclapend", kSfvqClap))  // off: counts every look
                    {
                        order.Actor.AddExitReason(ExitReason.Finished);
                        return;
                    }
                }
                catch (Exception e) { SfvqError("robotclapend", kSfvqClap, e); }
                Orig(smc, ld);
            }
            public void Orig(StateMachineClient smc, InteractionInstance.LoopData ld) { }  // receives Sim.WatchRobotDance.WatchLoop's original body
        }

        // ---- devicedoorstep

        // EA sets mOpenedDoor to false at the start of the order and to true when the device stands open; the key is destroyed right after.
        public class SfvqKeyHook
        {
            protected bool Hook()
            {
                bool walkedIn = Orig();
                if (walkedIn) return true;
                try { return (bool)sSfvqOpened.GetValue(this) && SfvqCase("devicedoorstep", kSfvqDoor); }
                catch (Exception e) { SfvqError("devicedoorstep", kSfvqDoor, e); return false; }
            }
            protected bool Orig() { return false; }  // receives MysteriousDeviceDoor.InsertMysteriousKey.Run's original body
        }

        // ---- sciencefairprize

        static RewardInfo SfvqMoney(ArrayList rewards)
        {
            if (rewards == null) return null;
            foreach (object x in rewards)
            {
                RewardInfo r = x as RewardInfo;
                if (r != null && r.mType == RewardType.Money) return r;
            }
            return null;
        }

        // What the two other science tasks that pay cash give in the loaded table (1000 as shipped, both). The smaller one when a mod made them differ.
        static int SfvqPrize()
        {
            int sum = 0;
            foreach (OpportunityNames n in new OpportunityNames[] { OpportunityNames.ScienceCareer_FixIt, OpportunityNames.ScienceCareer_NeedMoreFoodForAnimals })
            {
                Opportunity task = OpportunityManager.GetStaticOpportunity(n);
                RewardInfo money = task == null ? null : SfvqMoney(task.SharedData.mWinRewardsList);
                if (money != null && money.mAmount > 0 && (sum == 0 || money.mAmount < sum)) sum = money.mAmount;
            }
            return sum;
        }

        static void SfvqPay(Opportunity fair)
        {
            // money in the row, or a win function (EA's row has neither): a mod takes care of the prize
            if (fair.Guid != OpportunityNames.ScienceCareer_AttendScienceCompetition || fair.Actor == null
                || SfvqMoney(fair.SharedData.mWinRewardsList) != null || fair.SharedData.mWinCompletionDelegate != null) return;
            int sum = SfvqPrize();
            if (sum == 0 || !SfvqCase("sciencefairprize", kSfvqPrize)) return;
            RewardInfo cash = new RewardInfo();
            cash.mType = RewardType.Money;
            cash.mAmount = sum;
            ArrayList list = new ArrayList();
            list.Add(cash);
            string text = string.Empty;
            // EA's payment, with the traits and moodlets that raise a task's money
            RewardsManager.GiveRewards(list, fair.Actor, null, null, fair, Origin.FromCompletingOpportunity, ref text, false, false);
        }

        // EA calls this once per finished task, right after the rewards of its row.
        public class SfvqWinHook
        {
            public void Hook(bool opportunityWin, string rewardText)
            {
                if (opportunityWin)
                {
                    try { SfvqPay((Opportunity)(object)this); }
                    catch (Exception e) { SfvqError("sciencefairprize", kSfvqPrize, e); }
                }
                Orig(opportunityWin, rewardText);
            }
            public void Orig(bool opportunityWin, string rewardText) { }  // receives Opportunity.ShowCompletionText's original body
        }
    }
}
