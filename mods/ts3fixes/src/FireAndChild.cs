using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Children in a burning home (docs/12770). Two bugs of the game.
    //
    // putdowninfire: a Sim with a baby or toddler in the arms puts the child down before anything that needs free hands. PutDownChild may run during a fire, but the
    // child's half (CarriedChildInteractionB) may not, takes over the low priority and is refused by the child's queue. And the wait for that half asks PutDownChild's own
    // test, which refuses a Sim who burns and a zombie. Here the child's half gets the priority of a fire when something burns, and PutDownChild passes those two refusals while the
    // child is in this Sim's arms. Every other order is refused as before, TeachToWalk too, which is built on PutDownChild. PutDownClass then asks for the middle of the fire, which does not exist when only a Sim burns: the child
    // is put down on the spot.
    //
    // firewatch: four hours after the warning Household.TriggerSocialWorkerForChildAbuse asks who is still hungry or lonely, also while the home burns and the game refuses to feed
    // anybody. Here the game's own watch starts again without a text. Right with other hooks on the same method, whichever comes first.
    //
    // Counters, each: would (off) / done (on) / errors. 125430 putdowninfire ([125433]: put down less than 2 m from a flame), 125440 firewatch.
    public static partial class Fixes
    {
        const int kHfcPut = 125430, kHfcWatch = 125440;

        static void ApplyFireAndChild()
        {
            if (Patch(typeof(ChildUtils), "StartInteractionWithCarriedChild", new Type[] { typeof(SocialInteraction), typeof(SocialInteractionB) }, typeof(HfcStartHook), "StartHook", "StartOrig")
                && Patch(typeof(ChildUtils.PutDownClass), "PutDownChild", Type.EmptyTypes, typeof(HfcPlaceHook), "PlaceHook", "PlaceOrig"))
                Patch(typeof(InteractionInstance), "Test", Type.EmptyTypes, typeof(HfcTestHook), "TestHook", "TestOrig");
            Patch(typeof(Household), "TriggerSocialWorkerForChildAbuse", Type.EmptyTypes, typeof(HfcWatchHook), "WatchHook", "WatchOrig");
        }

        // ---- putdowninfire ----

        // Putting down and nothing more: TeachToWalk is a PutDownChild too and stays refused.
        static bool HfcPlain(InteractionInstance i) { return i != null && i.GetType() == typeof(PutDownChild); }

        static bool HfcCarries(InteractionInstance down)
        {
            Sim a = down.InstanceActor;
            return a != null && !a.HasBeenDestroyed && a.CarryingChildPosture != null && a.CarryingChildPosture.Child != null && a.CarryingChildPosture.Child == down.Target;
        }

        // A put-down the game refuses: something burns where the child is and the order is below a fire, or the carrier burns or is a zombie.
        static bool HfcCase(SocialInteraction down, SocialInteractionB half)
        {
            try
            {
                if (!HfcPlain(down) || half == null || !HfcCarries(down)) return false;
                Lot lot = down.Target.LotCurrent;
                return lot != null && half.GetPriority().Level < InteractionPriorityLevel.Fire && lot.IsFireOnLot()
                    || FirefighterSituation.IsSimOnFire(down.InstanceActor) || down.InstanceActor.SimDescription.IsZombie;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcPut + 2]++; return false; }
        }

        // Only where something burns: for a zombie without a fire the child's own orders must not lose their place in the queue.
        static void HfcRaise(SocialInteraction down, SocialInteractionB half)
        {
            try { if (down.Target.LotCurrent != null && down.Target.LotCurrent.IsFireOnLot() && half.GetPriority().Level < InteractionPriorityLevel.Fire) half.SetPriority(InteractionPriorityLevel.Fire, 0f); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcPut + 2]++; }
        }

        public static class HfcStartHook
        {
            public static bool StartHook(SocialInteraction interactionA, SocialInteractionB interactionB)
            {
                bool ours = HfcCase(interactionA, interactionB), on = ShortcutOn("putdowninfire");
                if (ours && on) HfcRaise(interactionA, interactionB);
                bool ok = StartOrig(interactionA, interactionB);
                if (ours && !on && !ok) PatchCounters()[kHfcPut]++;
                if (ours && on && ok) PatchCounters()[kHfcPut + 1]++;
                return ok;
            }
            public static bool StartOrig(SocialInteraction interactionA, SocialInteractionB interactionB) { return false; } // receives ChildUtils.StartInteractionWithCarriedChild
        }

        // Did only "you burn" or "you are a zombie" stop it? Any other reason stands.
        static bool HfcSpare(InteractionInstance i)
        {
            try
            {
                if (!HfcPlain(i) || !ShortcutOn("putdowninfire") || !HfcCarries(i)) return false;
                InteractionInstanceParameters p = i.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                InteractionTestResult r = i.InteractionDefinition.Test(ref p, ref tip);
                return r == InteractionTestResult.Common_OnFire || r == InteractionTestResult.Special_IsZombieForbidden;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcPut + 2]++; return false; }
        }

        public class HfcTestHook
        {
            public bool TestHook()
            {
                if (TestOrig()) return true;
                return HfcSpare((InteractionInstance)(object)this);
            }
            public bool TestOrig() { return false; } // receives InteractionInstance.Test
        }

        // Only a Sim burns and nothing else: FireManager.FireCentroid has no fire to ask and would throw.
        static bool HfcNoCentre(ChildUtils.PutDownClass pd)
        {
            try
            {
                Sim a = sPdActor.GetValue(pd) as Sim;
                if (!ShortcutOn("putdowninfire") || a == null || a.LotCurrent == null || a.LotCurrent.FireManager == null || a.LotCurrent.FireManager.FireCount > 0 || a.IsActiveFirefighter) return false;
                CarryingChildPosture cc = a.CarryingChildPosture;
                return cc != null && cc.Child != null && cc.Child == sPdTarget.GetValue(pd) && cc.Stroller == null && cc.CurrentStateMachine != null
                    && sPdSocial.GetValue(pd) == null && sPdJig.GetValue(pd) != null && !a.HasExitReason(ExitReason.Default) && a.LotCurrent.IsFireOnLot();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcPut + 2]++; return false; }
        }

        // On the spot: a free place beside the Sim, else the nearest safe one (PutDownPlace.cs).
        static bool HfcHere(ChildUtils.PutDownClass pd)
        {
            Sim a = sPdActor.GetValue(pd) as Sim, child = sPdTarget.GetValue(pd) as Sim;
            SocialJigTwoPerson jig = sPdJig.GetValue(pd) as SocialJigTwoPerson;
            return PdPlace(a, child, a.CarryingChildPosture, jig, true) || PdPlace(a, child, a.CarryingChildPosture, jig, false);
        }

        static float HfcFlame(Sim s)
        {
            float best = float.MaxValue;
            if (s != null && s.LotCurrent != null)
                foreach (Fire f in s.LotCurrent.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) best = Math.Min(best, s.GetDistanceToObject(f));
            return best;
        }

        static void HfcNear(ChildUtils.PutDownClass pd)
        {
            try
            {
                Sim child = sPdTarget.GetValue(pd) as Sim;
                if (child != null && child.LotCurrent != null && child.LotCurrent.FireManager != null && child.LotCurrent.FireManager.FireCount > 0 && HfcFlame(child) < 2f) PatchCounters()[kHfcPut + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcPut + 2]++; }
        }

        public class HfcPlaceHook
        {
            public bool PlaceHook()
            {
                if (HfcNoCentre((ChildUtils.PutDownClass)(object)this)) return HfcHere((ChildUtils.PutDownClass)(object)this);
                if (!PlaceOrig()) return false;
                HfcNear((ChildUtils.PutDownClass)(object)this);
                return true;
            }
            public bool PlaceOrig() { return false; } // receives ChildUtils+PutDownClass.PutDownChild
        }

        // ---- firewatch ----

        // The one the watch goes on for: somebody who would be taken now although the home burns; else null and the game judges.
        static Sim HfcHeld(Household h)
        {
            if (h == null || !h.IsActive || h.LotHome == null || !h.LotHome.IsFireOnLot()) return null;
            foreach (Sim s in h.AllActors) if (s != null && !s.HasBeenDestroyed && (s.IsPetBelowSocialWorkerThresholds() || s.IsChildBelowSocialWorkerThresholds())) return s;
            DaycareWorkdaySituation day = DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(h.LotHome);
            if (day != null)
                foreach (Sim s in day.ChildSims) if (s != null && !s.HasBeenDestroyed && s.IsChildBelowSocialWorkerThresholds()) return s;
            return null;
        }

        static bool HfcHold(Household h)
        {
            try
            {
                Sim s = HfcHeld(h);
                if (s == null) return false;
                if (!ShortcutOn("firewatch")) { PatchCounters()[kHfcWatch]++; return false; }
                // the game's own start of a watch with its own hours; for no need it has no text
                h.ResetSocialWorkerTrigger();
                h.SetSocialWorkerTrigger(s, CommodityKind.None);
                PatchCounters()[kHfcWatch + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHfcWatch + 2]++; return false; }
        }

        public class HfcWatchHook
        {
            public void WatchHook()
            {
                if (!HfcHold((Household)(object)this)) WatchOrig();
            }
            public void WatchOrig() { } // receives Household.TriggerSocialWorkerForChildAbuse
        }
    }
}
