using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Three choices animals make by themselves (docs/12787). All ON by default. Orders of the player are never weighed here. No tuning file is changed, nothing new in a save.
    // [verified, decompiled and read in the shipped tuning]
    //
    //   foalsupper  The foal's own bottle order offers hunger 7, a tiny number, and its test asks only for a human who is a child or older. Somebody asleep is offered at full
    //               score and the order ends in the same moment (BeginSocialInteraction, SocialNotAvailableOnTarget, no exit reason, so nothing blocks the next try). Somebody on
    //               an order of the player lets the foal stand for 15 minutes (kNumMinToWaitOnPreSync). Here the choice is weighed: nothing for a person who cannot feed now,
    //               nothing for a foal above 40, more the hungrier it is and in the evening. People feed foals by free will already (SimActorDefinition offers LookAfterHorse
    //               with PetHungerScoringFunction), nothing is added there.
    //   petgetup    A dog or cat that lay down on the floor by itself scores 0 for 60 minutes on everything it cannot do lying (PetSurfacePosture, kTimeToStayInPeSurfacePosture),
    //               its bowl and the way out included. In need it may get up at once, once an hour at most. The game sets that hour only for a lie-down by free will
    //               (LayDownHere.Run), so one the player ordered never had it.
    //   pettired    Running and galloping about only burn energy, and the game offers them at any hour and to an animal close to dropping (its test stops at the tired moodlet).
    //               A horse is different: galloping is its main cure by free will for the need to run, and no moodlet makes it look for one. In want of it (below -60) the night does not
    //               count, and being tired counts half; close to dropping it stays 0.
    //               FollowGallop is pushed by the galloping horse and never chosen, so it is not weighed.
    public static partial class Fixes
    {
        const int kPnwFoal = 125990;   // offers the fix would weigh (off) / weighed (on) / errors / persons left out (on)
        const int kPnwUp = 126000;     // offers held back from a pet in need (off) / pets let up (on) / errors / offers held back because it was let up within the hour
        const int kPnwTired = 126010;  // offers the fix would weigh lower (off) / weighed lower (on) / errors
        const float kPnwHungry = -35f, kPnwBladder = -30f;

        sealed class PnwRow { public InteractionTuning Tuning; public ScoringFunctionDelegate Before; }

        static readonly Dictionary<string, PnwRow> sPnwRows = new Dictionary<string, PnwRow>();
        static readonly ScoringFunctionDelegate sPnwFoalScore = new ScoringFunctionDelegate(PnwFoalScore), sPnwTiredScore = new ScoringFunctionDelegate(PnwTiredScore);
        static readonly FieldInfo sPnwStamp = typeof(PetSurfacePosture).GetField("mPreferSurfacePostureTimeStamp", kInstAll);
        static readonly Dictionary<ulong, long> sPnwLet = new Dictionary<ulong, long>();  // when this pet was last let up
        static InteractionDefinition sPnwHalf;
        static Sim sPnwAsked;         // the need of a lying pet is asked for every offer of a search: the answer is kept for the moment
        static long sPnwAskedAt = -1;
        static bool sPnwAskedNeed;
        static bool sPnwRaw;          // check only: what the offer scores without this fix
        static float sPnwHour = -1f;  // check only: the hour to think of
        static bool sPnwOldRule;      // check only: as if no horse were in want of a run (the rule as first built)

        const string kPnwSim = "Sims3.Gameplay.Actors.Sim", kPnwBottle = "Sims3.Gameplay.Actors.Sim+BottleFeedFoal+FoalActorDefinition",
            kPnwRun = "Sims3.Gameplay.Actors.Sim+RunAround+Definition", kPnwGallop = "Sims3.Gameplay.Actors.Sim+GallopAround+Definition";

        static void ApplyPetNeedsWise()
        {
            if (sPnwStamp == null) AppliedLog().Add("petgetup: not found: PetSurfacePosture.mPreferSurfacePostureTimeStamp");
            else Patch(typeof(PetSurfacePosture), "GetAutonomyScoreMultiplierForInteraction", new Type[] { typeof(Sim), typeof(IGameObject), typeof(PosturePreconditionOptionsData) },
                typeof(PnwLieHook), "ScoreHook", "ScoreOrig");
            PnwAttachAll();
            World.OnWorldLoadStartedEventHandler -= PnwLoad;
            World.OnWorldLoadStartedEventHandler += PnwLoad;
            World.OnWorldLoadFinishedEventHandler -= PnwLoad;
            World.OnWorldLoadFinishedEventHandler += PnwLoad;
        }

        static void PnwLoad(object sender, EventArgs e) { sPnwLet.Clear(); sPnwAsked = null; sPnwAskedAt = -1; PnwAttachAll(); }

        static void PnwError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        // ---- the scoring functions of three orders ---------------------------------------------------------------------------

        static void PnwAttachAll()
        {
            try
            {
                PnwAttach(kPnwBottle, sPnwFoalScore);
                PnwAttach(kPnwRun, sPnwTiredScore);
                PnwAttach(kPnwGallop, sPnwTiredScore);
            }
            catch (Exception e) { PnwError("petneedswise", kPnwFoal, e); }
        }

        // What is there already is kept and asked first. Once per tuning: when another fix has put its own function over ours, ours is still asked by it and is not set again.
        static void PnwAttach(string order, ScoringFunctionDelegate ours)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(order, kPnwSim);
            if (t == null || object.ReferenceEquals(t.ScoringFunction, ours)) return;
            if (t.ScoringFunction != null && t.ScoringFunctionOnlyAppliesToSpecificCommodity != CommodityKind.None) return;  // it weighs one need only, ours weighs the order
            PnwRow r;
            if (sPnwRows.TryGetValue(order, out r) && object.ReferenceEquals(r.Tuning, t) && !object.Equals(r.Before, t.ScoringFunction)) return;
            r = new PnwRow();
            r.Tuning = t;
            r.Before = t.ScoringFunction;
            sPnwRows[order] = r;
            t.ScoringFunction = ours;
        }

        static float PnwBefore(string order, Sim actor, InteractionObjectPair iop)
        {
            PnwRow r;
            return sPnwRows.TryGetValue(order, out r) && r.Before != null ? r.Before(actor, iop) : 1f;
        }

        static float PnwHour() { return sPnwHour >= 0f ? sPnwHour : SimClock.HoursPassedOfDay; }

        // ---- foalsupper ------------------------------------------------------------------------------------------------------

        // 0 at 40 and above, 2 at 20, 8 at -40 and below; from 18 to 23 h at least 4 below 20.
        static float PnwSupper(float hunger, float hour)
        {
            float f = Math.Max(0f, Math.Min(8f, (40f - hunger) / 10f));
            return hunger < 20f && hour >= 18f && hour < 23f ? Math.Max(4f, f) : f;
        }

        // Can this person give the bottle now? The cheap questions first, then the game's two own tests: the one for talks by free will, and the one the person's half has to pass.
        static bool PnwCanFeed(Sim foal, Sim person)
        {
            if (person.InteractionQueue == null || person.SimRoutingComponent == null || person.IsSleeping || person.SimRoutingComponent.IsInCarSequence() || person.Posture is RidingPosture) return false;
            foreach (InteractionInstance i in person.InteractionQueue.InteractionList)
            {
                if (i.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return false;
                Sim.BottleFeedFoal other = i as Sim.BottleFeedFoal ?? i.LinkedInteractionInstance as Sim.BottleFeedFoal;
                if (other != null && other.InstanceActor != foal) return false;  // another foal
            }
            GreyedOutTooltipCallback tip = null;
            if (!InteractionDefinitionUtilities.IsPass(SocialInteractionA.Definition.CanSocializeWith(null, foal, person, true, ref tip))) return false;
            if (foal.Posture is IInBoxStallPosture) return true;  // the person's half is refused there, but the foal leaves the stall for the bottle
            if (sPnwHalf == null) sPnwHalf = new SocialInteractionB.Definition(null, "", false);
            InteractionInstanceParameters half = new InteractionInstanceParameters(new InteractionObjectPair(sPnwHalf, foal), person, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true);
            return InteractionDefinitionUtilities.IsPass(sPnwHalf.Test(ref half, ref tip));
        }

        public static float PnwFoalScore(Sim actor, InteractionObjectPair iop)
        {
            float before = PnwBefore(kPnwBottle, actor, iop);
            try
            {
                Sim person = iop.Target as Sim;
                if (sPnwRaw || before == 0f || person == null || actor == null || actor.Motives == null || !actor.Motives.HasMotive(CommodityKind.Hunger)) return before;
                int[] c = PatchCounters();
                if (!ShortcutOn("foalsupper")) { c[kPnwFoal]++; return before; }
                c[kPnwFoal + 1]++;
                float f = PnwSupper(actor.Motives.GetValue(CommodityKind.Hunger), PnwHour());
                if (f <= 0f) return 0f;
                if (PnwCanFeed(actor, person)) return before * f;
                c[kPnwFoal + 3]++;
                return 0f;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PnwError("foalsupper", kPnwFoal, e); return before; }
        }

        // ---- petgetup --------------------------------------------------------------------------------------------------------

        static bool PnwInNeed(Sim pet)
        {
            long now = SimClock.CurrentTicks;
            if (now == sPnwAskedAt && object.ReferenceEquals(pet, sPnwAsked)) return sPnwAskedNeed;
            Motives m = pet.Motives;
            sPnwAskedNeed = m != null && (m.GetValue(CommodityKind.Hunger) < kPnwHungry || m.GetValue(CommodityKind.Bladder) < kPnwBladder || m.InMotiveDistress);
            sPnwAsked = pet;
            sPnwAskedAt = now;
            return sPnwAskedNeed;
        }

        // Ends the hour as the game does when it is over. With an empty bowl the pet finds nothing and lies down again; then it stays, as the next time is an hour away.
        static void PnwGetUp(PetSurfacePosture lies, Sim pet)
        {
            try
            {
                if (pet == null || OnWorker() || !PnwInNeed(pet)) return;
                DateAndTime since = (DateAndTime)sPnwStamp.GetValue(lies);
                if (since == DateAndTime.Invalid) return;  // no hour, or it was ended already
                int[] c = PatchCounters();
                if (!ShortcutOn("petgetup")) { c[kPnwUp]++; return; }
                long last, now = SimClock.CurrentTicks;
                ulong id = pet.ObjectId.Value;
                if (sPnwLet.TryGetValue(id, out last) && now >= last && SimClock.ConvertFromTicks(now - last, TimeUnit.Minutes) < 60f) { c[kPnwUp + 3]++; return; }
                if (sPnwLet.Count > 200) sPnwLet.Clear();
                sPnwLet[id] = now;
                sPnwStamp.SetValue(lies, DateAndTime.Invalid);
                c[kPnwUp + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PnwError("petgetup", kPnwUp, e); }
        }

        public class PnwLieHook
        {
            public float ScoreHook(Sim actor, IGameObject target, PosturePreconditionOptionsData options)
            {
                PnwGetUp((PetSurfacePosture)(object)this, actor);
                return ScoreOrig(actor, target, options);
            }
            public float ScoreOrig(Sim actor, IGameObject target, PosturePreconditionOptionsData options) { return 1f; }  // receives PetSurfacePosture.GetAutonomyScoreMultiplierForInteraction
        }

        // ---- pettired --------------------------------------------------------------------------------------------------------

        // Never 0 by the hour alone, only by low energy. The lowest of the three counts, they are not multiplied. mustRun = a horse in want of a run: the night does not count
        // and being tired counts half as much; close to dropping it stays 0.
        static float PnwLively(float hour, float energy, bool elder, bool cat, bool mustRun)
        {
            if (energy < -50f) return 0f;
            if (energy < -20f) return mustRun ? 0.5f : 0.25f;
            if (!mustRun && (hour >= 23f || hour < 5f) && !(cat && energy > 50f)) return 0.25f;
            return elder && hour >= 12f && hour < 15f ? 0.5f : 1f;
        }

        // Dogs and cats have no such need, running about cures nothing for them.
        static bool PnwMustRun(Sim actor)
        {
            return actor.IsHorse && !sPnwOldRule && actor.Motives.HasMotive(CommodityKind.HorseExercise) && actor.Motives.GetValue(CommodityKind.HorseExercise) < -60f;
        }

        public static float PnwTiredScore(Sim actor, InteractionObjectPair iop)
        {
            float before = PnwBefore(actor != null && actor.IsHorse ? kPnwGallop : kPnwRun, actor, iop);
            try
            {
                if (sPnwRaw || before == 0f || actor == null || actor.Motives == null || !actor.Motives.HasMotive(CommodityKind.Energy)) return before;
                float hour = PnwHour(), energy = actor.Motives.GetValue(CommodityKind.Energy);
                bool elder = actor.SimDescription.Elder;
                float f = PnwLively(hour, energy, elder, actor.IsCat, false);
                if (f < 1f && PnwMustRun(actor)) f = PnwLively(hour, energy, elder, false, true);
                if (f >= 1f) return before;
                if (!ShortcutOn("pettired")) { PatchCounters()[kPnwTired]++; return before; }
                PatchCounters()[kPnwTired + 1]++;
                return before * f;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PnwError("pettired", kPnwTired, e); return before; }
        }
    }
}
