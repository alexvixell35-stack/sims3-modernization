using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // chairtocrib (docs/12803): an exhausted toddler left in the high chair is put to bed.
    //
    // BuffExhausted queues Sleep once, and only when the toddler stands. Sleep by free will asks for a crib or for standing too. In the chair neither is true, and the rule that calls
    // a grown Sim away from his leisure has its Energy limit at -101 while Energy ends at -100. So the toddler cries and waits for somebody to pick Hold or PutChildInCrib by chance.
    //
    // Here the cry (Sim.CryingBabyInLot, every 15 minutes while the moodlet is there) gives one free teen or older Sim of the home the game's own PutChildInCrib, as an ordinary
    // free-will action that can be cancelled. Nobody is woken: a sleeper counts only when the game has already sent him to this child. Nothing when the toddler is very hungry (the
    // game's Sleep refuses then), is eating, or no crib is free. One try an hour for each child. Nothing new in a save.
    //
    // Counters: [126260] would (off), [126261] sent (on), [126262] errors.
    public static partial class Fixes
    {
        const int kHctSlot = 126260;
        const float kHctPause = 60f;  // minutes between two tries for one child
        static readonly Dictionary<ulong, DateAndTime> sHctTried = new Dictionary<ulong, DateAndTime>();
        static InteractionDefinition sHctBed, sHctHold;

        static void ApplyChairToCrib()
        {
            Type bed = typeof(Sim).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutChildInCrib"), hold = typeof(HighChairBase).GetNestedType("Hold", BindingFlags.NonPublic | BindingFlags.Public);
            FieldInfo b = bed == null ? null : bed.GetField("Singleton", kStaticAll), h = hold == null ? null : hold.GetField("Singleton", kStaticAll);
            if (b == null || h == null) { PatchCounters()[kHctSlot + 2]++; return; }
            sHctBed = b.GetValue(null) as InteractionDefinition;
            sHctHold = h.GetValue(null) as InteractionDefinition;
            Patch(typeof(Sim), "CryingBabyInLot", Type.EmptyTypes, typeof(HctCryHook), "CryHook", "CryOrig");
        }

        // The high chair an exhausted toddler is stuck in at home, else null.
        static HighChair HctChair(Sim child)
        {
            if (child == null || child.HasBeenDestroyed || !child.IsHuman || !child.SimDescription.Toddler || child.Posture == null || child.IsSleeping) return null;
            HighChair chair = child.Posture.Container as HighChair;
            if (chair == null || chair.Toddler != child || chair.FoodBowl != null || chair.BabyBottle != null) return null;
            if (child.LotHome == null || child.LotCurrent != child.LotHome || child.LotCurrent.IsFireOnLot()) return null;
            if (child.CurrentInteraction != null || child.InteractionQueue.Count > 0) return null;
            return child.BuffManager.HasElement(BuffNames.Exhausted) && !child.BuffManager.HasAnyElement(BuffNames.VeryHungry, BuffNames.Starving) ? chair : null;
        }

        // The crib PutChildInCrib would take: the nearest empty one.
        static ICrib HctCrib(Sim child)
        {
            ICrib best = null;
            float near = float.MaxValue;
            foreach (ICrib c in Sims3.Gameplay.Queries.GetObjects<ICrib>(child.LotCurrent))
            {
                float d = (c.Position - child.Position).LengthSqr();
                if (c.IsEmpty() && d < near) { near = d; best = c; }
            }
            return best;
        }

        static bool HctReacts(InteractionInstance i, Sim child) { return i is ReactToDisturbance && i.Target == child; }

        // Is somebody already going to the child or its chair?
        static bool HctSomebodyGoes(Sim child, HighChair chair)
        {
            foreach (Sim s in child.LotCurrent.GetSims())
            {
                if (s == null || s == child || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i != null && !i.Cancelled && (i.Target == child || i.Target == chair) && !HctReacts(i, child)) return true;
            }
            return false;
        }

        // Free: awake or on his way to the noise, nothing in the arms, no order of the player and nothing the game itself puts first.
        static bool HctFree(Sim s, Sim child)
        {
            if (s == null || s == child || s.HasBeenDestroyed || !s.IsHuman || s.Household != child.Household || !s.SimDescription.TeenOrAbove || s.InteractionQueue == null) return false;
            if (s.IsEP11Bot && !s.TraitManager.HasElement(TraitNames.RoboNannyChip)) return false;
            if (s.CarryingChildPosture != null || s.CarryingPetPosture != null) return false;
            // The game's own rule: free will is off in the options, or for this Sim now (tends a bar by order of the player, is in a wedding, is dazed); the queue can be empty then.
            if (s.Autonomy == null || !s.Autonomy.CanRunLocalAutonomy()) return false;
            bool called = false, first = true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                bool sleep = first && s.IsSleeping;  // what he is woken from
                first = false;
                if (HctReacts(i, child)) called = true;
                else if (i != null && !sleep && i.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return false;
            }
            return called || !s.IsSleeping;
        }

        static InteractionInstance HctMake(InteractionDefinition d, IGameObject target, Sim who)
        {
            return d.CreateInstance(target, who, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
        }

        // Who goes: the nearest free one, the idle before the busy. The doors he may use and the game's own tests decide too.
        static Sim HctCarer(Sim child)
        {
            HighChair chair = HctChair(child);
            ICrib crib = chair == null ? null : HctCrib(child);
            if (crib == null || HctSomebodyGoes(child, chair)) return null;
            Sim best = null;
            float near = float.MaxValue;
            ulong lot = child.LotCurrent.LotId;
            foreach (Sim s in child.LotCurrent.GetSims())
            {
                if (!HctFree(s, child)) continue;
                float d = s.GetDistanceToObject(child) + (s.InteractionQueue.Count > 0 ? 10000f : 0f);
                if (d >= near || !s.IsAllowedInRoom(lot, chair.RoomId) || !s.IsAllowedInRoom(lot, crib.RoomId)) continue;
                if (!HctMake(sHctHold, chair, s).Test() || !HctMake(sHctBed, child, s).Test()) continue;
                near = d; best = s;
            }
            return best;
        }

        static bool HctPaused(Sim child)
        {
            DateAndTime t;
            if (!sHctTried.TryGetValue(child.ObjectId.Value, out t)) return false;
            float ago = SimClock.ElapsedTime(TimeUnit.Minutes, t);
            return ago >= 0f && ago < kHctPause;  // below 0: another save
        }

        static void HctCry(Sim child)
        {
            try
            {
                if (HctChair(child) == null || HctPaused(child)) return;
                Sim who = HctCarer(child);
                if (who == null) return;
                if (!ShortcutOn("chairtocrib")) { PatchCounters()[kHctSlot]++; return; }
                if (sHctTried.Count >= 64) sHctTried.Clear();
                sHctTried[child.ObjectId.Value] = SimClock.CurrentTime();
                if (who.InteractionQueue.Add(HctMake(sHctBed, child, who))) PatchCounters()[kHctSlot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHctSlot + 2]++; }
        }

        public class HctCryHook
        {
            public void CryHook()
            {
                CryOrig();
                HctCry((Sim)(object)this);
            }
            public void CryOrig() { } // receives Sim.CryingBabyInLot
        }
    }
}
