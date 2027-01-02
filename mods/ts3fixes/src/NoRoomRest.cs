using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // noroomrest (docs/12763), ON by default. Counters: 125210 would / 125211 done (notes made) / 125212 errors / 125213 offers refused for the Sim's own note / 125214 for the lot's note.
    //
    // [verified, decompiled] An order that needs a free spot (snowman, snow angel, igloo, a horse's grazing) searches the whole lot and returns false before any walk when there is none. No route
    // failed and no exit reason is set, so neither EA's object block nor autonomyfailcooldown sees it. The offer's Test knows nothing of it (it counts snowmen, or is always true), so free will picks it
    // again at once, and each search of the whole lot can freeze the picture for 0.2 to 2 s.
    // Fix: at the end of such an order of free will a note is made for this Sim, offer and lot (120 game minutes), and one for the lot (5 minutes), because the next Sim there would try the same.
    // A horse's grazing gets no note for the lot: a horse with the atomic grazer trait needs no grass and would find a spot where another one found none.
    // While a note holds, free will scores the offer 0. In memory only; gone when the world is left and after build or buy mode.
    // Left alone: orders of the player, a click on a moodlet and the searches of situations and socials (they score with the flag of free will, but with another search type), Sims on duty for a service, cancelled orders, searches that do not cover a lot, the open land between the lots, socials, and a dog's digging (dognospot, #899).
    public static partial class Fixes
    {
        const int kNrr = 125210;
        const float kNrrSimMin = 120f, kNrrLotMin = 5f;
        const int kNrrMaxSims = 256, kNrrMaxRows = 64;
        const GlobalFunctions.FindGoodLocationStrategies kNrrWide = GlobalFunctions.FindGoodLocationStrategies.SameLot | GlobalFunctions.FindGoodLocationStrategies.Anywhere | GlobalFunctions.FindGoodLocationStrategies.Outdoors;

        sealed class NrrRow { public Type Offer; public ulong Lot; public long From, Until; }
        sealed class NrrMiss { public ulong Order, Lot; }

        static readonly Dictionary<ulong, List<NrrRow>> sNrrSims = new Dictionary<ulong, List<NrrRow>>();  // Sim -> his notes
        static readonly List<NrrRow> sNrrLots = new List<NrrRow>();                                       // the lots' short notes
        static readonly Dictionary<ulong, NrrMiss> sNrrMisses = new Dictionary<ulong, NrrMiss>();          // Sim -> his running order whose last search found nothing
        static bool sNrrAny;      // false = no note at all: the scoring hook's only cost then
        static ObjectGuid sNrrTestSim = ObjectGuid.InvalidObjectGuid;  // set by the check only: this Sim finds no place
        static int sNrrTestMisses;

        static void ApplyNoRoomRest()
        {
            Patch(typeof(GlobalFunctions), "FindGoodLocationNearby", sFibNearbyArgs, typeof(NrrNearHook), "NearHook", "NearOrig");
            Patch(typeof(InteractionQueue), "DeQueue", new Type[] { typeof(bool) }, typeof(NrrQueueHook), "EndHook", "EndOrig");
            Patch(typeof(InteractionObjectPair), "TestAndCalculateScore", new Type[] { typeof(AutonomyT), typeof(AutonomySearchType), typeof(InteractionFlags) }, typeof(NrrScoreHook), "ScoreHook", "ScoreOrig");
        }

        static void NrrClear() { sNrrSims.Clear(); sNrrLots.Clear(); sNrrMisses.Clear(); sNrrAny = false; }
        static void NrrWorldQuit(object sender, EventArgs e) { NrrClear(); }

        // ---- the search ----------------------------------------------------------------------------------------------------

        public class NrrNearHook
        {
            public static bool NearHook(IGameObject obj, ObjectGuid[] objIdsToIgnore, ref Vector3 position, ref Vector3 forward, float offset, GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans fglBools)
            {
                bool r = !NrrForced() && NearOrig(obj, objIdsToIgnore, ref position, ref forward, offset, searches, fglBools);
                NrrSearched(r, searches);
                return r;
            }
            public static bool NearOrig(IGameObject obj, ObjectGuid[] objIdsToIgnore, ref Vector3 position, ref Vector3 forward, float offset, GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans fglBools) { return false; }
        }

        static bool NrrForced()
        {
            if (!sNrrTestSim.IsValid || Simulator.CurrentTask != sNrrTestSim) return false;
            sNrrTestMisses++;
            return true;
        }

        // Only the last search of an order counts: many try a second time in another way.
        static void NrrSearched(bool found, GlobalFunctions.FindGoodLocationStrategies searches)
        {
            if (found && sNrrMisses.Count == 0) return;
            try
            {
                if (found) { sNrrMisses.Remove(Simulator.CurrentTask.Value); return; }
                if ((searches & kNrrWide) == 0) return;
                Sim s = FibTaskSim();
                if (s == null || s.InteractionQueue == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return;
                InteractionInstance i = s.InteractionQueue.GetHeadInteraction();
                if (i == null || i != s.CurrentInteraction || !NrrFreeWill(i)) return;
                if (sNrrMisses.Count >= kNrrMaxSims) sNrrMisses.Clear();
                NrrMiss m = new NrrMiss();
                m.Order = i.Id;
                m.Lot = s.LotCurrent.LotId;
                sNrrMisses[s.ObjectId.Value] = m;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNrr + 2]++; }
        }

        // ---- the end of the order ------------------------------------------------------------------------------------------

        // The laptop's order is made without the mark of free will, only with its rank.
        static bool NrrFreeWill(InteractionInstance i) { return i.GetPriority().Level <= InteractionPriorityLevel.Autonomous && (i.Autonomous || i is Sim.UseLaptopHere); }

        // What free will is offered for this order. Most are their own offer; these are pushed by another one.
        static Type[] NrrOffers(InteractionInstance i)
        {
            if (i is Snowman.MakeSnowman) return NrrTypes(Snowman.AutonomousMakeSnowman.Singleton, null);
            if (i is SnowAngel.MakeSnowAngel) return NrrTypes(SnowAngel.AutonomousMakeSnowAngel.Singleton, null);
            if (i is Terrain.MakeIgloo) return NrrTypes(Terrain.AutonomousMakeIgloo.Singleton, null);
            if (i is LeafPile.Rake) return NrrTypes(LeafPile.AutonomousRake.Singleton, null);
            if (i is Sim.HorseGraze) return NrrTypes(Sim.HorseGrazeAutonomy.Singleton, null);
            if (i is Sim.HorseDig) return NrrTypes(Sim.HorseDigAutonomy.Singleton, null);
            if (i is Sim.HorseScratchBack) return NrrTypes(Sim.HorseScratchBackAutonomy.Singleton, null);
            if (i is Sim.UseLaptopHere) return NrrTypes(ComputerLaptop.UseLaptopHereFromInventory.Singleton, Sim.UseLaptopHereSolo.Singleton);
            return i.InteractionDefinition == null ? new Type[0] : NrrTypes(i.InteractionDefinition, null);
        }

        static Type[] NrrTypes(object a, object b) { return b == null ? new Type[] { a.GetType() } : new Type[] { a.GetType(), b.GetType() }; }

        static void NrrEnded(InteractionQueue q, bool succeeded)
        {
            try
            {
                InteractionInstance i = q.GetHeadInteraction();
                Sim s = i == null ? null : i.InstanceActor;
                NrrMiss m;
                if (s == null || !sNrrMisses.TryGetValue(s.ObjectId.Value, out m)) return;
                sNrrMisses.Remove(s.ObjectId.Value);
                if (succeeded || m.Order != i.Id || i.Cancelled || s.ExitReason != ExitReason.None || s.IsPerformingAService) return;
                if (i is Sim.DogDig || i is SocialInteractionBase || (i.Target is Sim && i.Target != s)) return;
                if (!ShortcutOn("noroomrest")) { PatchCounters()[kNrr]++; return; }
                NrrNote(s.ObjectId.Value, m.Lot, NrrOffers(i), !(i is Sim.HorseGraze));
                PatchCounters()[kNrr + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNrr + 2]++; }
        }

        public class NrrQueueHook
        {
            public void EndHook(bool succeeded)
            {
                if (sNrrMisses.Count > 0) NrrEnded((InteractionQueue)(object)this, succeeded);
                EndOrig(succeeded);
            }
            public void EndOrig(bool succeeded) { }
        }

        // ---- the notes -----------------------------------------------------------------------------------------------------

        static void NrrNote(ulong sim, ulong lot, Type[] offers, bool forLot)
        {
            LotManager.ExitingBuildBuyMode -= NrrClear;
            LotManager.ExitingBuildBuyMode += NrrClear;
            World.OnWorldQuitEventHandler -= NrrWorldQuit;
            World.OnWorldQuitEventHandler += NrrWorldQuit;
            List<NrrRow> mine;
            if (!sNrrSims.TryGetValue(sim, out mine))
            {
                if (sNrrSims.Count >= kNrrMaxSims) sNrrSims.Clear();  // bounded: whoever is forgotten fails once more
                mine = new List<NrrRow>();
                sNrrSims[sim] = mine;
            }
            foreach (Type t in offers)
            {
                NrrPut(mine, t, lot, kNrrSimMin);
                if (forLot) NrrPut(sNrrLots, t, lot, kNrrLotMin);
            }
            sNrrAny = true;
        }

        static void NrrPut(List<NrrRow> rows, Type offer, ulong lot, float minutes)
        {
            long now = SimClock.CurrentTicks;
            for (int k = rows.Count - 1; k >= 0; k--)
                if (now < rows[k].From || now >= rows[k].Until || (rows[k].Offer == offer && rows[k].Lot == lot)) rows.RemoveAt(k);
            if (rows.Count >= kNrrMaxRows) rows.RemoveAt(0);
            NrrRow r = new NrrRow();
            r.Offer = offer;
            r.Lot = lot;
            r.From = now;
            r.Until = now + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            rows.Add(r);
        }

        static bool NrrHolds(List<NrrRow> rows, Type offer, ulong lot, long now)
        {
            for (int k = 0; k < rows.Count; k++)
                if (rows[k].Offer == offer && rows[k].Lot == lot && now >= rows[k].From && now < rows[k].Until) return true;  // before From: an earlier save was loaded
            return false;
        }

        // ---- the offer -----------------------------------------------------------------------------------------------------

        static bool NrrRefuse(InteractionObjectPair p, AutonomyT a, AutonomySearchType search, InteractionFlags flags)
        {
            if (search != AutonomySearchType.Autonomy) return false;  // only free will's own run has this type
            try
            {
                Sim s = a.Actor;
                InteractionDefinition d = p.InteractionDefinition;
                if (s == null || d == null || s.LotCurrent == null) return false;
                List<NrrRow> mine;
                bool have = sNrrSims.TryGetValue(s.ObjectId.Value, out mine);
                if (!have && sNrrLots.Count == 0) return false;
                long now = SimClock.CurrentTicks;
                ulong lot = s.LotCurrent.LotId;
                Type t = d.GetType();
                bool own = have && NrrHolds(mine, t, lot, now);
                if (!own && !NrrHolds(sNrrLots, t, lot, now)) return false;
                // OverrideInteractionParameters: the game looks for a posture of an order that was given already
                if ((flags & InteractionFlags.Autonomous) == 0 || (flags & InteractionFlags.UserDirected) != 0 || a.OverrideInteractionParameters.HasValue || s.IsPerformingAService || !ShortcutOn("noroomrest")) return false;
                PatchCounters()[kNrr + (own ? 3 : 4)]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kNrr + 2]++; return false; }
        }

        public class NrrScoreHook
        {
            public float ScoreHook(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags)
            {
                if (sNrrAny && NrrRefuse((InteractionObjectPair)(object)this, autonomy, autonomySearchType, flags)) return 0f;
                return ScoreOrig(autonomy, autonomySearchType, flags);
            }
            public float ScoreOrig(AutonomyT autonomy, AutonomySearchType autonomySearchType, InteractionFlags flags) { return 0f; }
        }
    }
}
