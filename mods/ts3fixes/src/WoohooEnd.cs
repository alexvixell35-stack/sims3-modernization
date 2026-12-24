using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Objects.Entertainment;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Scuba;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // How a WooHoo outside a bed ends (docs/12299). No tuning value changes. [verified, decompiled]
    // Counters are would / fixed / errors. The hooks always go in, the switches are read per call.
    //
    //   caravancancel   [116463-116465] ON  gypsy caravan: a cancel in the act no longer sends one Sim out of it; whoever breaks off walks out
    //   cavecancel      [116466-116468] ON  underwater cave: the partner waits for the other one to the end
    //   cavebusy        [116469-116471] ON  underwater cave: the first Sim's own use of the cave doesn't throw out his partner's order
    //   trailersting    [116472-116474] ON  the sound of a conception in the seven places without it
    //   caravanfxreset  [116475-116477] ON  gypsy caravan: the WooHoo effect ends with a reset
    public static partial class Fixes
    {
        const int kWecCaravan = 116463, kWecCave = 116466, kWecBusy = 116469, kWecSting = 116472, kWecFx = 116475;
        const BindingFlags kWecAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // A = the Sim who asked, B = the partner; B's order plays the joint animation
        static readonly Type sWecA = typeof(GypsyCaravan).GetNestedType("WooHooCaravanA", kWecAll), sWecB = typeof(GypsyCaravan).GetNestedType("WooHooCaravanB", kWecAll);
        static readonly FieldInfo sWecAIn = WecField(sWecA, "mIsInCaravan"), sWecAOther = WecField(sWecA, "mOtherWooHoo"), sWecAPlace = WecField(sWecA, "mGypsyCaravan"),
            sWecBIn = WecField(sWecB, "mIsInCaravan"), sWecBPlace = WecField(sWecB, "mGypsyCaravan"), sWecEffect = WecField(typeof(GypsyCaravan), "mWooHooEffect");
        static readonly Type sWecCave = typeof(UnderwaterCave).GetNestedType("WoohooInCave", kWecAll);
        static readonly FieldInfo sWecMaster = WecField(sWecCave, "mMaster"), sWecWooer = WecField(sWecCave, "mWoohooer"), sWecRouted = WecField(sWecCave, "mRouteComplete");
        // B orders whose act has begun; an entry goes when its order ends or is reset, and is only ever compared with a running order
        static readonly List<InteractionInstance> sWecActs = new List<InteractionInstance>();

        static FieldInfo WecField(Type t, string name) { return t == null ? null : t.GetField(name, kWecAll); }

        static bool WecTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ApplyWoohooEnd()
        {
            if (sWecA == null || sWecB == null || sWecAIn == null || sWecAOther == null || sWecAPlace == null || sWecBIn == null || sWecBPlace == null || sWecEffect == null)
                AppliedLog().Add("caravancancel, caravanfxreset: not found: GypsyCaravan.WooHooCaravanA/B");
            else
            {
                Patch(sWecA, "Run", Type.EmptyTypes, typeof(WecAskerHook), "RunHook", "RunOrig");
                Patch(sWecB, "Run", Type.EmptyTypes, typeof(WecPartnerHook), "RunHook", "RunOrig");
                Patch(typeof(GypsyCaravan), "TurnOnWooHooEffect", Type.EmptyTypes, typeof(WecActHook), "OnHook", "OnOrig");
                Patch(typeof(InteractionQueue), "OnReset", Type.EmptyTypes, typeof(WecResetHook), "ResetHook", "ResetOrig");
            }
            Type menu = sWecCave == null ? null : sWecCave.GetNestedType("Definition", kWecAll);
            if (menu == null || sWecMaster == null || sWecWooer == null || sWecRouted == null) AppliedLog().Add("cavecancel, cavebusy: not found: UnderwaterCave.WoohooInCave");
            else
            {
                Patch(typeof(RoutingComponent), "RouteToObjectRadialRange", new Type[] { typeof(IGameObject), typeof(float), typeof(float), typeof(Route.RouteOption[]) }, typeof(WecSwimHook), "RangeHook", "RangeOrig");
                Patch(menu, "Test", new Type[] { typeof(Sim), typeof(UnderwaterCave), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(WecCaveHook), "TestHook", "TestOrig");
            }
            Patch(typeof(Pregnancy), "Start", new Type[] { typeof(Sim), typeof(Sim) }, typeof(WecStingHook), "StartHook", "StartOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The asking Sim's order ended early: 0 only walk out, 1 stay to the end of the act, 2 call the act off before it begins, then walk out.
        internal static int WecAskerStep(bool inside, bool partnerRuns, bool partnerInside, bool actBegun)
        {
            return !inside || !partnerRuns || !partnerInside ? 0 : actBegun ? 1 : 2;
        }

        // The cave test of an order that waits for the Sim who is already inside.
        internal static bool WecCaveMine(bool ownTurn, bool partnerOrder, int users, bool wooerInside) { return ownTurn && partnerOrder && users == 1 && wooerInside; }

        internal static bool WecStings(bool began, bool plant, bool playable, bool place) { return began && !plant && playable && place; }

        // ---- caravancancel -----------------------------------------------------------------------------------------------

        static bool WecRuns(InteractionInstance i)
        {
            Sim s = i == null ? null : i.InstanceActor;
            return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null && s.InteractionQueue.GetCurrentInteraction() == i;
        }

        static bool WecInside(Sim s, GypsyCaravan g)
        {
            if (s == null || s.HasBeenDestroyed || g == null || g.HasBeenDestroyed) return false;
            InRabbitHolePosture p = s.Posture as InRabbitHolePosture;
            return p != null && p.CurrentRabbitHole != null && (p.CurrentRabbitHole == g || p.CurrentRabbitHole == g.RabbitHoleProxy);
        }

        // EA's own way out, as at the normal end of both orders.
        static void WecWalkOut(Sim s, GypsyCaravan g)
        {
            if (!WecInside(s, g)) return;
            g.ExitRabbitHoleAndRouteAway(s);
            if (g.IsActorUsingMe(s)) g.RemoveFromUseList(s);
        }

        // EA's wait of the asking Sim, without the question whether the partner's order was cancelled: the partner plays the act to
        // its end in any case. Ends when the partner is through, or when his order is gone.
        static bool WecSitOut(InteractionInstance a, InteractionInstance b, GypsyCaravan g)
        {
            Sim s = a.InstanceActor;
            s.SetOpacity(0f, 0f);  // EA has just made him visible, in the same tick
            if (!g.IsActorUsingMe(s)) g.AddToUseList(s);
            a.StandardEntry();
            while ((bool)sWecBIn.GetValue(b))
            {
                if (g.HasBeenDestroyed || !WecRuns(b)) break;
                Simulator.Sleep(10u);
            }
            bool done = !(bool)sWecBIn.GetValue(b);
            if (done) EventTracker.SendEvent(EventTypeId.kWooHooedInTheVardo, s, b.InstanceActor);
            return done;
        }

        // The asking Sim's order is over (also by a reset or an error) and the act has not begun, but EA leaves her mark "is in": the partner looks at
        // that mark first and would play the act alone. Taken back in the same tick, wherever she stands now; the partner then takes EA's own way out.
        static bool WecCallOff(InteractionInstance a)
        {
            try
            {
                InteractionInstance b = sWecAOther.GetValue(a) as InteractionInstance;
                if (b == null || WecAskerStep((bool)sWecAIn.GetValue(a), WecRuns(b), (bool)sWecBIn.GetValue(b), sWecActs.Contains(b)) != 2 || !WecTry("caravancancel", kWecCaravan)) return false;
                sWecAIn.SetValue(a, false);
                PatchCounters()[kWecCaravan + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWecCaravan + 2]++; return false; }
        }

        public class WecAskerHook
        {
            public bool RunHook()
            {
                InteractionInstance a = (InteractionInstance)(object)this;
                bool r = false, off = false;
                try { r = RunOrig(); }
                finally { if (!r) off = WecCallOff(a); }
                if (r) return r;
                try
                {
                    GypsyCaravan g = sWecAPlace.GetValue(a) as GypsyCaravan;
                    if (!WecInside(a.InstanceActor, g) || !off && !WecTry("caravancancel", kWecCaravan)) return r;
                    InteractionInstance b = sWecAOther.GetValue(a) as InteractionInstance;
                    int step = b == null ? 0 : WecAskerStep((bool)sWecAIn.GetValue(a), WecRuns(b), (bool)sWecBIn.GetValue(b), sWecActs.Contains(b));
                    // The partner looks for a cancel of this Sim, never for his own: hand it on, so that he leaves while she still walks out.
                    if (off) a.InstanceActor.AddExitReason(ExitReason.CanceledByScript);
                    else if (step == 1) r = WecSitOut(a, b, g);
                    WecWalkOut(a.InstanceActor, g);
                    if (step == 1) a.StandardExit();
                    if (!off) PatchCounters()[kWecCaravan + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecCaravan + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; } // GypsyCaravan+WooHooCaravanA.Run
        }

        public class WecPartnerHook
        {
            public bool RunHook()
            {
                bool r = false;
                try { r = RunOrig(); }
                finally { sWecActs.Remove((InteractionInstance)(object)this); }
                if (r) return r;
                try
                {
                    InteractionInstance b = (InteractionInstance)(object)this;
                    GypsyCaravan g = sWecBPlace.GetValue(b) as GypsyCaravan;
                    if (!WecInside(b.InstanceActor, g) || !WecTry("caravancancel", kWecCaravan)) return r;
                    WecWalkOut(b.InstanceActor, g);
                    PatchCounters()[kWecCaravan + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecCaravan + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; } // GypsyCaravan+WooHooCaravanB.Run
        }

        public class WecActHook
        {
            // B's order calls this right before the joint animation, on its own Sim's task.
            public void OnHook()
            {
                try
                {
                    Sim s = Simulator.CurrentTask.ObjectFromId<Sim>();
                    InteractionInstance b = s == null ? null : s.CurrentInteraction;
                    if (b != null && b.GetType() == sWecB)
                    {
                        for (int i = sWecActs.Count - 1; i >= 0; i--) if (!WecRuns(sWecActs[i])) sWecActs.RemoveAt(i);
                        if (!sWecActs.Contains(b)) sWecActs.Add(b);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecCaravan + 2]++; }
                OnOrig();
            }
            public void OnOrig() { }
        }

        // ---- caravanfxreset ----------------------------------------------------------------------------------------------

        static bool WecOtherAct(InteractionInstance b, GypsyCaravan g)
        {
            foreach (InteractionInstance i in sWecActs) if (i != b && WecRuns(i) && sWecBPlace.GetValue(i) == g) return true;
            return false;
        }

        public class WecResetHook
        {
            public void ResetHook()
            {
                InteractionInstance b = null;
                try
                {
                    InteractionQueue q = (InteractionQueue)(object)this;
                    b = q.GetHeadInteraction();
                    if (b != null && b.GetType() != sWecB) b = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecFx + 2]++; }
                ResetOrig();
                if (b == null) return;
                try
                {
                    sWecActs.Remove(b);
                    GypsyCaravan g = sWecBPlace.GetValue(b) as GypsyCaravan;
                    if (g == null || g.HasBeenDestroyed || sWecEffect.GetValue(g) == null || WecOtherAct(b, g) || !WecTry("caravanfxreset", kWecFx)) return;
                    g.TurnOffWooHooEffect();
                    PatchCounters()[sWecEffect.GetValue(g) == null ? kWecFx + 1 : kWecFx + 2]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecFx + 2]++; }
            }
            public void ResetOrig() { }
        }

        // ---- cavecancel --------------------------------------------------------------------------------------------------

        // The partner's order in the cave while the asking Sim's order still runs; null otherwise.
        static InteractionInstance WecCavePartner(Sim s, IGameObject cave)
        {
            if (!(cave is UnderwaterCave) || s == null || s.HasBeenDestroyed) return null;
            InteractionInstance i = s.CurrentInteraction;
            if (i == null || i.Target != cave || !sWecCave.IsInstanceOfType(i) || (bool)sWecMaster.GetValue(i) || !(bool)sWecRouted.GetValue(i) || s.HasExitReason(ExitReason.Finished)) return null;
            return WecRuns(i.LinkedInteractionInstance) ? i : null;
        }

        public class WecSwimHook
        {
            // The partner's order swims away right after its wait. Broken off early, it first waits as EA's partner in the fairy house does.
            public bool RangeHook(IGameObject destObj, float minRadius, float maxRadius, Route.RouteOption[] additionalRouteOptions)
            {
                if (destObj is UnderwaterCave)
                    try
                    {
                        InteractionInstance i = WecCavePartner(((RoutingComponent)(object)this).Owner as Sim, destObj);
                        if (i != null && WecTry("cavecancel", kWecCave))
                        {
                            i.WaitForMasterInteractionToFinish();
                            PatchCounters()[kWecCave + 1]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kWecCave + 2]++; }
                return RangeOrig(destObj, minRadius, maxRadius, additionalRouteOptions);
            }
            public bool RangeOrig(IGameObject destObj, float minRadius, float maxRadius, Route.RouteOption[] additionalRouteOptions) { return false; }
        }

        // ---- cavebusy ----------------------------------------------------------------------------------------------------

        public class WecCaveHook
        {
            // EA's test, and for the partner's own order, when its turn comes, once more without "the cave is in use" if only the waiting Sim uses it.
            public bool TestHook(Sim a, UnderwaterCave target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (r) return r;
                try
                {
                    if (a == null || target == null || target.UseCount != 1 || a.InteractionQueue == null) return r;
                    InteractionInstance i = a.InteractionQueue.GetHeadInteraction();
                    bool partner = i != null && i.Target == target && sWecCave.IsInstanceOfType(i) && !(bool)sWecMaster.GetValue(i) && WecRuns(i.LinkedInteractionInstance);
                    Sim wooer = partner ? sWecWooer.GetValue(i) as Sim : null;
                    if (!WecCaveMine(Simulator.CurrentTask == a.ObjectId, wooer != null, target.UseCount, wooer != null && target.IsActorUsingMe(wooer))) return r;
                    if (!(a.Posture is ScubaDiving) || UnderwaterCave.GetPotentialLovers(a, target.LotCurrent, false).Count == 0 || !WecTry("cavebusy", kWecBusy)) return r;
                    PatchCounters()[kWecBusy + 1]++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWecBusy + 2]++; }
                return r;
            }
            public bool TestOrig(Sim a, UnderwaterCave target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- trailersting ------------------------------------------------------------------------------------------------

        static readonly Type[] sWecPlaces = { typeof(ActorTrailer).GetNestedType("WooHoo", kWecAll), typeof(PhotoBooth).GetNestedType("WooHoo", kWecAll), typeof(ElevatorDoors.WooHoo),
            typeof(ResortTower.WooHooInResortTower), typeof(Sarcophagus).GetNestedType("TryForBaby", kWecAll), typeof(BoxOfMystery).GetNestedType("TryForBaby", kWecAll) };

        // An order of one of the seven places. The seventh is every rabbit hole: EA's visit is a generic class.
        internal static bool WecSilentPlace(Type order)
        {
            foreach (Type p in sWecPlaces) if (p != null && p.IsAssignableFrom(order)) return true;
            for (Type t = order; t != null; t = t.BaseType) if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(RabbitHole.VisitRabbitHoleBase<>)) return true;
            return false;
        }

        // All seven call Start from their own order, on that Sim's task; a pregnancy from elsewhere while a Sim is in such a place stays as it is.
        static bool WecSilent(Sim s)
        {
            InteractionInstance i = Simulator.CurrentTask == s.ObjectId ? s.CurrentInteraction : null;
            return i != null && WecSilentPlace(i.GetType());
        }

        public class WecStingHook
        {
            // For a PlantSim EA's Start plays the sound itself.
            public static bool StartHook(Sim s1, Sim s2)
            {
                bool r = StartOrig(s1, s2);
                if (r)
                    try
                    {
                        if (WecStings(r, s1.SimDescription.IsPlantSim || s2.SimDescription.IsPlantSim, s1.IsSelectable || s2.IsSelectable, WecSilent(s1) || WecSilent(s2)) && WecTry("trailersting", kWecSting))
                        {
                            Audio.StartSound("sting_baby_conception");
                            PatchCounters()[kWecSting + 1]++;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kWecSting + 2]++; }
                return r;
            }
            public static bool StartOrig(Sim s1, Sim s2) { return false; }
        }
    }
}
