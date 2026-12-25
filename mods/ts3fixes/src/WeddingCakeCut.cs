using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // The wedding cake cut (docs/12400). Six switches, all ON by default (EA bug fixes). No tuning value changes and no number
    // of our own. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   cakecutterfirst   [119591-119593] the cutter takes a place at the cake first, then partner and guests are called
    //   cakeretry         [119594-119596] a ceremony whose cutter found no way to the cake orders the cut once more
    //   cakepartnerstays  [119597-119599] the partner stays until the cake is cut (at most EA's longest wait of the cutter)
    //   cakeslicesafter   [119600-119602] nobody else takes a slice while the couple still stands at the uncut cake
    //   cakelookats       [119603-119605] the partner looks around again after the cut
    //   cakepartnergone   [119606-119608] a partner who is gone at the end of the walk or of the cut breaks nothing
    //
    // Nothing of ours is saved. The state is read from EA's own orders; the two statics below only name one failed cut.
    public static partial class Fixes
    {
        const int kWckFirst = 119591, kWckRetry = 119594, kWckStay = 119597, kWckSlices = 119600, kWckLook = 119603, kWckGone = 119606;
        static readonly WeakReference sWckFailed = new WeakReference(null), sWckRetried = new WeakReference(null);

        static Type sWckCutT;  // EA's two orders are private types
        static FieldInfo sWckGuestsF, sWckDoneF, sWckJoinF, sWckWaitF, sWckLooksF;
        static MethodInfo sWckEndM;

        static void ApplyWeddingCakeCut()
        {
            BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            Type cut = typeof(WeddingCake).GetNestedType("CutWeddingCake", all), join = typeof(WeddingCake).GetNestedType("PartnerJoinInCake", all);
            if (cut != null) sWckGuestsF = cut.GetField("AreGuestPresent", all);
            if (join != null) { sWckDoneF = join.GetField("DoneCuttingCake", all); sWckJoinF = join.GetField("Singleton", all); }
            sWckWaitF = typeof(WeddingCake).GetField("kTimeToWaitForOthers", all);
            sWckLooksF = typeof(LookAtManager).GetField("mEnabled", all);
            sWckEndM = typeof(WeddingCeremony.HaveWeddingCake).GetMethod("EndOfCeremony", all);
            if (sWckWaitF == null || sWckLooksF == null || sWckEndM == null || sWckGuestsF == null || sWckDoneF == null || sWckJoinF == null) { AppliedLog().Add("weddingcakecut: EA's orders not found"); return; }
            sWckCutT = cut;
            Patch(typeof(WeddingCake), "SetPreWeddingCakeSituation", new Type[] { typeof(Sim) }, typeof(WckCakeHook), "CallHook", "CallOrig");
            Patch(typeof(WeddingCake), "RouteSimCloseToCakeSurface", new Type[] { typeof(Sim), typeof(bool) }, typeof(WckCakeHook), "RouteHook", "RouteOrig");
            Patch(typeof(WeddingCake), "ObjectSpecificTest", new Type[] { typeof(Sim), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(WckCakeHook), "SliceHook", "SliceOrig");
            Patch(join, "WaitForCutCakeDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(WckJoinHook), "WaitHook", "WaitOrig");
            Patch(join, "Run", Type.EmptyTypes, typeof(WckJoinHook), "RunHook", "RunOrig");
            Patch(cut, "Run", Type.EmptyTypes, typeof(WckCutHook), "RunHook", "RunOrig");
            Patch(typeof(WeddingCeremony.HaveWeddingCake), "EndOfCeremony", new Type[] { typeof(Sim), typeof(float) }, typeof(WckEndHook), "EndHook", "EndOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May the partner go? EA: at the cut, or after its wait. Ours: while the cutter is still at it, only after the cutter's own longest wait.
        internal static bool WckLeave(bool done, bool cutterAtIt, float waited, float wait) { return done || waited >= (cutterAtIt ? 2f * wait : wait); }

        // Order the cut once more? Only when the walk itself failed, the cake is whole and this ceremony did not try again yet.
        internal static bool WckAgain(bool walkFailed, bool served, bool tried) { return walkFailed && !served && !tried; }

        static Sim WckPartner(Sim s)
        {
            return s != null && s.Partner != null ? s.Partner.CreatedSim : null;
        }

        // The order of the Sim's that is the cut of this cake, or null.
        static InteractionInstance WckCutOf(Sim s, IGameObject cake)
        {
            InteractionInstance c = s != null ? s.CurrentInteraction : null;
            return c != null && c.GetType() == sWckCutT && c.Target == cake ? c : null;
        }

        static bool WckJoining(Sim partner) { return partner.InteractionQueue.HasInteractionOfType((InteractionDefinition)sWckJoinF.GetValue(null)); }

        public class WckCakeHook
        {
            // EA calls partner and guests before the cutter walks: the partner can take the place the cutter goes to. The walk
            // below calls them instead, when the cutter stands at the cake.
            public bool CallHook(Sim wedSim)
            {
                WeddingCake cake = (WeddingCake)(object)this;
                if (WckCutOf(wedSim, cake) != null)
                {
                    if (ShortcutOn("cakecutterfirst")) return false;
                    PatchCounters()[kWckFirst]++;
                }
                return CallOrig(wedSim);
            }
            public bool CallOrig(Sim wedSim) { return false; }

            public bool RouteHook(Sim actor, bool routeFail)
            {
                WeddingCake cake = (WeddingCake)(object)this;
                sWckFailed.Target = null;
                bool ok = RouteOrig(actor, routeFail);
                InteractionInstance cut = WckCutOf(actor, cake);
                if (cut == null) return ok;
                if (!ok)
                {
                    // ExitReason.RouteFailed is EA's own mark of a failed plan; any other reason is a cancel or another order.
                    // The cake step of the ceremony is noted, not the Sim: a cut outside a ceremony must not count for a later one.
                    WeddingCeremony wedding = actor.HasExitReason(~ExitReason.RouteFailed) ? null : actor.GetSituationOfType<WeddingCeremony>();
                    if (wedding != null) sWckFailed.Target = wedding.Child;
                    return false;
                }
                if (cake.InUse || !ShortcutOn("cakecutterfirst")) return true;
                Sim partner = WckPartner(actor);
                if (partner == null) return false;  // EA's own test asks for him; without him there is no cut
                if (WckJoining(partner)) return true;  // called by EA's code already
                sWckGuestsF.SetValue(cut, CallOrig(actor));
                PatchCounters()[WckJoining(partner) ? kWckFirst + 1 : kWckFirst + 2]++;
                return true;
            }
            public bool RouteOrig(Sim actor, bool routeFail) { return false; }

            // EA marks the cake as served before the couple waits. The mark stays EA's; only the test for a slice waits for the cut.
            public bool SliceHook(Sim actor, ref GreyedOutTooltipCallback callback)
            {
                bool ok = SliceOrig(actor, ref callback);
                WeddingCake cake = (WeddingCake)(object)this;
                if (!ok || !cake.InUse) return ok;
                try
                {
                    foreach (Sim s in cake.ActorsUsingMe)
                    {
                        if (s == actor || WckCutOf(s, cake) == null) continue;
                        // without cakepartnerstays EA's partner calls the guests to the cake before the cut, and that call must not be lost
                        bool on = ShortcutOn("cakeslicesafter") && ShortcutOn("cakepartnerstays");
                        PatchCounters()[on ? kWckSlices + 1 : kWckSlices]++;
                        return !on;
                    }
                }
                catch (Exception) { PatchCounters()[kWckSlices + 2]++; }
                return ok;
            }
            public bool SliceOrig(Sim actor, ref GreyedOutTooltipCallback callback) { return false; }
        }

        public class WckJoinHook
        {
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Interaction<Sim, IGameObject> me = (Interaction<Sim, IGameObject>)(object)this;
                float wait = (float)sWckWaitF.GetValue(null);  // the tuned value
                bool done = (bool)sWckDoneF.GetValue(this);
                if (!done && loopData.mLifeTime >= wait)
                {
                    bool atIt = WckCutOf(WckPartner(me.Actor), me.Target) != null;
                    if (!WckLeave(done, atIt, loopData.mLifeTime, wait))
                    {
                        if (ShortcutOn("cakepartnerstays")) { PatchCounters()[kWckStay + 1]++; return; }
                        PatchCounters()[kWckStay]++;
                    }
                }
                WaitOrig(smc, loopData);
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }

            public bool RunHook()
            {
                Interaction<Sim, IGameObject> me = (Interaction<Sim, IGameObject>)(object)this;
                Sim a = me.Actor;
                bool looked = a.LookAtManager != null && (bool)sWckLooksF.GetValue(a.LookAtManager);
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    if (WckPartner(a) != null) throw;
                    if (!ShortcutOn("cakepartnergone")) { PatchCounters()[kWckGone]++; throw; }
                    PatchCounters()[kWckGone + 1]++;  // EA asks for the partner before its StandardEntry: nothing to undo
                    return false;
                }
                finally
                {
                    if (looked && !a.HasBeenDestroyed && a.LookAtManager != null && !(bool)sWckLooksF.GetValue(a.LookAtManager))
                    {
                        if (ShortcutOn("cakelookats")) { a.LookAtManager.EnableLookAts(); PatchCounters()[kWckLook + 1]++; }
                        else PatchCounters()[kWckLook]++;
                    }
                }
            }
            public bool RunOrig() { return false; }
        }

        public class WckCutHook
        {
            public bool RunHook()
            {
                Interaction<Sim, WeddingCake> me = (Interaction<Sim, WeddingCake>)(object)this;
                try { return RunOrig(); }
                catch (NullReferenceException)
                {
                    // EA's last steps after the cut need the partner. Without him: the cutter's slice and the end of the order, as in EA's code.
                    if (WckPartner(me.Actor) != null || !me.StandardEntryCalled) throw;
                    if (!ShortcutOn("cakepartnergone")) { PatchCounters()[kWckGone]++; throw; }
                    me.Actor.InteractionQueue.Add(ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton.CreateInstance(me.Target, me.Actor, me.Actor.InheritedPriority(), false, true));
                    me.StandardExit();
                    PatchCounters()[kWckGone + 1]++;
                    return true;
                }
            }
            public bool RunOrig() { return false; }
        }

        public class WckEndHook
        {
            public void EndHook(Sim s, float f)
            {
                try
                {
                    WeddingCeremony.HaveWeddingCake me = (WeddingCeremony.HaveWeddingCake)(object)this;
                    WeddingCake cake = me.Parent != null ? me.Parent.WeddingCake as WeddingCake : null;
                    bool failed = s != null && sWckFailed.Target == (object)me;
                    sWckFailed.Target = null;
                    if (cake != null && !cake.HasBeenDestroyed && WckAgain(failed, cake.CanCallToMeal, sWckRetried.Target == (object)me))
                    {
                        if (ShortcutOn("cakeretry"))
                        {
                            sWckRetried.Target = me;  // before the order: when EA's test refuses it, this hook runs again at once and ends the ceremony
                            Callback end = (Callback)Bind(typeof(Callback), me, sWckEndM);
                            me.ForceSituationSpecificInteraction(cake, s, cake.GetCutWeddingCakeDefinition(), null, end, end, InteractionPriorityLevel.UserDirected);
                            PatchCounters()[kWckRetry + 1]++;
                            return;
                        }
                        PatchCounters()[kWckRetry]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWckRetry + 2]++; }
                EndOrig(s, f);
            }
            public void EndOrig(Sim s, float f) { }
        }
    }
}
