using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Nights with a baby (docs/9600). Four switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   babyneedfirst  [83000-83002] a hungry, dirty or lonely baby on the floor is cared for first; the crib comes after
    //   babyoneclaim   [83003-83005] while one teen or adult takes care of a baby or toddler, the others neither go there on their own
    //                  nor stop what they chose themselves because of it
    //   babywalkone    [83006-83008] at night one teen or adult walks over to the crying baby, not everyone who was woken
    //   backtobed      [83009-83011] a Sim woken by noise at night goes back to the same bed when it is quiet
    //
    // Nothing here is kept in a save: who cares for a child is read from the action queues each time; the list of woken Sims and
    // the time a claim began are dropped at a load. Player orders are never refused, changed or cancelled.
    public static partial class Fixes
    {
        const int kBbnNeed = 83000, kBbnClaim = 83003, kBbnWalk = 83006, kBbnBed = 83009;
        const BindingFlags kBbnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). BbnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool BbnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void BbnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool BbnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        sealed class BbnSleeper { public Sim Who; public InteractionDefinition Def; public IGameObject Bed; public int Tries; }
        static readonly Dictionary<ulong, BbnSleeper> sBbnWoken = new Dictionary<ulong, BbnSleeper>();  // by Sim
        static readonly Dictionary<ulong, Sim> sBbnWalker = new Dictionary<ulong, Sim>();               // by child: who walks over now
        static bool sBbnTicking;

        static bool sBbnCribArmed;  // babyneedfirst was on at load

        // From Apply, before EA's start-up binds every [ScoringFunction] to a delegate (Autonomy.FindAllScoringFunctions); from ApplyTuned the hook is refused as "already compiled". The tuning is not read yet: EA's score until ApplyBabyNights arms it.
        static void ApplyBabyCribScore()
        {
            Patch(typeof(ScoringFunctionsForBabiesAndToddlers), "PutBabyOrToddlerInCrib", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(BbnCribHook), "CribHook", "CribOrig");
        }

        static void ApplyBabyNights()
        {
            if (ShortcutOn("babyneedfirst"))
            {
                sBbnCribArmed = true;
                Patch(typeof(ScoringFunctionsForBabiesAndToddlers), "ConvertValueToMultiplier", new Type[] { typeof(Sim), typeof(CommodityKind), typeof(float) }, typeof(BbnCareHook), "CareHook", "CareOrig");
            }
            if (ShortcutOn("babyoneclaim"))
            {
                Patch(typeof(GameObject), "GetInUseAutonomyMultiplier", new Type[] { typeof(Sim) }, typeof(BbnClaimHook), "UseHook", "UseOrig");
                Patch(typeof(Motives), "IsSimLeavingInfantUnattended", new Type[] { typeof(Sim), typeof(Sim) }, typeof(BbnExitHook), "LeaveHook", "LeaveOrig");
            }
            if (ShortcutOn("babywalkone"))
                Patch(typeof(ReactToDisturbance), "Run", Type.EmptyTypes, typeof(BbnWalkHook), "RunHook", "RunOrig");
            if (ShortcutOn("backtobed"))
            {
                Patch(typeof(ReactToDisturbance), "NoiseBroadcastCallback", new Type[] { typeof(Sim), typeof(GameObject), typeof(bool), typeof(Origin), typeof(bool) }, typeof(BbnNoiseHook), "NoiseHook", "NoiseOrig");
                Patch(typeof(Autonomy), "ConsiderSleepingEvenWhenNotSleepy", Type.EmptyTypes, typeof(BbnSleepyHook), "SleepyHook", "SleepyOrig");
            }
            if (ShortcutOn("backtobed") || ShortcutOn("babywalkone") || ShortcutOn("babyoneclaim"))
            {
                World.OnWorldLoadFinishedEventHandler -= BbnWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += BbnWorldLoaded;
            }
        }

        static void BbnWorldLoaded(object sender, EventArgs e) { sBbnWoken.Clear(); sBbnWalker.Clear(); sBbnSince.Clear(); sBbnTicking = false; }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The most urgent of three needs, 0 = none is open: 1 hunger, 2 hygiene, 3 social. Equal needs: in this order.
        internal static int BbnTop(float hunger, float hygiene, float social)
        {
            if (hunger <= 0f && hygiene <= 0f && social <= 0f) return 0;
            return hunger >= hygiene && hunger >= social ? 1 : hygiene >= social ? 2 : 3;
        }

        // What to do with a woken Sim: 0 wait, 1 forget him, 2 back to bed.
        internal static int BbnNext(bool bedtime, bool rested, bool ordered, bool noisy, bool holdsChild, bool free)
        {
            if (!bedtime || rested || ordered) return 1;
            return noisy || holdsChild || !free ? 0 : 2;
        }

        // Is a claim still good? Not when its action has got nowhere for longer than EA lets a Sim wait for another one; an action the
        // child takes part in may last as long as it likes.
        internal static bool BbnGood(bool together, float minutes, float limit) { return together || minutes <= limit; }

        // ---- babyneedfirst -----------------------------------------------------------------------------------------------

        // The open need of a baby that lies on the floor and could be put into a free crib, None = EA's choice stands. Hunger and
        // hygiene are open as soon as EA's own curve scores them; company only with EA's moodlet for it (the curve of company
        // falls long before the baby minds).
        static CommodityKind BbnOpenNeed(Sim baby)
        {
            if (baby == null || baby.HasBeenDestroyed || !baby.SimDescription.Baby || baby.Parent != null || baby.IsSleeping || baby.LotCurrent == null || baby.BuffManager == null) return CommodityKind.None;
            float max = ScoringFunctionsForBabiesAndToddlers.HungerIntensity;
            float hunger = BbnCareHook.CareOrig(baby, CommodityKind.Hunger, max), hygiene = BbnCareHook.CareOrig(baby, CommodityKind.Hygiene, max);
            float social = baby.BuffManager.HasElement(BuffNames.Lonely) || baby.BuffManager.HasElement(BuffNames.Desolate) ? BbnCareHook.CareOrig(baby, CommodityKind.Social, max) : 0f;
            int top = BbnTop(hunger, hygiene, social);
            if (top == 0) return CommodityKind.None;
            foreach (ICrib c in Sims3.Gameplay.Queries.GetObjects<ICrib>(baby.LotCurrent))
                if (c.IsEmpty()) return top == 1 ? CommodityKind.Hunger : top == 2 ? CommodityKind.Hygiene : CommodityKind.Social;
            return CommodityKind.None;
        }

        public class BbnCribHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float CribHook(Sim actor, InteractionObjectPair pair)
            {
                float r = CribOrig(actor, pair);
                try
                {
                    if (r > 0f && sBbnCribArmed && BbnOpenNeed(pair.Target as Sim) != CommodityKind.None && BbnTry("babyneedfirst", kBbnNeed))
                    {
                        PatchCounters()[kBbnNeed + 1]++;
                        return 0f;  // the need has the crib's place (CareHook), the crib waits
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbnNeed + 2]++; }
                return r;
            }
            public static float CribOrig(Sim actor, InteractionObjectPair pair) { return 0f; }
        }

        // All care of a baby is scored through this method. The most urgent need gets what EA gives the crib (1), so the baby is
        // attended to at least as soon as before.
        public class BbnCareHook
        {
            public static float CareHook(Sim sim, CommodityKind motive, float maxIntensity)
            {
                float r = CareOrig(sim, motive, maxIntensity);
                try
                {
                    if (r > 0f && r < 1f && sim.SimDescription.Baby && (motive == CommodityKind.Hunger || motive == CommodityKind.Hygiene || motive == CommodityKind.Social)
                        && ShortcutOn("babyneedfirst") && BbnOpenNeed(sim) == motive) return 1f;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbnNeed + 2]++; }
                return r;
            }
            public static float CareOrig(Sim sim, CommodityKind motive, float maxIntensity) { return 0f; }
        }

        // ---- babyoneclaim ------------------------------------------------------------------------------------------------

        sealed class BbnClaim { public ulong Carer, Action; public DateAndTime Since; }
        static readonly Dictionary<ulong, BbnClaim> sBbnSince = new Dictionary<ulong, BbnClaim>();  // by child
        static readonly FieldInfo sBbnLimit = typeof(InteractionInstance).GetField("kNumMinToWaitOnPreSync", kBbnAll);
        static readonly Type sBbnEats = typeof(HighChairBase).GetNestedType("ToddlerEatFood", kBbnAll), sBbnDrinks = typeof(HighChairBase).GetNestedType("ToddlerDrinkBottle", kBbnAll);

        // The crib or high chair the child is in. Toddlers are not attached to it as babies are, so the posture is asked.
        static IGameObject BbnSeat(Sim child)
        {
            IGameObject c = child.Posture == null ? null : child.Posture.Container;
            return c is ICrib || c is IHighChair ? c : null;
        }

        // The teen or adult whose action of this moment is about this child, not counting walking over because of the noise.
        // Read from the queues, so it ends with the action: done, cancelled, reset, no way there; and with the Sim leaving the lot.
        static Sim BbnCarer(Sim child, Sim not)
        {
            Lot lot = child.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            foreach (Sim s in lot.GetSims())
            {
                if (s == null || s == not || s == child || s.HasBeenDestroyed || !s.IsHuman || !s.SimDescription.TeenOrAbove || s.InteractionQueue == null) continue;
                InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
                if (!BbnFor(i, child)) { i = s.CurrentInteraction; if (!BbnFor(i, child)) continue; }
                if (BbnHolds(child, s, i)) return s;
            }
            return null;
        }

        static bool BbnFor(InteractionInstance i, Sim child)
        {
            if (i == null || i.Cancelled || i.Target == null || i is ReactToDisturbance) return false;
            // cleaning the chair is not looking after the child in it
            return i.Target == child || i.Target == BbnSeat(child) && !(i.InteractionDefinition is CleanableComponent.ICleaningInteractionDefinition);
        }

        // A claim that hangs lapses, so a child is never left alone behind a stuck Sim.
        static bool BbnHolds(Sim child, Sim carer, InteractionInstance i)
        {
            ulong id = child.ObjectId.Value;
            bool together = child.CurrentInteraction != null && child.CurrentInteraction.LinkedInteractionInstance != null;
            BbnClaim c;
            if (!sBbnSince.TryGetValue(id, out c) || c.Carer != carer.ObjectId.Value || c.Action != i.Id)
            {
                if (sBbnSince.Count >= 64) sBbnSince.Clear();
                c = new BbnClaim();
                c.Carer = carer.ObjectId.Value; c.Action = i.Id; c.Since = SimClock.CurrentTime();
                sBbnSince[id] = c;
            }
            return BbnGood(together, SimClock.ElapsedTime(TimeUnit.Minutes, c.Since), sBbnLimit == null ? 0f : (int)sBbnLimit.GetValue(null));
        }

        // Can this Sim do nothing for the child now, because somebody else does? On the way or at work, holding it, or it is
        // eating in the high chair, where EA lets nobody take it out.
        static bool BbnTaken(Sim child, Sim actor)
        {
            if (child == actor || !child.IsHuman || !child.SimDescription.ToddlerOrBelow || !actor.IsHuman || !actor.SimDescription.TeenOrAbove) return false;
            Sim holder = child.Posture == null ? null : child.Posture.Container as Sim;
            if (holder == actor) return false;
            if (holder != null && holder != child) return true;
            Type eats = child.CurrentInteraction == null ? null : child.CurrentInteraction.GetType();
            return eats != null && (eats == sBbnEats || eats == sBbnDrinks) || BbnCarer(child, actor) != null;
        }

        // The child this thing is or holds.
        static Sim BbnChildOf(GameObject o)
        {
            Sim s = o as Sim;
            if (s != null) return s;
            if (!(o is ICrib) && !(o is IHighChair)) return null;
            foreach (Sim u in o.ActorsUsingMe) if (u != null && u.SimDescription != null && u.SimDescription.ToddlerOrBelow && BbnSeat(u) == o) return u;
            return null;
        }

        public abstract class BbnClaimHook : GameObject
        {
            public float UseHook(Sim actor)
            {
                float m = UseOrig(actor);
                try
                {
                    Sim child = m <= 0f || actor == null ? null : BbnChildOf((GameObject)this);
                    if (child == null || !BbnTaken(child, actor) || !BbnTry("babyoneclaim", kBbnClaim)) return m;
                    PatchCounters()[kBbnClaim + 1]++;
                    return 0f;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbnClaim + 2]++; }
                return m;
            }
            public float UseOrig(Sim actor) { return 1f; }
        }

        // EA ends what a teen or adult chose himself while a child of his is hungry, dirty or lonely, so that he goes and helps. Who
        // cannot help now keeps on; once the claim is gone EA's answer counts again, at the next look.
        public class BbnExitHook
        {
            public static bool LeaveHook(Sim actor, Sim infant)
            {
                bool r = LeaveOrig(actor, infant);
                try
                {
                    if (!r || !BbnTaken(infant, actor) || !BbnTry("babyoneclaim", kBbnClaim)) return r;
                    PatchCounters()[kBbnClaim + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbnClaim + 2]++; }
                return r;
            }
            public static bool LeaveOrig(Sim actor, Sim infant) { return false; }
        }

        // ---- babywalkone -------------------------------------------------------------------------------------------------

        // Is another teen or adult with this child, or walking over to it?
        static bool BbnSomebodyGoes(Sim child, Sim me)
        {
            Sim w;
            if (sBbnWalker.TryGetValue(child.ObjectId.Value, out w))
            {
                if (w != null && w != me && !w.HasBeenDestroyed && w.LotCurrent == child.LotCurrent && w.CurrentInteraction is ReactToDisturbance && w.CurrentInteraction.Target == child) return true;
                sBbnWalker.Remove(child.ObjectId.Value);
            }
            return child.Posture != null && child.Posture.Satisfies(CommodityKind.BeingCarried, null) || BbnCarer(child, me) != null;
        }

        // false = walk over as in EA's method
        static bool BbnStay(InteractionInstance i)
        {
            try
            {
                Sim me = i.InstanceActor, child = i.Target as Sim;
                if (me == null || child == null || !me.IsHuman || !child.IsHuman || !child.SimDescription.ToddlerOrBelow || !me.IsTimeForBed) return false;
                if (BbnSomebodyGoes(child, me))
                {
                    if (!BbnTry("babywalkone", kBbnWalk)) return false;
                    PatchCounters()[kBbnWalk + 1]++;
                    return true;
                }
                if (me.SimDescription.TeenOrAbove)
                {
                    if (sBbnWalker.Count >= 64) sBbnWalker.Clear();
                    sBbnWalker[child.ObjectId.Value] = me;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBbnWalk + 2]++; }
            return false;
        }

        public class BbnWalkHook
        {
            // He is out of bed and awake as in EA's game; only the walk is left out.
            public bool RunHook() { return BbnStay((InteractionInstance)(object)this) || RunOrig(); }
            public bool RunOrig() { return false; }
        }

        // ---- backtobed ---------------------------------------------------------------------------------------------------

        public class BbnNoiseHook
        {
            public static void NoiseHook(Sim s, GameObject source, bool isFirstTime, Origin origin, bool isCryingBabyBuffInfinite)
            {
                InteractionInstance sleep = s != null && s.IsSleeping && s.IsHuman ? s.CurrentInteraction : null;
                bool had = sleep != null && s.InteractionQueue.HasInteractionOfType(ReactToDisturbance.Singleton);
                NoiseOrig(s, source, isFirstTime, origin, isCryingBabyBuffInfinite);
                if (sleep != null && !had) BbnWake(s, sleep);
            }
            public static void NoiseOrig(Sim s, GameObject source, bool isFirstTime, Origin origin, bool isCryingBabyBuffInfinite) { }
        }

        static void BbnWake(Sim s, InteractionInstance sleep)
        {
            try
            {
                if (!(sleep is ISleeping) || sleep.Target == null || !s.IsTimeForBed || !s.InteractionQueue.HasInteractionOfType(ReactToDisturbance.Singleton)) return;
                BbnSleeper w = new BbnSleeper();
                w.Who = s; w.Def = sleep.InteractionDefinition; w.Bed = sleep.Target;
                sBbnWoken[s.ObjectId.Value] = w;
                BbnTickLater();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kBbnBed + 2]++; }
        }

        static void BbnTickLater()
        {
            if (sBbnTicking || sBbnWoken.Count == 0 || AlarmManager.Global == null) return;
            sBbnTicking = true;
            AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, BbnTick, "Ts3Fixes.backtobed", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        // Once a game minute while there are woken Sims (also from the forced repro).
        public static void BbnTick()
        {
            sBbnTicking = false;
            foreach (ulong id in new List<ulong>(sBbnWoken.Keys))
            {
                bool done = true;
                try { done = BbnStep(sBbnWoken[id]); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBbnBed + 2]++; }
                if (done) sBbnWoken.Remove(id);
            }
            BbnTickLater();
        }

        // Entertainment the Sim chose himself, nothing he needs.
        static bool BbnLeisure(InteractionInstance i)
        {
            if (i == null || !i.Autonomous || i.MustRun || i.GetPriority().Level > InteractionPriorityLevel.Autonomous || i.InteractionObjectPair == null || i.InteractionObjectPair.Tuning == null) return false;
            Tradeoff t = i.InteractionObjectPair.Tuning.mTradeoff;
            return t != null && t.SatisfiesCommodity(CommodityKind.Fun) && !t.SatisfiesCommodity(CommodityKind.Hunger) && !t.SatisfiesCommodity(CommodityKind.Bladder) && !t.SatisfiesCommodity(CommodityKind.Hygiene)
                && !t.SatisfiesCommodity(CommodityKind.Energy) && !t.SatisfiesCommodity(CommodityKind.LookAfterBabyOrToddler);
        }

        // true = nothing more to do for this Sim
        static bool BbnStep(BbnSleeper w)
        {
            Sim s = w.Who;
            GameObject bed = w.Bed as GameObject;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null || bed == null || bed.HasBeenDestroyed || !bed.InWorld || s.LotCurrent != bed.LotCurrent || !AutonomyRestrictions.IsAnyAutonomyEnabled(s)) return true;
            if (s.IsSleeping)
            {
                if (s.InteractionQueue.HasInteractionOfType(ReactToDisturbance.Singleton)) return false;  // still getting up
                if (w.Tries > 0) PatchCounters()[kBbnBed + 1]++;
                return true;
            }
            bool ordered = s.HasExitReason(ExitReason.UserCanceled), busy = false;
            InteractionInstance fun = null;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null || i.Cancelled) continue;
                if (i is ReactToDisturbance) { busy = true; continue; }
                if (!i.Autonomous) ordered = true;
                else if (BbnLeisure(i)) fun = i;
                else busy = true;
            }
            int next = BbnNext(s.IsTimeForBed, s.Motives.IsMax(CommodityKind.Energy), ordered, s.BuffManager.HasElement(BuffNames.CryingBaby), s.CarryingChildPosture != null, !busy && s.CurrentInteraction == fun);
            if (next != 2) return next == 1;
            if (!BbnTry("backtobed", kBbnBed)) return true;
            InteractionInstance back = w.Def.CreateInstance(bed, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (back == null || !back.Test()) return false;  // EA's own tests: noise in the bedroom, bed taken, coffee
            if (++w.Tries > 3) { PatchCounters()[kBbnBed + 2]++; return true; }  // the way to the bed is blocked: he stays up as in EA's game
            if (!s.InteractionQueue.Add(back)) return false;
            if (fun != null) s.InteractionQueue.CancelInteraction(fun.Id, ExitReason.HigherPriorityNext);  // as when EA's autonomy finds something much better
            return false;  // counted and forgotten when he sleeps
        }

        // EA asks here whether a Sim may go to bed without being tired: at bedtime with Energy at 50 or less. Somebody who was just
        // woken may too, until he sleeps again. His own choice and EA's test of the bed both use it.
        public class BbnSleepyHook
        {
            public bool SleepyHook()
            {
                if (SleepyOrig()) return true;
                if (sBbnWoken.Count == 0) return false;
                Sim s = ((Autonomy)(object)this).Actor;
                return s != null && sBbnWoken.ContainsKey(s.ObjectId.Value) && s.IsTimeForBed && !s.Motives.IsMax(CommodityKind.Energy) && ShortcutOn("backtobed");
            }
            public bool SleepyOrig() { return false; }
        }
    }
}
