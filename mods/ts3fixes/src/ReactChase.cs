using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Routing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petreactstay, followlimit (docs/12764), ON by default (EA bug). No tuning change, nothing new in a save, nobody is moved.
    // RoutingComponent.RouteToDynamicObjectRadius follows a target that moves: the way is cut into pieces of 1 m, and after each the game plans again when the target
    // went more than 3 m. Nothing ends this while the target keeps ahead. An order of the same priority (passing out of exhaustion) waits behind it.
    // Here the same place looks at the orders that only react to somebody. The walk ends where the Sim or pet is when the target
    // - has left the lot it was on and is out of reach, or
    // - is clearly further away than at the start, or
    // - went elsewhere and the follower has come no nearer for long enough. Somebody who started far away and gets nearer is not stopped.
    // The order then goes on as after any walk that failed: a pet plays its reaction there. The state is kept here and not in the route, which a save would contain.
    public static partial class Fixes
    {
        const int kRchPet = 125240;     // petreactstay: would (walks past the limit, off) / done (ended, on) / errors / walks looked at / target left the lot / further away / too long
        const int kRchFollow = 125250;  // followlimit: the same
        const int kRchEarly = 125247;   // errors before it was known whose order it is
        const float kRchReach = 10f;    // m; a target that left the lot is still met when it is this near
        const float kRchMargin = 15f;   // m further away than at the start
        const float kRchMoved = 5f;     // m; a target this near its first place has not gone anywhere, so time does not count
        const float kRchNearer = 3f;    // m nearer than ever before: the time starts again
        const float kRchPetMinutes = 15f, kRchFollowMinutes = 30f;

        const int kRchPetKind = 1, kRchPushed = 2, kRchByItself = 3, kRchLoops = 4;
        static readonly Dictionary<Type, int> sRchKinds = new Dictionary<Type, int>();

        sealed class RchWalk { public Route Way; public int Slot; public Lot Lot; public Vector3 From; public float Gap, Best; public DateAndTime Since; public bool Told, Ends; }
        static readonly Dictionary<ObjectGuid, RchWalk> sRchWalks = new Dictionary<ObjectGuid, RchWalk>();

        // For the check only: the numbers of its own two Sims, in the order of the counters.
        static ObjectGuid sRchOwnSim, sRchOwnTarget;
        static readonly int[] sRchOwn = new int[10];

        static void RchCount(Sim me, GameObject to, int slot, int n)
        {
            PatchCounters()[slot + n]++;
            if (me.ObjectId == sRchOwnSim && to.ObjectId == sRchOwnTarget) sRchOwn[n]++;
        }

        static void RchAdd(Assembly a, int kind, string name)
        {
            Type t = a.GetType("Sims3.Gameplay." + name, false);
            if (t == null) AppliedLog().Add("followlimit: not found: " + name); else sRchKinds[t] = kind;
        }

        static void ApplyReactChase()
        {
            sRchKinds[typeof(PetReactions.ReactPositivePet)] = kRchPetKind;
            sRchKinds[typeof(PetReactions.ReactNeutralPet)] = kRchPetKind;
            sRchKinds[typeof(PetReactions.ReactNegativePet)] = kRchPetKind;
            Assembly g = typeof(Sim).Assembly, o = typeof(BarAdvanced).Assembly;
            // orders the game gives
            RchAdd(g, kRchPushed, "Actors.Sim+FollowParent");  // curfew: a child whose parent is gone goes home by itself
            RchAdd(g, kRchPushed, "Actors.Sim+AskToBehave");
            RchAdd(g, kRchPushed, "Actors.Sim+PlayPretend");
            RchAdd(g, kRchPushed, "Actors.Sim+AskForVaccination");
            RchAdd(g, kRchPushed, "ActorSystems.Pregnancy+ReactToContraction");
            RchAdd(g, kRchPushed, "ActorSystems.Pregnancy+HaveLitter");
            RchAdd(g, kRchPushed, "ActorSystems.OccultFrankenstein+MyBestFriendIntroduction");
            RchAdd(g, kRchPushed, "CelebritySystem.TakeCellPhonePhotoSingleSim");
            RchAdd(g, kRchPushed, "Services.BurglarSituation+ReactToBurglar");
            RchAdd(g, kRchPushed, "Services.DancerServiceSituation+RouteCloseToHost");
            RchAdd(g, kRchPushed, "Situations.PoliceBreakJuiceKeggerPartySituation+RouteToStudentAndComplain");
            RchAdd(g, kRchPushed, "Situations.PoliceBreakTeenPartySituation+RouteToTeenAndComplain");
            RchAdd(g, kRchPushed, "Objects.Cane+TraitHarassWithCane");
            RchAdd(o, kRchPushed, "Objects.Miscellaneous.BringInNewspaper");
            RchAdd(o, kRchPushed, "Objects.Counters.BarAdvanced+WaitForOrderedDrink");
            // these walk again and again until they have a reason to end
            RchAdd(g, kRchLoops, "Actors.Sim+AskForAutograph");
            RchAdd(g, kRchLoops, "Actors.Sim+Celebrate");
            RchAdd(g, kRchLoops, "Situations.MedicalEmergencySituation+StartPanic+MedicalEmergencyPanic");
            // also in the player's menu: only when a Sim or pet does it by itself
            RchAdd(g, kRchByItself, "Actors.Sim+ShooStray");
            RchAdd(g, kRchByItself, "Actors.Sim+BaseScare");
            RchAdd(g, kRchByItself, "Actors.Sim+WatchExhibition");
            RchAdd(g, kRchByItself, "Actors.Sim+WatchComedyShow");
            RchAdd(g, kRchByItself, "Actors.Sim+PetInvenstigateStrageSim");
            RchAdd(g, kRchByItself, "ActorSystems.AlienUtils+BioBoost");
            RchAdd(g, kRchByItself, "ActorSystems.AlienUtils+ScanSim");
            RchAdd(g, kRchByItself, "Roles.NPCAnimal+WatchNPCAnimal");
            RchAdd(g, kRchByItself, "PetSystems.WildHorses+WatchWildHorse");
            if (!Patch(typeof(SimSteeringAdaptor), "HandleEventSegmentComplete", null, typeof(RchHook), "PieceHook", "PieceOrig"))
                AppliedLog().Add("petreactstay, followlimit: not found: SimSteeringAdaptor.HandleEventSegmentComplete");
        }

        // The kind of an order, 0 = follows as the game has it. Classes made from one in the list (AskToStop, ScareSim) count as that one.
        static int RchKind(InteractionInstance i)
        {
            if (i == null) return 0;
            int kind;
            Type own = i.GetType();
            if (!sRchKinds.TryGetValue(own, out kind))
            {
                for (Type t = own.BaseType; t != null && kind == 0; t = t.BaseType) sRchKinds.TryGetValue(t, out kind);
                sRchKinds[own] = kind;
            }
            if (kind == 0 || kind == kRchPetKind) return kind;
            if (kind == kRchByItself) return i.Autonomous ? kind : 0;
            return !i.Autonomous && i.GetPriority().Level == InteractionPriorityLevel.UserDirected ? 0 : kind;  // the player's own order
        }

        static float RchFar(Vector3 a, Vector3 b) { a.y = b.y; return (a - b).Length(); }

        // After each metre of a walk that follows something. True: the walk ends here. "errors" is the counter for an exception.
        static bool RchEnds(RouteContext x, RouteEvent re, ref int errors)
        {
            Route way = x == null ? null : x.ActiveRoute;
            if (way == null || !way.GetOption(Route.RouteOption.MakeDynamicObjectAdjustments) || re.Data2 == way.LastSegment) return false;
            Sim me = x.RoutingObject as Sim;
            GameObject to = x.DestObj;
            if (me == null || to == null || me.InteractionQueue == null) return false;
            InteractionInstance order = me.CurrentInteraction;
            int kind = RchKind(order);
            if (kind == 0) return false;
            int slot = kind == kRchPetKind ? kRchPet : kRchFollow;
            errors = slot + 2;
            RchWalk w;
            if (!sRchWalks.TryGetValue(me.ObjectId, out w) || !object.ReferenceEquals(w.Way, way))
            {
                if (sRchWalks.Count > 100) sRchWalks.Clear();
                w = new RchWalk();
                w.Way = way; w.Slot = slot; w.From = to.Position; w.Gap = w.Best = RchFar(me.Position, to.Position); w.Since = SimClock.CurrentTime();
                w.Lot = LotManager.GetLotAtPoint(to.Position);
                sRchWalks[me.ObjectId] = w;
                RchCount(me, to, slot, 3);
                return false;
            }
            DateAndTime now = SimClock.CurrentTime();
            if (me.RoutingComponent.RoutingParent != null) { w.Since = now; return false; }  // in a car or boat: not before getting out, and the ride does not count
            bool on = ShortcutOn(slot == kRchPet ? "petreactstay" : "followlimit");
            if (w.Told && !on) return false;
            bool elsewhere = w.Lot != null && !w.Lot.IsWorldLot && LotManager.GetLotAtPoint(to.Position) != w.Lot;
            int why = RchWhy(w, RchFar(me.Position, to.Position), RchFar(to.Position, w.From), elsewhere, now, slot == kRchPet ? kRchPetMinutes : kRchFollowMinutes);
            if (why == 0) return false;
            if (!w.Told) { w.Told = true; RchCount(me, to, slot, why); if (!on) RchCount(me, to, slot, 0); }
            if (!on) return false;
            if (!w.Ends) { w.Ends = true; RchCount(me, to, slot, 1); }
            way.Stop(StopMode.kStop_Hard);  // as the game's own PetFollow stops
            if (kind == kRchLoops) me.AddExitReason(ExitReason.CanceledByScript);  // the one reason that ends all three
            return true;
        }

        // 0 = go on, 4 = the target left the lot, 5 = further away than at the start, 6 = no nearer for too long.
        // gap: from the follower to the target; moved: from the target's first place to where it is; elsewhere: the target is on another lot than at the start.
        static int RchWhy(RchWalk w, float gap, float moved, bool elsewhere, DateAndTime now, float minutes)
        {
            if (gap < w.Best - kRchNearer) { w.Best = gap; w.Since = now; }
            if (gap > kRchReach && elsewhere) return 4;
            if (gap > w.Gap + kRchMargin && moved > kRchMargin) return 5;  // not when only the way goes round something
            if (moved > kRchMoved && SimClock.ElapsedTime(TimeUnit.Minutes, w.Since, now) > minutes) return 6;
            return 0;
        }

        // `this` is the game's SimSteeringAdaptor.
        public class RchHook
        {
            public void PieceHook(RouteContext context, RouteEvent re)
            {
                int errors = kRchEarly;
                try { if (RchEnds(context, re, ref errors)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[errors]++; }
                PieceOrig(context, re);
            }
            public void PieceOrig(RouteContext context, RouteEvent re) { } // receives SimSteeringAdaptor.HandleEventSegmentComplete
        }
    }
}
