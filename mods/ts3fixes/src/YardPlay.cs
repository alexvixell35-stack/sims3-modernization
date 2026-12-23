using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Toys, time-outs and bake sales (docs/12261). All ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   catchguests     [115493-115495] a greeted guest can be asked to play catch, as at the seesaw
    //   timeoutneeds    [115496-115498] a child who leaves a time-out for an extreme need or a fire is not punished for it
    //   bakesalestay    [115499-115501] the player's Sim is not sent home after buying nothing at a bake sale
    //   toyfootprint    [115502-115504] the peg box and the xylophone free their floor again after a failed start
    //   bakesalereturn  [115505-115507] a seller who won the fight over the bake sale goes back to the table
    public static partial class Fixes
    {
        const int kYrdCatch = 115493, kYrdTime = 115496, kYrdStay = 115499, kYrdToy = 115502, kYrdBack = 115505;
        const float kYrdLookMinutes = 1f;  // our number: how often the end of the fight is looked for
        const BindingFlags kYrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sYrdPick = typeof(PlayCatchObject).GetNestedType("PlayCatchPickUpBall", kYrdAll),
            sYrdPegPlay = typeof(ToyPegBox).GetNestedType("Play", kYrdAll), sYrdPegWith = typeof(ToyPegBox).GetNestedType("PlayWith", kYrdAll),
            sYrdXylPlay = typeof(Xylophone).GetNestedType("Play", kYrdAll), sYrdXylWith = typeof(Xylophone).GetNestedType("PlayWith", kYrdAll),
            sYrdTend = typeof(BakeSaleTable).GetNestedType("TendTable", kYrdAll);
        static readonly FieldInfo sYrdFar = typeof(PlayCatchObject).GetField("kMaxDistanceToAsk", kYrdAll),
            sYrdOwner = typeof(Punishment).GetField("mOwner", kYrdAll),
            sYrdPegs = YrdField(sYrdPegPlay, "PegBoxPegs"), sYrdRanPP = YrdField(sYrdPegPlay, "mbHasRun"), sYrdRanPW = YrdField(sYrdPegWith, "mbHasRun"),
            sYrdRanXP = YrdField(sYrdXylPlay, "mbHasRun"), sYrdRanXW = YrdField(sYrdXylWith, "mbHasRun"),
            sYrdTendOne = YrdField(sYrdTend, "Singleton");
        static readonly MethodInfo sYrdCan = typeof(PlayCatchObject).GetMethod("CanPlayCatch", kYrdAll);

        static FieldInfo YrdField(Type t, string name) { return t == null ? null : t.GetField(name, kYrdAll); }

        static void ApplyYardPlay()
        {
            if (ShortcutOn("catchguests"))
            {
                if (sYrdPick == null || sYrdFar == null || sYrdCan == null) AppliedLog().Add("catchguests: not found: PlayCatchObject+PlayCatchPickUpBall, kMaxDistanceToAsk or CanPlayCatch");
                else Patch(sYrdPick, "GetValidCatchCandidates", new Type[] { typeof(Sim), typeof(PlayCatchObject), typeof(bool) }, typeof(YrdCatchHook), "CatchHook", "CatchOrig");
            }
            if (ShortcutOn("timeoutneeds"))
            {
                if (sYrdOwner == null) AppliedLog().Add("timeoutneeds: not found: Punishment.mOwner");
                else Patch(typeof(Punishment), "ApplyDeviantBehavior", new Type[] { typeof(Punishment.DeviantBehaviorType) }, typeof(YrdTimeHook), "TimeHook", "TimeOrig");
            }
            if (ShortcutOn("bakesalestay"))
                Patch(typeof(BakeSaleTable.BrowseOrPurchaseFromSim), "Run", Type.EmptyTypes, typeof(YrdStayHook), "StayHook", "StayOrig");
            if (ShortcutOn("toyfootprint"))
            {
                if (sYrdPegs == null || sYrdRanPP == null || sYrdRanPW == null || sYrdRanXP == null || sYrdRanXW == null) AppliedLog().Add("toyfootprint: not found: mbHasRun or PegBoxPegs");
                else
                {
                    Patch(sYrdPegPlay, "Cleanup", Type.EmptyTypes, typeof(YrdPegPlayHook), "PegPlayHook", "PegPlayOrig");
                    Patch(sYrdPegWith, "Cleanup", Type.EmptyTypes, typeof(YrdPegWithHook), "PegWithHook", "PegWithOrig");
                    Patch(sYrdXylPlay, "Cleanup", Type.EmptyTypes, typeof(YrdXylPlayHook), "XylPlayHook", "XylPlayOrig");
                    Patch(sYrdXylWith, "Cleanup", Type.EmptyTypes, typeof(YrdXylWithHook), "XylWithHook", "XylWithOrig");
                }
            }
            if (ShortcutOn("bakesalereturn"))
            {
                if (sYrdTendOne == null) AppliedLog().Add("bakesalereturn: not found: BakeSaleTable+TendTable.Singleton");
                else Patch(typeof(BakeSaleTable.ArgueWithBully), "Run", Type.EmptyTypes, typeof(YrdArgueHook), "ArgueHook", "ArgueOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Who may be asked: the seesaw's rule.
        internal static bool YrdMayAsk(bool community, bool family, bool household, bool greeted) { return community || family || household && greeted; }

        // Left the time-out for something else, not because the player cancelled it, and in need or with a fire on the lot.
        internal static bool YrdExcused(bool cancelled, bool interrupted, bool distress, bool fire) { return !cancelled && interrupted && (distress || fire); }

        // The floor is blocked by a start that failed: never ran, blocked, and nobody plays there.
        internal static bool YrdStuck(bool ran, bool blocked, bool played) { return !ran && blocked && !played; }

        static void YrdError(int slot, string sw, Exception e)
        {
            int[] c = PatchCounters();
            if (c[slot]++ < 5) DiagLine(sw + ": " + e.GetType().Name + ": " + e.Message);
        }

        // ---- catchguests ----------------------------------------------------------------------------------------------------

        // EA's list has "not greeted" where the seesaw's has "greeted": take out who stands outside, add who was let in. The other tests are EA's.
        static List<Sim> YrdPartners(List<Sim> ea, Sim a, PlayCatchObject ball, bool auto)
        {
            Lot lot = a.LotCurrent;
            if (lot.IsCommunityLot) return ea;
            List<Sim> list = new List<Sim>();
            foreach (Sim s in ea) if (YrdMayAsk(false, s.Household == a.Household, s.Household != null, s.IsGreetedOnLot(lot))) list.Add(s);
            bool other = list.Count != ea.Count;
            float far = (float)sYrdFar.GetValue(null);
            foreach (Sim s in lot.GetAllActors())
            {
                if (s == a || ea.Contains(s) || s.Household == null || s.Household == a.Household || !s.IsGreetedOnLot(lot)) continue;
                if (!s.SimDescription.ChildOrAbove || s.GetDistanceToObject(a) > far) continue;
                GreyedOutTooltipCallback tip = null;
                if (!IUtil.IsPass(SocialInteractionA.Definition.CanSocializeWith(s.IsADogSpecies ? "Play Catch With Dog" : "Play Catch", a, s, auto, ref tip))) continue;
                if (!(bool)sYrdCan.Invoke(ball, new object[] { s })) continue;
                list.Add(s);
                other = true;
            }
            if (!other) return ea;
            int[] c = PatchCounters();
            if (!ShortcutOn("catchguests")) { c[kYrdCatch]++; return ea; }
            c[kYrdCatch + 1]++;
            return list;
        }

        public class YrdCatchHook
        {
            public static List<Sim> CatchHook(Sim simA, PlayCatchObject target, bool isAutonomous)
            {
                List<Sim> ea = CatchOrig(simA, target, isAutonomous);
                try { return YrdPartners(ea, simA, target, isAutonomous); }
                catch (ResetException) { throw; }
                catch (Exception e) { YrdError(kYrdCatch + 2, "catchguests", e); return ea; }
            }
            public static List<Sim> CatchOrig(Sim simA, PlayCatchObject target, bool isAutonomous) { return null; }
        }

        // ---- timeoutneeds ---------------------------------------------------------------------------------------------------

        // Called by EA from the time-out itself, while the reason why it ended is still set. Need or fire: EA's own pair (HorseBeingLedPosture).
        static bool YrdLetOff(Punishment p, Punishment.DeviantBehaviorType type)
        {
            if (type != Punishment.DeviantBehaviorType.BreakTimeOut) return false;
            Sim s = sYrdOwner.GetValue(p) as Sim;
            if (s == null || !YrdExcused(s.HasExitReason(ExitReason.UserCanceled), s.HasExitReason(ExitReason.HigherPriorityNext),
                s.Motives != null && s.Motives.InMotiveDistress, s.LotCurrent != null && s.LotCurrent.IsFireOnLot())) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("timeoutneeds")) { c[kYrdTime]++; return false; }
            c[kYrdTime + 1]++;
            return true;
        }

        public class YrdTimeHook
        {
            public void TimeHook(Punishment.DeviantBehaviorType type)
            {
                bool off = false;
                try { off = YrdLetOff((Punishment)(object)this, type); }
                catch (ResetException) { throw; }
                catch (Exception e) { YrdError(kYrdTime + 2, "timeoutneeds", e); }
                if (!off) TimeOrig(type);
            }
            public void TimeOrig(Punishment.DeviantBehaviorType type) { }
        }

        // ---- bakesalestay ---------------------------------------------------------------------------------------------------

        // EA's order home, as MakeSimGoHome gives it to a Sim of the player. The player's own order has another priority.
        static InteractionInstance YrdSentHome(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i.InteractionDefinition == GoHome.Singleton && i.GetPriority().Level == InteractionPriorityLevel.NonCriticalNPCBehavior) return i;
            return null;
        }

        public class YrdStayHook
        {
            public bool StayHook()
            {
                BakeSaleTable.BrowseOrPurchaseFromSim me = (BakeSaleTable.BrowseOrPurchaseFromSim)(object)this;
                Sim buyer = me.IsMaster ? me.Target : null;
                bool mine = buyer != null && buyer.IsSelectable && me.BakedGood == null;
                InteractionInstance before = mine ? YrdSentHome(buyer) : null;
                bool ok = StayOrig();
                if (!mine || before != null) return ok;
                try
                {
                    // EA sends him home in its last line: nothing has run since
                    InteractionInstance home = me.BakedGood != null || buyer.HasBeenDestroyed || buyer.InteractionQueue == null ? null : YrdSentHome(buyer);
                    if (home != null)
                    {
                        int[] c = PatchCounters();
                        if (!ShortcutOn("bakesalestay")) c[kYrdStay]++;
                        else { buyer.InteractionQueue.CancelInteraction(home, false); c[kYrdStay + 1]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { YrdError(kYrdStay + 2, "bakesalestay", e); }
                return ok;
            }
            public bool StayOrig() { return false; }
        }

        // ---- toyfootprint ---------------------------------------------------------------------------------------------------

        // EA blocks the floor also when a Sim could not be pushed away, and frees it only after a start that worked. The toddler's side is in use
        // while the toy has a toddler, the adult's side while anybody but him uses the toy.
        static void YrdFree(object order, FieldInfo hasRun, bool adultSide, FieldInfo pegs)
        {
            try
            {
                if ((bool)hasRun.GetValue(order)) return;
                InteractionInstance i = (InteractionInstance)order;
                GameObject toy = i.Target as GameObject;
                if (toy == null || toy.HasBeenDestroyed) return;
                ToyPegBox box = toy as ToyPegBox;
                Sim toddler = box != null ? box.CurrentToddler : ((Xylophone)toy).CurrentToddler;
                bool played = toddler != null;
                if (adultSide)
                {
                    played = false;
                    foreach (Sim s in toy.ActorsUsingMe) if (s != toddler) played = true;
                }
                // A second order that is cancelled while it waits is cleaned up too: the same Sim's running order keeps its floor.
                InteractionInstance now = i.InstanceActor == null ? null : i.InstanceActor.CurrentInteraction;
                if (now != null && now != i && now.Target == toy) played = true;
                uint side = adultSide ? ToyPegBox.kAdultFootprintName : ToyPegBox.kToddlerFootprintName;
                bool stuck = YrdStuck(false, toy.IsFootprintEnabled(side), played);
                GameObject lost = pegs == null ? null : pegs.GetValue(order) as GameObject;
                if (!stuck && lost == null) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("toyfootprint")) { c[kYrdToy]++; return; }
                if (stuck) toy.DisableFootprint(side);
                if (lost != null) { pegs.SetValue(order, null); lost.Destroy(); }
                c[kYrdToy + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { YrdError(kYrdToy + 2, "toyfootprint", e); }
        }

        public class YrdPegPlayHook
        {
            public void PegPlayHook() { YrdFree(this, sYrdRanPP, false, sYrdPegs); PegPlayOrig(); }
            public void PegPlayOrig() { }
        }

        public class YrdPegWithHook
        {
            public void PegWithHook() { YrdFree(this, sYrdRanPW, true, null); PegWithOrig(); }
            public void PegWithOrig() { }
        }

        public class YrdXylPlayHook
        {
            public void XylPlayHook() { YrdFree(this, sYrdRanXP, false, null); XylPlayOrig(); }
            public void XylPlayOrig() { }
        }

        public class YrdXylWithHook
        {
            public void XylWithHook() { YrdFree(this, sYrdRanXW, true, null); XylWithOrig(); }
            public void XylWithOrig() { }
        }

        // ---- bakesalereturn -------------------------------------------------------------------------------------------------

        // The quarrel has no posture of its own, so EA stands the seller up before it and sends a seller who gave in back to the table. After a
        // fight nobody does. The end of the fight is waited for in a task that is not saved: after a load the seller stands around, as in EA's game.
        public class YrdArgueHook
        {
            public bool ArgueHook()
            {
                bool ok = ArgueOrig();
                try
                {
                    BakeSaleTable.ArgueWithBully me = (BakeSaleTable.ArgueWithBully)(object)this;
                    if (ok && me.IsMaster) YrdAfterFight(me.Actor, me.Target, me.Table);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { YrdError(kYrdBack + 2, "bakesalereturn", e); }
                return ok;
            }
            public bool ArgueOrig() { return false; }
        }

        static void YrdAfterFight(Sim seller, Sim bully, BakeSaleTable table)
        {
            if (seller == null || bully == null || table == null || bully.InteractionQueue == null) return;
            InteractionInstance fight = null;
            bool won = false;  // EA sends the loser home; a bully who wins gets the money instead
            foreach (InteractionInstance i in bully.InteractionQueue.InteractionList)
            {
                if (i is SituationSocial && i.Target == seller) fight = i;
                if (i is GoHome && i.Hidden) won = true;
            }
            if (fight == null || !won) return;
            if (!ShortcutOn("bakesalereturn")) { PatchCounters()[kYrdBack]++; return; }
            Simulator.AddObject(new LoopTask(delegate { YrdWaitFight(seller, bully, table, fight); }));
        }

        static void YrdWaitFight(Sim seller, Sim bully, BakeSaleTable table, InteractionInstance fight)
        {
            try
            {
                while (YrdFighting(seller, bully, fight)) Simulator.Sleep((uint)SimClock.ConvertToTicks(kYrdLookMinutes, TimeUnit.Minutes));
                if (seller.HasBeenDestroyed || seller.InteractionQueue == null || table.HasBeenDestroyed || table.HasSeller || seller.LotCurrent != table.LotCurrent) return;
                foreach (InteractionInstance i in seller.InteractionQueue.InteractionList) if (!i.Autonomous) return;  // he has another order
                InteractionDefinition tend = sYrdTendOne.GetValue(null) as InteractionDefinition;
                InteractionInstance back = tend.CreateInstance(table, seller, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (back != null && seller.InteractionQueue.Add(back)) PatchCounters()[kYrdBack + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { YrdError(kYrdBack + 2, "bakesalereturn", e); }
        }

        static bool YrdFighting(Sim seller, Sim bully, InteractionInstance fight)
        {
            if (seller.HasBeenDestroyed || seller.InteractionQueue == null) return false;
            if (!bully.HasBeenDestroyed && bully.InteractionQueue != null && bully.InteractionQueue.HasInteraction(fight)) return true;
            foreach (InteractionInstance i in seller.InteractionQueue.InteractionList) if (i is SocialInteractionB && i.Target == bully) return true;  // his half of it
            return false;
        }
    }
}
