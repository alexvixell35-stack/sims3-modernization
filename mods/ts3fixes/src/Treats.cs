using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three EA bugs (docs/12671), each ON by default. No tuning change, nothing new in a save. Counters are would / fixed / errors.
    //
    //   juicepaid    [121720-121724] the proprietor of a show venue takes money and gives Juiced only when a glass was taken from the tray; a customer who
    //                called the order off is not asked again; the last glass of a tray can be taken
    //                ([121723] trays with one glass left, [121724] waits that were out of the customer's queue before the tray came)
    //   breathend    [121730-121732] the asked Sim wins a breath-holding contest although the loser has left the pool
    //   picnicplate  [121740-121742] a hungry Sim who serves a picnic basket on a picnic table takes a plate (hook: PicnicCamera.cs)
    public static partial class Fixes
    {
        const int kJpd = 121720, kBhe = 121730, kPpl = 121740;
        static readonly Type sBheType = typeof(Pool).GetNestedType("HoldBreath", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sBheCount = sBheType == null ? null : sBheType.GetField("mActorLoopCount", kInstAll),
            sBheLoops = sBheType == null ? null : sBheType.GetField("LoopCount", kInstAll),
            sBheWinner = sBheType == null ? null : sBheType.GetField("IsWinner", kInstAll),
            sBheX = sBheType == null ? null : sBheType.GetField("IsX", kInstAll);

        static void ApplyTreats()
        {
            Type[] loop = new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) };
            Patch(typeof(ShowStage.JuiceDelivery), "Run", Type.EmptyTypes, typeof(JpdRunHook), "RunHook", "RunOrig");
            Patch(typeof(BarAdvanced.WaitWithOrderedDrink), "Run", Type.EmptyTypes, typeof(JpdTrayHook), "RunHook", "RunOrig");
            Patch(typeof(BarAdvanced.WaitWithOrderedDrink), "WaitForOtherSims", loop, typeof(JpdTrayHook), "LoopHook", "LoopOrig");
            ApplyBreathEnd();
        }

        // ---- juicepaid -----------------------------------------------------------------------------------------------------

        // One round with the tray: the orders it began with, and how often each had been tried by then.
        class JpdRound { public Proprietor.CustomerList[] Orders; public int[] Tried; }
        static readonly Dictionary<Sim, JpdRound> sJpdRounds = new Dictionary<Sim, JpdRound>();

        // Apart from the hook: the hook waits during the whole round, and a save made then must not find a JpdRound among its locals.
        static void JpdOpen(Sim host)
        {
            Proprietor role = host == null || host.SimDescription == null ? null : host.SimDescription.AssignedRole as Proprietor;
            if (role == null) return;
            JpdRound round = new JpdRound();
            round.Orders = role.Customers.ToArray();
            round.Tried = new int[round.Orders.Length];
            for (int i = 0; i < round.Tried.Length; i++) if (round.Orders[i] != null) round.Tried[i] = round.Orders[i].mTimesTried;
            sJpdRounds[host] = round;
        }

        public class JpdRunHook
        {
            public bool RunHook()
            {
                Sim host = null;
                try
                {
                    host = ((ShowStage.JuiceDelivery)(object)this).Actor;
                    JpdOpen(host);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJpd + 2]++; }
                try { return RunOrig(); }
                finally { if (host != null) sJpdRounds.Remove(host); }
            }
            public bool RunOrig() { return false; } // receives ShowStage.JuiceDelivery.Run's original body
        }

        // The proprietor's round, not a bartender's tray (that one keeps a glass for the server and is right as it is).
        static bool JpdIsRound(BarAdvanced.WaitWithOrderedDrink t)
        {
            return t.SimOrderingADrinkFor != null && !t.ShouldDrinkAtEndOfInteracton && t.Actor != null && t.Actor.SimDescription != null && t.Actor.SimDescription.AssignedRole is Proprietor;
        }

        static int JpdGlasses(BarTray tray) { return tray == null ? 0 : tray.GetContainedObjectList<IGlass>(tray.GetContainmentSlots()).Count; }

        // Takes the called-off order from the list. A Sim can have two orders (an own one and a treat, or a new one made meanwhile): the one being served is the
        // first of this round that is still open and has not been tried yet.
        static void JpdDrop(Sim host, Sim customer)
        {
            JpdRound round;
            Proprietor role = host.SimDescription.AssignedRole as Proprietor;
            if (role == null) return;
            if (!sJpdRounds.TryGetValue(host, out round))  // the round began before this game was loaded
            {
                for (int i = 0; i < role.Customers.Count; i++)
                    if (role.Customers[i] != null && role.Customers[i].mCustomer == customer) { role.Customers.RemoveAt(i); return; }
                return;
            }
            for (int i = 0; i < round.Orders.Length; i++)
            {
                Proprietor.CustomerList o = round.Orders[i];
                if (o == null || o.mCustomer != customer || o.mTimesTried != round.Tried[i] || !role.Customers.Contains(o)) continue;
                role.Customers.Remove(o);
                return;
            }
        }

        // EA's result of "the tray was held out to this customer". EA says yes as soon as nobody waits any more, also when the customer called it off.
        static bool JpdServed(bool r, BarAdvanced.WaitWithOrderedDrink t, InteractionInstance wait, int before)
        {
            if (JpdGlasses(t.Target) < before) return r;
            // null: the wait left the queue before the tray came, and the game keeps no reason. Only the player's own Sims can be called off by a click; anybody else
            // was pushed out by something more urgent or could not get up, and is asked again.
            bool off = wait == null ? t.SimOrderingADrinkFor.IsSelectable : wait.Cancelled && wait.CancelledReason == ExitReason.UserCanceled;
            if (!r && !off) return r;  // EA's own failed try
            if (!ShortcutOn("juicepaid")) { PatchCounters()[kJpd]++; return r; }
            if (off) JpdDrop(t.Actor, t.SimOrderingADrinkFor);
            PatchCounters()[kJpd + 1]++;
            return false;
        }

        public class JpdTrayHook
        {
            public bool RunHook()
            {
                BarAdvanced.WaitWithOrderedDrink t = (BarAdvanced.WaitWithOrderedDrink)(object)this;
                bool round = false;
                int before = 0;
                InteractionInstance wait = null;
                try
                {
                    round = JpdIsRound(t);
                    if (round)
                    {
                        before = JpdGlasses(t.Target);
                        wait = t.LinkedInteractionInstance;
                        if (wait == null) PatchCounters()[kJpd + 4]++;
                        if (before == 1 && ShortcutOn("juicepaid")) PatchCounters()[kJpd + 3]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { round = false; PatchCounters()[kJpd + 2]++; }
                bool r = RunOrig();
                if (!round) return r;
                try { return JpdServed(r, t, wait, before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJpd + 2]++; return r; }
            }
            public bool RunOrig() { return false; } // receives BarAdvanced.WaitWithOrderedDrink.Run's original body

            // EA ends the wait when one glass is left, for the server. On a proprietor's round that one is the customer's: wait until the customer is done.
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                BarAdvanced.WaitWithOrderedDrink t = (BarAdvanced.WaitWithOrderedDrink)(object)this;
                InteractionInstance wait = t.LinkedInteractionInstance;
                if (wait != null && !wait.Cancelled && !wait.StandardExitCalled && ShortcutOn("juicepaid") && JpdIsRound(t) && JpdGlasses(t.Target) == 1) return;
                LoopOrig(smc, ld);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives BarAdvanced.WaitWithOrderedDrink.WaitForOtherSims' original body
        }

        // ---- breathend -----------------------------------------------------------------------------------------------------

        static void ApplyBreathEnd()
        {
            if (sBheCount == null || sBheLoops == null || sBheWinner == null || sBheX == null)
            {
                AppliedLog().Add("breathend: not found: Pool.HoldBreath or one of its fields");
                return;
            }
            Patch(sBheType, "LoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(BreathEndHook), "LoopHook", "LoopOrig");
        }

        public class BreathEndHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                Interaction<Sim, Sim> me = (Interaction<Sim, Sim>)(object)this;
                if (me.Actor.Posture is SwimmingInPool && me.Target != null && me.Target.Posture is SwimmingInPool) { LoopOrig(smc, ld); return; }
                if (!(bool)sBheWinner.GetValue(this) || (bool)sBheX.GetValue(this) || (int)sBheCount.GetValue(this) <= (int)sBheLoops.GetValue(this)) { LoopOrig(smc, ld); return; }
                int[] c = PatchCounters();
                if (!ShortcutOn("breathend")) { c[kBhe]++; LoopOrig(smc, ld); return; }
                try
                {
                    // EA's steps without the four water effects at the arms, which come from the swimming of both
                    me.SetParameter("XWinnerHoldBreath", false);
                    if (me.Actor.TraitManager.HasElement(TraitNames.Daredevil) || me.Actor.BuffManager.HasElement(BuffNames.Blizzard))
                        me.Actor.BuffManager.AddElement(BuffNames.AdrenalineRush, Origin.FromWinningHoldBreathContest);
                    c[kBhe + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kBhe + 2]++; }
                me.Actor.AddExitReason(ExitReason.StageComplete);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { } // receives Pool.HoldBreath.LoopCallback's original body
        }

        // ---- picnicplate ---------------------------------------------------------------------------------------------------

        // After Serve.Run (PcHook in PicnicCamera.cs). EA adds the plate of the blanket, which a table refuses.
        static void PplAfter(object serve, bool ok)
        {
            try
            {
                PicnicBasket.Serve s = (PicnicBasket.Serve)serve;
                Sim me = s.Actor;
                if (!ok || me == null || s.Target == null || s.Target.Table == null) return;
                if (!me.BuffManager.HasElement(BuffNames.Hungry) && !me.BuffManager.HasElement(BuffNames.VeryHungry) && !me.BuffManager.HasElement(BuffNames.Starving)) return;
                if (me.InteractionQueue.HasInteractionOfType(PicnicBasket.GrabPlate_PicnicTable.Singleton)) return;
                if (!ShortcutOn("picnicplate")) { PatchCounters()[kPpl]++; return; }
                InteractionInstance plate = PicnicBasket.GrabPlate_PicnicTable.Singleton.CreateInstance(s.Target, me, s.GetPriority(), s.Autonomous, true);
                PatchCounters()[me.InteractionQueue.AddNext(plate) ? kPpl + 1 : kPpl + 2]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPpl + 2]++; }
        }
    }
}
