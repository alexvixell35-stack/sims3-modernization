using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // floortocrib (docs/10400), ON by default. No tuning value changes. [verified, decompiled].
    // Counters [91020] would, [91021] fixed (asleep in the crib), [91022] errors.
    //
    // A toddler that fell asleep on the floor at home is carried to a free crib, as EA does with a baby. EA scores that with 0 for a
    // sleeping toddler and then refuses to touch it. The adult or teen first looks for a crib he can reach and walks to the child;
    // only then does it wake, and in the crib it sleeps on. One try per sleep. Not kept in a save. Player orders are not touched.
    public static partial class Fixes
    {
        const int kTlbBed = 91020;
        const BindingFlags kTlbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TlbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TlbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TlbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TlbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        sealed class TlbTrip { public Sim Carrier; public ulong Sleep, Order, Way; public ICrib Crib; public bool Touch; }
        static readonly Dictionary<ulong, TlbTrip> sTlbTrip = new Dictionary<ulong, TlbTrip>();  // by child: the last try

        static bool sTlbScoreArmed;  // floortocrib was on at load and EA's classes are there

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as
        // "already compiled". The tuning is not read yet: EA's score until ApplyToddlerBed arms it.
        static void ApplyToddlerCribScore()
        {
            Patch(typeof(ScoringFunctionsForBabiesAndToddlers), "PutBabyOrToddlerInCrib", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(TlbScoreHook), "ScoreHook", "ScoreOrig");
        }

        static void ApplyToddlerBed()
        {
            if (!ShortcutOn("floortocrib") || !TlbHave("floortocrib", sChcPutCrib, "PutChildInCrib") || !TlbHave("floortocrib", sChcInCrib, "Crib+PutCarriedChildInCrib")) return;
            sTlbScoreArmed = true;
            Patch(typeof(SocialInteraction), "CanInteractWithSleepingSim", new Type[] { typeof(Sim), typeof(Sim) }, typeof(TlbTouchHook), "TouchHook", "TouchOrig");
            Patch(typeof(PickUpChild), "Run", Type.EmptyTypes, typeof(TlbPickHook), "RunHook", "RunOrig");
            Patch(sChcPutCrib, "Run", Type.EmptyTypes, typeof(TlbCribHook), "RunHook", "RunOrig");
            Patch(sChcInCrib, "Run", Type.EmptyTypes, typeof(TlbInHook), "RunHook", "RunOrig");
            World.OnWorldLoadFinishedEventHandler -= TlbWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += TlbWorldLoaded;
        }

        static void TlbWorldLoaded(object sender, EventArgs e) { sTlbTrip.Clear(); }

        // Pure rule (also used by the check).
        internal static bool TlbGo(bool asleepOnFloor, bool atHome, bool ownFamily, bool free, bool tried) { return asleepOnFloor && atHome && ownFamily && free && !tried; }

        // The sleep of a toddler that lies on the floor and went to sleep by itself, else null. A very hungry one is left to EA: it
        // wakes by itself and would not fall asleep again.
        static Sleep TlbSleep(Sim child)
        {
            if (child == null || child.HasBeenDestroyed || !child.IsHuman || !child.SimDescription.Toddler || !child.IsSleeping || child.Posture == null || child.Posture.Container != child || child.Parent != null) return null;
            Sleep s = child.CurrentInteraction as Sleep;
            return s == null || s is SleepWhileBeingCarried || s.GetPriority().Level > InteractionPriorityLevel.Autonomous || child.BuffManager.HasAnyElement(BuffNames.VeryHungry, BuffNames.Starving) ? null : s;
        }

        // Awake, nothing ordered, no need that EA calls urgent, hands free.
        static bool TlbFree(Sim s)
        {
            if (!s.IsHuman || !s.SimDescription.TeenOrAbove || s.IsSleeping || s.CarryingChildPosture != null || s.InteractionQueue == null || s.Motives.StressInteractionTest()) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && !i.Autonomous) return false;
            return true;
        }

        static bool TlbMay(Sim actor, Sim child, Sleep sleep)
        {
            if (sleep == null || actor == null || actor == child) return false;
            TlbTrip t;
            return TlbGo(true, child.LotCurrent != null && child.LotCurrent == child.LotHome && !GameStates.IsOnVacation && actor.LotCurrent == child.LotCurrent, actor.Household != null && actor.Household == child.Household,
                TlbFree(actor), sTlbTrip.TryGetValue(child.ObjectId.Value, out t) && t.Sleep == sleep.Id);
        }

        // The nearest free crib with a way to it.
        static ICrib TlbReach(Sim actor, Sim child)
        {
            List<ICrib> all = new List<ICrib>();
            foreach (ICrib c in Sims3.Gameplay.Queries.GetObjects<ICrib>(child.LotCurrent)) if (c.IsEmpty()) all.Add(c);
            Vector3 at = child.Position;
            all.Sort(delegate (ICrib a, ICrib b) { return (a.Position - at).LengthSqr().CompareTo((b.Position - at).LengthSqr()); });
            foreach (ICrib c in all)
            {
                Route r = actor.CreateRoute();
                if (r.PlanToSlot(c, Slot.RoutingSlot_0).Succeeded()) return c;  // EA's place for a toddler
            }
            return null;
        }

        public class TlbScoreHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim Actor, InteractionObjectPair interactionObjectPair)
            {
                float r = ScoreOrig(Actor, interactionObjectPair);
                try
                {
                    if (r >= 1f || !sTlbScoreArmed) return r;
                    Sim child = interactionObjectPair.Target as Sim;
                    Sleep s = TlbSleep(child);
                    if (s != null && TlbMay(Actor, child, s) && ShortcutOn("floortocrib")) return 1f;  // what EA gives a baby, asleep or not
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTlbBed + 2]++; }
                return r;
            }
            public static float ScoreOrig(Sim Actor, InteractionObjectPair interactionObjectPair) { return 0f; }
        }

        public class TlbTouchHook
        {
            public static bool TouchHook(Sim actor, Sim target)
            {
                if (TouchOrig(actor, target)) return true;
                TlbTrip t;
                return target != null && sTlbTrip.Count > 0 && sTlbTrip.TryGetValue(target.ObjectId.Value, out t) && t.Touch && t.Carrier == actor;
            }
            public static bool TouchOrig(Sim actor, Sim target) { return false; }
        }

        // The order on the way "put this child into a crib" of the Sim's own choice, null = picking up for something else.
        static InteractionInstance TlbOrder(PickUpChild pick)
        {
            Sim s = pick.Actor;
            InteractionInstance head = s == null || s.InteractionQueue == null || s.InteractionQueue.TransitionInteraction != pick ? null : s.InteractionQueue.GetHeadInteraction();
            return head != null && head.Autonomous && head.Target == pick.Target && head.GetType() == sChcPutCrib ? head : null;
        }

        // 0 not our case, 1 go on, 2 leave the child alone. Walks to the child.
        static int TlbStart(PickUpChild pick)
        {
            try
            {
                InteractionInstance order = TlbOrder(pick);
                Sim child = pick.Target, s = pick.Actor;
                Sleep sleep = order == null ? null : TlbSleep(child);
                if (!TlbMay(s, child, sleep) || !TlbTry("floortocrib", kTlbBed)) return 0;
                if (sTlbTrip.Count >= 64) sTlbTrip.Clear();
                TlbTrip t = new TlbTrip();
                t.Carrier = s; t.Sleep = sleep.Id; t.Order = order.Id;
                sTlbTrip[child.ObjectId.Value] = t;  // one try per sleep, whatever comes of it
                t.Crib = TlbReach(s, child);
                if (t.Crib == null || !s.RouteToObjectRadius(child, 0.7f)) return 2;  // EA's distance in the same action
                if (TlbSleep(child) != sleep || !t.Crib.IsEmpty()) return 2;
                t.Touch = true;
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTlbBed + 2]++; }
            return 2;
        }

        public class TlbPickHook
        {
            public bool RunHook()
            {
                PickUpChild p = (PickUpChild)(object)this;
                int go = TlbStart(p);
                if (go == 2) return false;
                if (go == 0) return RunOrig();
                try { return RunOrig(); }
                finally { TlbHandsOff(p.Target); }
            }
            public bool RunOrig() { return false; }
        }

        static void TlbHandsOff(Sim child)
        {
            TlbTrip t;
            if (child != null && sTlbTrip.TryGetValue(child.ObjectId.Value, out t)) t.Touch = false;
        }

        // The way to the crib that is queued behind this action, 0 = none.
        static ulong TlbWay(InteractionInstance i)
        {
            foreach (InteractionInstance n in i.InstanceActor.InteractionQueue.InteractionList) if (n != i && !n.Cancelled && n.GetType() == sChcInCrib) return n.Id;
            return 0;
        }

        static TlbTrip TlbOf(Sim child, InteractionInstance order)
        {
            TlbTrip t;
            return child != null && sTlbTrip.TryGetValue(child.ObjectId.Value, out t) && t.Order == order.Id && t.Crib != null ? t : null;
        }

        public abstract class TlbCribHook : Interaction<Sim, Sim>
        {
            // to the crib that can be reached; EA would take the nearest one
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                TlbTrip t = TlbOf(Target, i);
                if (t == null || !t.Crib.IsEmpty()) { if (!RunOrig()) return false; }
                else
                {
                    BeginCommodityUpdates();
                    Actor.InteractionQueue.PushAsContinuation(t.Crib.PutInCrib(Actor), true);
                    EndCommodityUpdates(true);
                    if (ShortcutOn("cribchoice")) ChcNote(i, false);  // the next one when somebody takes it meanwhile
                }
                if (t != null) t.Way = TlbWay(i);
                return true;
            }
            public bool RunOrig() { return false; }
        }

        // In the crib EA puts a child to sleep that is still tired. One that has slept a while on the floor is not, so it gets the same
        // sleep from here.
        static void TlbInBed(InteractionInstance i, Sim child, bool ok)
        {
            try
            {
                TlbTrip t;
                if (child == null || !sTlbTrip.TryGetValue(child.ObjectId.Value, out t) || t.Way == 0 || t.Way != i.Id) return;
                if (!ok) { t.Way = TlbWay(i); return; }  // cribchoice may have queued the next crib
                if (child.Posture == null || !(child.Posture.Container is ICrib)) return;  // changing clothes first, this action comes again
                t.Way = 0;
                if (!child.IsSleeping && !child.InteractionQueue.HasInteractionOfType(Sleep.Singleton))
                    child.InteractionQueue.Add(Sleep.Singleton.CreateInstance(child, child, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, false));  // as EA does there
                TlbDone(child.IsSleeping || child.InteractionQueue.HasInteractionOfType(Sleep.Singleton), kTlbBed);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kTlbBed + 2]++; }
        }

        public class TlbInHook
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim s = i.InstanceActor, child = s == null || s.CarryingChildPosture == null ? null : s.CarryingChildPosture.Child;
                bool r = RunOrig();
                TlbInBed(i, child, r);
                return r;
            }
            public bool RunOrig() { return false; }
        }
    }
}
