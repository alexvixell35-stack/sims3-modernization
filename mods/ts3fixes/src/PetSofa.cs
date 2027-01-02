using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petsofa (tuning kPetSofa, docs/12805, default on): a cat or dog that found no reachable seat on a piece of furniture leaves
    // it alone for a while.
    // [verified, decompiled] PetSurfaceComponent.CanUsePetSurface asks for species and free seats, never whether a seat can be
    // reached. RouteToForEntry plans to the free seats; for an animal further away SimRoutingComponent.PlanToUnusedPart adds a
    // ring around the furniture (weight 0.001), so the first plan "works", the animal walks there, and only the next plan (no
    // ring any more, it is close) fails. The game's own memory is short (GameObject.UpdateBlockTime: the piece is closed to everyone's
    // free will for 1 minute, then scores lower for half an hour), and objfailmemo is cleared by the walk to the ring.
    // Which plans count (PetSofaPlan): only EA's plans to a seat. After a failed one DoRoute's show (DoRouteFailureBehavior) plans
    // the same Route object again to 1-3 m from the blocker and walks there, or turns the animal; and RouteToForEntry ends with
    // one plan to the piece's own routing slots (RouteToSlotList). Neither says anything about a seat.
    //  - Seats with a routing slot (RouteToUnusedPart): a failed plan ends EA's loop, so the first failed plan is the last that
    //    counts. A plan that works without a slot in its result leads to the ring. A new plan far from the end of that walk means
    //    the walk was broken off.
    //  - Seats with a radial place (tables, counters, desks): one plan a place, no show between them. Dog on a bed: one plan.
    // Note: kept per (animal, furniture) when RouteToForEntry returned false, every plan to a seat found no way
    // (ObjFailMemoCore.Fails) and at least one named a thing in the way, none was blocked by a Sim, a seat is still free, and the
    // order was not cancelled or pushed aside (ExitReason.CancelExternal). Kept in both arms; only the refusal asks the switch.
    // End: a later RouteToForEntry that works, kPetSofaHours (kPetSofaShort when a plan named nothing in the way), the lot's
    // portal-cache version (build/buy exit, doors placed, locked, unlocked), any build/buy enter, any of the things in the way or
    // the furniture moved or gone, a world load.
    // Refuse (PetSofaRefuse, from OfmRefuse before EA scores a pair): free will's offers of JumpOnObject, SleepAndNapOnObject and
    // StretchOnObject; and the search for a place to sit or lie for something else the animal does on its own (MotiveFail,
    // PetWatchTV), only when it can do that standing or another surface is left. An order of the player is always tried.
    // Within one order EA's loop cannot go back and forth: after the walk to the ring the animal is inside the radius for
    // "already close", so the ring is left out of every later plan of that order.
    // Counters: see kPetSofaSlot below.
    public static partial class Fixes
    {
        const int kPetSofaSlot = 126280;   // would, refused, errors, notes, notes ended, entries tried, entries that ended in a note
        const float kPetSofaHours = 12f;   // our own number: half a day, for changes the game counts no version for
        const float kPetSofaShort = 2f;    // our own number: something unnamed was in the way too, so its leaving cannot be seen
        const int kPetSofaMax = 256, kPetSofaBlockers = 4;

        sealed class PetSofaNote { public long Until, Stamp; public int Epoch; public ulong[] Blockers; public Vector3[] BlockersAt; public Vector3 At; }
        sealed class PetSofaTry
        {
            public int Left;                 // plans to a seat still to come
            public bool Ring;                // seats with a routing slot: EA may add its ring
            public int Walks, Fails;         // walks to the ring, failed plans to a seat
            public bool SeatWay, Unsure, Unnamed;   // a seat could be reached; a Sim was in the way or the plan had no answer; a plan named nothing
            public Vector3 RingAt;
            public ScriptCore.Route Walk;    // the route of the walk to the ring (the game may plan it again on the way)
            public ScriptCore.Route Failed;  // plans on this object are EA's show from now on
            public readonly List<ulong> Blockers = new List<ulong>();
            public bool Ended, Noted;        // for the check: the try ran to its end; it left a note
            public ExitReason Exit;          // for the check: what the animal had been told, and where it stood, at that moment
            public Vector3 EndAt;
        }
        struct PetSofaKey : IEquatable<PetSofaKey>
        {
            public ulong Pet, Thing;
            public PetSofaKey(ulong pet, ulong thing) { Pet = pet; Thing = thing; }
            public bool Equals(PetSofaKey o) { return Pet == o.Pet && Thing == o.Thing; }
            public override bool Equals(object o) { return o is PetSofaKey && Equals((PetSofaKey)o); }
            public override int GetHashCode() { return (Pet ^ (Thing * 31UL)).GetHashCode(); }
        }

        static readonly Dictionary<PetSofaKey, PetSofaNote> sPetSofaNotes = new Dictionary<PetSofaKey, PetSofaNote>();
        static readonly Dictionary<ulong, PetSofaTry> sPetSofaTries = new Dictionary<ulong, PetSofaTry>();   // animals inside RouteToForEntry now
        static PetSofaKey sPetSofaWatch;         // the check's own animal and piece (0, 0: no check runs); other animals never touch the next two
        static PetSofaTry sPetSofaLast;          // the last try of that animal at that piece
        static int sPetSofaWatchNo;              // how often the fix kept that piece from that animal
        static ulong sPetSofaElsePet;            // PetSofaElsewhere's answer for this animal and tick
        static long sPetSofaElseAt = -1;
        static bool sPetSofaElse;

        static void ApplyPetSofa()
        {
            Patch(typeof(PetSurfaceComponent), "RouteToForEntry", new Type[] { typeof(Sim), typeof(Slot), typeof(PetSurfaceData).MakeByRefType(), typeof(Slot).MakeByRefType(), typeof(object).MakeByRefType() },
                typeof(PetSofaHook), "EntryHook", "EntryOrig");
            World.OnWorldLoadStartedEventHandler -= PetSofaWorld;
            World.OnWorldLoadStartedEventHandler += PetSofaWorld;
            World.OnWorldQuitEventHandler -= PetSofaWorld;
            World.OnWorldQuitEventHandler += PetSofaWorld;
        }

        static void PetSofaWorld(object sender, EventArgs e) { sPetSofaNotes.Clear(); sPetSofaTries.Clear(); sPetSofaElseAt = -1; }

        public class PetSofaHook
        {
            public bool EntryHook(Sim s, Slot preferredSlot, out PetSurfaceData partToUse, out Slot routingSlot, out object sitContext)
            {
                PetSofaBegin((PetSurfaceComponent)(object)this, s);
                bool done = false, ok = false;
                try
                {
                    ok = EntryOrig(s, preferredSlot, out partToUse, out routingSlot, out sitContext);
                    done = true;
                }
                finally { PetSofaEnd((PetSurfaceComponent)(object)this, s, done, ok); }
                return ok;
            }
            // receives PetSurfaceComponent.RouteToForEntry's original header
            public bool EntryOrig(Sim s, Slot preferredSlot, out PetSurfaceData partToUse, out Slot routingSlot, out object sitContext) { partToUse = null; routingSlot = Slot.None; sitContext = null; return false; }
        }

        static void PetSofaBegin(PetSurfaceComponent surface, Sim s)
        {
            if (s == null || !(s.IsCat || s.IsADogSpecies)) return;
            int[] c = PatchCounters();
            try
            {
                // the same choice as in RouteToForEntry: seats with a routing slot first, else one plan for each radial place
                PetSofaTry t = new PetSofaTry();
                int radial = 0;
                PetSurfaceData slot = null;
                foreach (PetSurfaceData part in surface.PartDataList.Values)
                {
                    if (part.Container != surface.Owner && part.Container.GetDistanceToObjectSquared(surface.Owner) >= 6f || !part.CanUse(s)) continue;
                    if (part.MyJumpStyle == PetSurfaceData.JumpStyle.RoutingSlot) { if (slot == null) slot = part; }
                    else if (part.MyJumpStyle != PetSurfaceData.JumpStyle.Unknown) radial++;
                }
                t.Ring = slot != null && !(s.IsADogSpecies && slot.Container is IBed);
                t.Left = t.Ring ? 5 : slot != null ? 1 : radial;
                sPetSofaTries[s.ObjectId.Value] = t;
                c[kPetSofaSlot + 5]++;
                if (sPetSofaWatch.Pet == s.ObjectId.Value && surface.Owner != null && sPetSofaWatch.Thing == surface.Owner.ObjectId.Value) sPetSofaLast = t;
            }
            catch (ResetException) { throw; }
            catch (Exception) { sPetSofaTries.Remove(s.ObjectId.Value); c[kPetSofaSlot + 2]++; }
        }

        // from RflPlan (RouteFailLog.cs), every plan of a Sim
        static void PetSofaPlan(ScriptCore.Route r, Sim sim, int kind, bool ok, RoutePlanResult res)
        {
            PetSofaTry t;
            if (sPetSofaTries.Count == 0 || !sPetSofaTries.TryGetValue(sim.ObjectId.Value, out t)) return;
            if (t.Left <= 0 || ReferenceEquals(r, t.Failed)) return;
            bool again = ReferenceEquals(r, t.Walk);
            if (again && ok)
            {
                if (res.mDestSlotNameHash != 0) t.SeatWay = true; else t.RingAt = res.mDestination;
                return;
            }
            if (kind != 0 && !again) return;
            if (!again && t.Walks > 0 && (sim.Position - t.RingAt).LengthSqr() > 1f) { t.Left = 0; return; }   // the walk to the ring was broken off
            t.Left--;
            if (ok)
            {
                if (!t.Ring || res.mDestSlotNameHash != 0) { t.SeatWay = true; return; }
                t.Walk = r;
                t.RingAt = res.mDestination;
                if ((sim.Position - t.RingAt).LengthSqr() > 0.25f) t.Walks++;
                return;
            }
            t.Failed = r;
            if (t.Ring) t.Left = 0;
            if (res.mBlockerType == RouteBlockerType.Sim || !ObjFailMemoCore.Fails((int)res.mType)) { t.Unsure = true; return; }
            t.Fails++;
            if (res.mBlockerObjectId == 0) t.Unnamed = true;
            else if (!t.Blockers.Contains(res.mBlockerObjectId))
            {
                if (t.Blockers.Count < kPetSofaBlockers) t.Blockers.Add(res.mBlockerObjectId); else t.Unnamed = true;
            }
        }

        static void PetSofaEnd(PetSurfaceComponent surface, Sim s, bool done, bool ok)
        {
            if (s == null) return;
            PetSofaTry t;
            ulong pet = s.ObjectId.Value;
            if (!sPetSofaTries.TryGetValue(pet, out t)) return;
            sPetSofaTries.Remove(pet);
            t.Failed = t.Walk = null;
            if (!done) return;   // the order was broken off: nothing learned
            int[] c = PatchCounters();
            try
            {
                t.Ended = true; t.Exit = s.ExitReason; t.EndAt = s.Position;
                GameObject thing = surface.Owner;
                if (thing == null) return;
                PetSofaKey key = new PetSofaKey(pet, thing.ObjectId.Value);
                if (ok) { if (sPetSofaNotes.Remove(key)) c[kPetSofaSlot + 4]++; return; }
                if (t.Fails == 0 || t.SeatWay || t.Unsure || s.HasExitReason(ExitReason.CancelExternal | ExitReason.SuspensionRequested) || !surface.CanUsePetSurface(s)) return;
                PetSofaNote n = new PetSofaNote();
                n.Blockers = t.Blockers.ToArray();
                n.BlockersAt = new Vector3[n.Blockers.Length];
                for (int i = 0; i < n.Blockers.Length; i++)
                {
                    GameObject o = GameObject.GetObject(new ObjectGuid(n.Blockers[i]));
                    if (o == null) return;   // gone already: the next try may work
                    n.BlockersAt[i] = o.Position;
                }
                if (n.Blockers.Length == 0) return;   // nothing to watch: nothing remembered
                c[kPetSofaSlot + 6]++;
                if (sPetSofaNotes.Count >= kPetSofaMax) sPetSofaNotes.Clear();
                n.Until = SimClock.CurrentTicks + SimClock.ConvertToTicks(t.Unnamed ? kPetSofaShort : kPetSofaHours, TimeUnit.Hours);
                n.Stamp = RmStamp(thing.LotCurrent, 0);
                n.Epoch = sBbEpoch;
                n.At = thing.Position;
                sPetSofaNotes[key] = n;
                t.Noted = true;
                c[kPetSofaSlot + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPetSofaSlot + 2]++; }
        }

        // Is each thing in the way where it was?
        static bool PetSofaStill(PetSofaNote n)
        {
            for (int i = 0; i < n.Blockers.Length; i++)
            {
                GameObject o = GameObject.GetObject(new ObjectGuid(n.Blockers[i]));
                if (o == null || o.HasBeenDestroyed || (o.Position - n.BlockersAt[i]).LengthSqr() >= 0.01f) return false;
            }
            return true;
        }

        // A live note about this animal and this piece. One that has ended is dropped.
        static bool PetSofaNoted(Sim pet, GameObject thing)
        {
            PetSofaKey key = new PetSofaKey(pet.ObjectId.Value, thing.ObjectId.Value);
            PetSofaNote n;
            if (!sPetSofaNotes.TryGetValue(key, out n)) return false;
            if (SimClock.CurrentTicks < n.Until && n.Epoch == sBbEpoch && n.Stamp == RmStamp(thing.LotCurrent, 0) && (thing.Position - n.At).LengthSqr() < 0.01f
                && PetSofaStill(n)) return true;
            sPetSofaNotes.Remove(key);
            PatchCounters()[kPetSofaSlot + 4]++;
            return false;
        }

        static bool PetSofaSeatUse(InteractionDefinition d)
        {
            for (Type t = d != null ? d.GetType().DeclaringType : null; t != null; t = t.DeclaringType)
                if (t == typeof(JumpOnObject) || t == typeof(StretchOnObject) || typeof(SleepAndNapOnObject).IsAssignableFrom(t)) return true;
            return false;
        }

        // Another surface of the lot this animal may use and has no note about.
        static bool PetSofaElsewhere(Sim pet, GameObject thing)
        {
            long now = SimClock.CurrentTicks;
            if (sPetSofaElseAt == now && sPetSofaElsePet == pet.ObjectId.Value) return sPetSofaElse;
            bool found = false;
            Lot lot = thing.LotCurrent;
            if (lot != null && !lot.IsWorldLot)
                foreach (GameObject o in lot.GetObjects<GameObject>())
                    if (o != thing && o.PetSurfaceComponent != null && !o.InInventory && (o is ISittable || o is IBed) && o.PetSurfaceComponent.CanUsePetSurface(pet) && !PetSofaNoted(pet, o)) { found = true; break; }
            sPetSofaElseAt = now; sPetSofaElsePet = pet.ObjectId.Value; sPetSofaElse = found;
            return found;
        }

        // The search for a place to sit or lie, for the order at the head of the queue.
        static bool PetSofaMayPass(Sim pet, GameObject thing)
        {
            InteractionInstance head = pet.InteractionQueue != null ? pet.InteractionQueue.GetHeadInteraction() : null;
            if (head == null || head.Target == thing || head.PosturePreconditions == null) return false;
            if (!head.Autonomous && !(head is Sim.MotiveFail)) return false;   // an order, or something another order asked for
            foreach (PreconditionSet set in head.PosturePreconditions.Sets) if (set.Commodity == CommodityKind.Standing) return true;
            return PetSofaElsewhere(pet, thing);
        }

        // from OfmRefuse (ObjFailMemo.cs); true = this animal leaves the piece out of this search
        static bool PetSofaRefuse(Autonomy a, InteractionObjectPair iop)
        {
            if (sPetSofaNotes.Count == 0) return false;
            int[] c = PatchCounters();
            try
            {
                if (a == null || iop == null) return false;
                AutonomySearchType search = a.CurrentSearchType;
                if (search != AutonomySearchType.Autonomy && search != AutonomySearchType.PostureTransition) return false;
                Sim pet = a.Actor;
                GameObject thing = iop.Target as GameObject;
                if (pet == null || thing == null || !(pet.IsCat || pet.IsADogSpecies) || !PetSofaNoted(pet, thing)) return false;
                if (!PetSofaSeatUse(iop.InteractionDefinition)) return false;
                if (search == AutonomySearchType.PostureTransition && !PetSofaMayPass(pet, thing)) return false;
                if (!ShortcutOn("petsofa")) { c[kPetSofaSlot]++; return false; }
                c[kPetSofaSlot + 1]++;
                if (sPetSofaWatch.Equals(new PetSofaKey(pet.ObjectId.Value, thing.ObjectId.Value))) sPetSofaWatchNo++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPetSofaSlot + 2]++; return false; }
        }
    }
}
