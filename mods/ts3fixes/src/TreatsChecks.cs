using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of Treats.cs (docs/12671). Everything made here is taken away by "clean" some seconds later. Test game only, never saved.
    //   juicepaid    make: a proprietor with a tray of two glasses, three customers: the played Sim, kept busy with EA's "wait", and two test Sims. start: EA's own round, the played
    //                Sim pays for all three; the played Sim's own drink is cancelled while it waits in the queue, by the call a click makes. look: who paid, who got a glass.
    //   breathend    EA's own end of the winner's turn, once as the asking Sim (control) and once as the asked Sim beside a loser who stands.
    //   picnicplate  EA's own steps of serving, on a table, without the hand tool (which waits for the mouse), then the line EA ends with, then the fix's step.
    // Every check first asks the generated map (CkLive) whether the hooks of its switch are in place.
    public static partial class Fixes
    {
        delegate IGlass JpdMakeGlass();
        delegate void PplVoid();
        delegate void BheLoop(StateMachineClient smc, InteractionInstance.LoopData ld);
        static readonly List<Sim> sTrtSims = new List<Sim>();
        static readonly List<GameObject> sTrtMade = new List<GameObject>();
        static Sim sJpdHost;
        static Sim[] sJpdBuyers;
        static bool[] sJpdGot;
        static BarTray sJpdTray;
        static Bar sJpdBar;
        static int sJpdFunds;
        static bool sJpdOff, sJpdStop;
        static InteractionInstance sJpdBusy;

        static Sim TrtNpc(Sim near)
        {
            SimDescription d = Service.CreateSimDescription(PizzaDelivery.Instance, CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female);
            Sim s = PizzaDelivery.Instance.CreateNpcSim(d, near.Position);
            if (s == null) return null;
            sTrtSims.Add(s);
            s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static GameObject TrtBuy(string part, Type want, Lot lot)
        {
            foreach (object o in UserToolUtils.GetObjectProductListFiltered(3221225471u, 4026531839u, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue, 0, uint.MaxValue, 0, 0))
            {
                BuildBuyProduct p = o as BuildBuyProduct;
                string n = p == null ? "" : (p.ObjectInstanceName ?? "") + " " + (p.CatalogName ?? "");
                if (n.ToLowerInvariant().IndexOf(part, StringComparison.Ordinal) < 0) continue;
                GameObject g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (g == null) continue;
                if (!want.IsInstanceOfType(g)) { g.Destroy(); continue; }
                if (lot != null) { g.SetPosition(lot.GetRandomPosition(false, true)); g.AddToWorld(); }
                sTrtMade.Add(g);
                return g;
            }
            return null;
        }

        static string TrtClean()
        {
            int n = 0, bad = 0;
            sJpdStop = true;
            if (sJpdBuyers != null && sJpdBuyers[0] != null && !sJpdBuyers[0].HasBeenDestroyed)
                try { JpdRelease(sJpdBuyers[0]); sJpdBuyers[0].BuffManager.RemoveElement(BuffNames.Juiced); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sJpdBuyers = null;
            foreach (Sim s in sTrtSims)
                try { if (!s.HasBeenDestroyed) { SimDescription d = s.SimDescription; d.AssignedRole = null; s.Destroy(); d.Dispose(); n++; } } catch (ResetException) { throw; } catch (Exception) { bad++; }
            foreach (GameObject g in sTrtMade)
                try { if (!g.HasBeenDestroyed) g.Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
            sTrtSims.Clear();
            sTrtMade.Clear();
            return "Sims taken away " + n + ", failed " + bad;
        }

        // ---- juicepaid -----------------------------------------------------------------------------------------------------

        static string JpdMake(Sim me)
        {
            sJpdHost = TrtNpc(me);
            sJpdBuyers = new Sim[] { me, TrtNpc(me), TrtNpc(me) };
            sJpdBar = TrtBuy("bar", typeof(Bar), me.LotHome) as Bar;
            // The catalogue has no stage for us: EA's stage class on the bar's model. It is never put in the world.
            GameObject stage = sJpdBar == null ? null : Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(sJpdBar.GetResourceKey(), typeof(ShowStageSmall).FullName, null) as ShowStage;
            if (stage != null) sTrtMade.Add(stage);
            sJpdTray = sJpdHost == null ? null : Sims3.Gameplay.GlobalFunctions.CreateObject("barTray", sJpdHost.Position, sJpdHost.Level, Vector3.UnitZ) as BarTray;
            if (sJpdHost == null || sJpdBuyers[1] == null || sJpdBuyers[2] == null || sJpdBar == null || stage == null || sJpdTray == null)
                return "proprietor " + (sJpdHost != null) + ", customers " + (sJpdBuyers[1] != null && sJpdBuyers[2] != null) + ", bar " + (sJpdBar != null) + ", stage " + (stage != null) + ", tray " + (sJpdTray != null) + "; verdict: SETUP";
            sTrtMade.Add(sJpdTray);
            typeof(GameObject).GetField("mLotCurrent", kInstAll).SetValue(stage, me.LotHome);  // the stage only says on which lot the customers must be
            Proprietor role = new Proprietor();
            typeof(Role).GetField("mSim", kInstAll).SetValue(role, sJpdHost.SimDescription);
            typeof(Role).GetField("mRoleGivingObject", kInstAll).SetValue(role, stage);
            sJpdHost.SimDescription.AssignedRole = role;
            JpdFill();
            me.BuffManager.RemoveElement(BuffNames.Juiced);
            me.InteractionQueue.CancelAllInteractions();
            sJpdBusy = Sim.WaitToBeTalkedTo.Singleton.CreateInstance(sJpdHost, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            me.InteractionQueue.AddNext(sJpdBusy);
            return "proprietor and three customers ready, glasses on the tray " + JpdGlasses(sJpdTray) + ", tray in hand " + (sJpdHost.GetObjectInRightHand() == sJpdTray);
        }

        // Two glasses on the tray, the tray in the hand. Asked again right before the round: a Sim who stands about puts away what is in the hand.
        static void JpdFill()
        {
            if (sJpdTray == null || sJpdTray.HasBeenDestroyed)
            {
                sJpdTray = Sims3.Gameplay.GlobalFunctions.CreateObject("barTray", sJpdHost.Position, sJpdHost.Level, Vector3.UnitZ) as BarTray;
                if (sJpdTray == null) return;
                sTrtMade.Add(sJpdTray);
            }
            JpdMakeGlass glass = (JpdMakeGlass)Delegate.CreateDelegate(typeof(JpdMakeGlass), typeof(Bar).GetMethod("MakeGlass", BindingFlags.Static | BindingFlags.NonPublic));  // bind-ok
            for (int i = 0; i < 2; i++)
            {
                if (sJpdTray.GetContainedObject(BarTray.ContainmentSlots[i]) != null) continue;
                IGlass g = glass();
                g.SetHiddenFlags(HiddenFlags.Nothing);
                g.ParentToSlot(sJpdTray, BarTray.ContainmentSlots[i]);
            }
            if (sJpdHost.GetObjectInRightHand() != sJpdTray) sJpdTray.ParentToSlot(sJpdHost, Sim.ContainmentSlots.RightHand);
        }

        // Only a wait that still stands in the queue and is already tied to the tray, as the player finds it on the screen.
        static void JpdCallOff(Sim me)
        {
            foreach (InteractionInstance i in new List<InteractionInstance>(me.InteractionQueue.InteractionList))
            {
                if (!(i is BarAdvanced.WaitForOrderedDrink) || i.LinkedInteractionInstance == null || me.CurrentInteraction == i) continue;
                me.InteractionQueue.CancelInteraction(i.Id);  // what a click on it does
                sJpdOff = !me.InteractionQueue.HasInteraction(i);
                JpdRelease(me);
                return;
            }
        }

        static void JpdRelease(Sim me)
        {
            InteractionInstance busy = sJpdBusy;
            sJpdBusy = null;
            if (busy != null && me.InteractionQueue.HasInteraction(busy)) me.InteractionQueue.CancelInteraction(busy, false);
        }

        static void JpdWatch()
        {
            for (int n = 0; n < 20000 && !sJpdStop && sJpdBuyers != null; n++)
            {
                if (!sJpdOff) JpdCallOff(sJpdBuyers[0]);
                for (int i = 0; i < sJpdBuyers.Length; i++) if (!sJpdBuyers[i].HasBeenDestroyed && sJpdBuyers[i].GetObjectInRightHand() is IGlass) sJpdGot[i] = true;
                Simulator.Sleep(1u);
            }
        }

        static string JpdStart(Sim me)
        {
            if (sJpdHost == null || sJpdHost.HasBeenDestroyed) return "the proprietor is gone; verdict: SETUP";
            JpdFill();
            if (sJpdTray == null || sJpdHost.GetObjectInRightHand() != sJpdTray || JpdGlasses(sJpdTray) != 2) return "the tray is not ready: in hand " + (sJpdTray != null && sJpdHost.GetObjectInRightHand() == sJpdTray) + ", glasses " + (sJpdTray == null ? -1 : JpdGlasses(sJpdTray)) + "; verdict: SETUP";
            if (sJpdBuyers[0] != me || sJpdBusy == null || me.CurrentInteraction != sJpdBusy) return "the played Sim is not in the wait that keeps it busy; verdict: SETUP";
            Proprietor role = (Proprietor)sJpdHost.SimDescription.AssignedRole;
            Lot at = role.RoleGivingObject.LotCurrent;
            foreach (Sim s in sJpdBuyers) if (s.LotCurrent != at) return "a customer is on another lot than the stage; verdict: SETUP";
            foreach (Sim s in sJpdBuyers) role.Customers.Add(new Proprietor.CustomerList(s, me));
            sJpdGot = new bool[3];
            sJpdOff = sJpdStop = false;
            sJpdFunds = me.FamilyFunds;
            Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(JpdWatch));
            InteractionInstance round = ShowStage.JuiceDelivery.Singleton.CreateInstance(sJpdBar, sJpdHost, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            return "the round is in the proprietor's queue " + sJpdHost.InteractionQueue.AddNext(round) + ", orders " + role.Customers.Count;
        }

        static string JpdLook(Sim me)
        {
            Proprietor role = sJpdHost == null || sJpdHost.SimDescription == null ? null : sJpdHost.SimDescription.AssignedRole as Proprietor;
            if (role == null || sJpdGot == null) return "nothing was started; verdict: SETUP";
            int each = ShowStage.kCostPerDrink, paid = sJpdFunds - me.FamilyFunds, got = 0;
            foreach (bool g in sJpdGot) if (g) got++;
            bool juiced = sJpdBuyers[0].BuffManager.HasElement(BuffNames.Juiced), left = false;
            foreach (Proprietor.CustomerList o in role.Customers) if (o.mCustomer == sJpdBuyers[0]) left = true;
            bool gone = PatchCounters()[kJpd + 4] > 0;
            string line = "called off " + sJpdOff + ", its wait gone before the tray came " + gone + ", that customer Juiced " + juiced + ", still on the list " + left + ", glasses taken " + got + ", paid for " + (each == 0 ? -1 : paid / each)
                + " (" + sJpdGot[0] + "/" + sJpdGot[1] + "/" + sJpdGot[2] + "); verdict: ";
            if (!sJpdOff || !gone || each == 0 || role.TimeLastServedDrinksInTicks == 0 || !sJpdGot[1]) return line + "SETUP";
            return line + (juiced && paid > got * each ? "BROKEN" : !juiced && !left && paid == got * each && got == 2 ? "FIXED" : "WRONG");
        }

        // ---- breathend -----------------------------------------------------------------------------------------------------

        // One end of the winner's turn. Answer: the error, or "done" when the game may go on to the win.
        static string BheOne(Sim me, Sim loser, bool asX, StateMachineClient smc, out bool rush)
        {
            Interaction<Sim, Sim> turn = (Interaction<Sim, Sim>)Activator.CreateInstance(sBheType, true);
            turn.Actor = me;
            turn.Target = loser;
            turn.mCurrentStateMachine = smc;
            sBheX.SetValue(turn, asX);
            sBheWinner.SetValue(turn, true);
            sBheLoops.SetValue(turn, 2);
            sBheCount.SetValue(turn, 3);
            me.ClearExitReasons();
            me.BuffManager.RemoveElement(BuffNames.AdrenalineRush);
            string end;
            try
            {
                ((BheLoop)Bind(typeof(BheLoop), turn, sBheType.GetMethod("LoopCallback", kInstAll)))(smc, default(InteractionInstance.LoopData));  // bind-ok
                end = me.HasExitReason(ExitReason.StageComplete) ? "done" : "goes on";
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { end = ex.GetType().Name; }
            rush = me.BuffManager.HasElement(BuffNames.AdrenalineRush);
            me.ClearExitReasons();
            return end;
        }

        static string BheForce(Sim near)
        {
            Sim me = TrtNpc(near), loser = TrtNpc(near);
            if (me == null || loser == null || sBheCount == null) return "no test Sims; verdict: SETUP";
            me.TraitManager.RemoveAllElements();  // a full or unfitting list refuses the trait without a word
            me.TraitManager.AddElement(TraitNames.Daredevil);
            if (!me.TraitManager.HasElement(TraitNames.Daredevil)) return "the test Sim did not get the trait; verdict: SETUP";
            me.BuffManager.AddElement(BuffNames.AdrenalineRush, Origin.FromWinningHoldBreathContest);
            if (!me.BuffManager.HasElement(BuffNames.AdrenalineRush)) return "the test Sim cannot get the moodlet; verdict: SETUP";
            StateMachineClient smc = StateMachineClient.Acquire(me.ObjectId, "PoolSocial", AnimationPriority.kAPDefault, false);
            if (smc == null || loser.Posture is SwimmingInPool) return "no pool animation; verdict: SETUP";
            try
            {
                smc.SetActor("x", loser);
                smc.SetActor("y", me);
                bool r1, r2;
                string asker = BheOne(me, loser, true, smc, out r1), asked = BheOne(me, loser, false, smc, out r2);
                string line = "the loser stands on the ground: winner who asked " + asker + ", moodlet " + r1 + "; winner who was asked " + asked + ", moodlet " + r2 + "; verdict: ";
                if (asker != "done" || !r1) return line + "SETUP";
                return line + (asked == "NullReferenceException" ? "BROKEN" : asked == "done" && r2 ? "FIXED" : "WRONG");
            }
            finally { smc.Dispose(); }
        }

        // ---- picnicplate ---------------------------------------------------------------------------------------------------

        static bool PplTake(Sim me, PicnicBasket basket)
        {
            InteractionInstance plate = PicnicBasket.GrabPlate.Singleton.CreateInstance(basket, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);  // EA's line
            bool taken = me.InteractionQueue.AddNext(plate);
            if (taken) me.InteractionQueue.RemoveInteractionByRef(plate);
            return taken;
        }

        static string PplForce(Sim near)
        {
            Sim me = TrtNpc(near);
            GameObject table = TrtBuy("picnic", typeof(PicnicTable), near.LotHome);
            PicnicBasket basket = Sims3.Gameplay.GlobalFunctions.CreateObject("PicnicBasket", near.Position, near.Level, Vector3.UnitZ) as PicnicBasket;
            if (me == null || table == null || basket == null) return "Sim " + (me != null) + ", table " + (table != null) + ", basket " + (basket != null) + "; verdict: SETUP";
            sTrtMade.Add(basket);
            if (!me.BuffManager.HasElement(BuffNames.Hungry)) me.BuffManager.AddElement(BuffNames.Hungry, Origin.None);
            ((PplVoid)Bind(typeof(PplVoid), basket, typeof(PicnicBasket).GetMethod("DoServe", kInstAll)))();  // bind-ok
            if (basket.Blanket == null) return "no blanket; verdict: SETUP";
            basket.BeingServed = false;
            basket.Served = true;
            bool blanket = PplTake(me, basket);
            basket.BeingServed = true;
            basket.Blanket.OnHandToolPlacementInSlot(table, Slot.ContainmentSlot_4);
            basket.BeingServed = false;
            bool onTable = PplTake(me, basket), hungry = me.BuffManager.HasElement(BuffNames.Hungry);
            PicnicBasket.Serve serve = (PicnicBasket.Serve)PicnicBasket.Serve.Singleton.CreateInstance(basket, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            PplAfter(serve, true);
            bool plate = false;
            foreach (InteractionInstance i in new List<InteractionInstance>(me.InteractionQueue.InteractionList))
                if (i is PicnicBasket.GrabPlate_PicnicTable) { plate = true; me.InteractionQueue.RemoveInteractionByRef(i); }
            string line = "hungry " + hungry + ", stands on the table " + (basket.Table == table) + ", the game's plate taken on the blanket " + blanket + ", on the table " + onTable
                + "; plate in the queue at the end " + plate + "; verdict: ";
            if (!hungry || basket.Table != table || !blanket) return line + "SETUP";
            return line + (onTable ? "WRONG" : plate ? "FIXED" : "BROKEN");
        }

        // ---- frame ---------------------------------------------------------------------------------------------------------

        static object TrtCheck(string sw, string what, int slot)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                string live = CkLive(sw);
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") line += TrtClean();
                else if (live.Length != 0) line += "the hook is not in place: " + live + "; verdict: SETUP";
                else if (me == null || me.LotHome == null || PizzaDelivery.Instance == null) line += "no selected Sim with a home, or no service for test Sims; verdict: SETUP";
                else if (what == "look") line += JpdLook(me);
                else
                {
                    if (what != "start") for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    line += what == "make" ? JpdMake(me) : what == "start" ? JpdStart(me) : what != "force" ? "unknown word; verdict: SETUP" : sw == "breathend" ? BheForce(me) : PplForce(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        public static object JuicePaidCheck(string what) { return TrtCheck("juicepaid", what, kJpd); }
        public static object BreathEndCheck(string what) { return TrtCheck("breathend", what, kBhe); }
        public static object PicnicPlateCheck(string what) { return TrtCheck("picnicplate", what, kPpl); }
    }
}
