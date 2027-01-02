using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Forced check of petsofa (docs/12805). An own cat and an own garden chair out of doors, closed in by a ring of chairs. The walk,
    // the failure and the way into the scoring are the game's own; the cat is put back to her start before each round, and the
    // search is opened by writing the search type, because EA's own search asks for a random choice among hundreds of things.
    public static partial class Fixes
    {
        const int kPetSofaRounds = 3, kPetSofaRing = 12;
        static readonly FieldInfo sPetSofaSearch = typeof(Autonomy).GetField("mCurrentSearchType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly List<GameObject> sPetSofaThings = new List<GameObject>();   // the seat first, then the ring
        static SimDescription sPetSofaCat;
        static Vector3 sPetSofaStart;
        static bool sPetSofaBusy;
        static string sPetSofaAsked = "", sPetSofaSaid = "";

        public static object PetSofaCheck(string what)
        {
            bool on = ShortcutOn("petsofa");
            string head = "petsofa " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (sPetSofaBusy) return head + "running";
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sPetSofaSaid.Length > 0 && sPetSofaAsked == key) return head + sPetSofaSaid;
            sPetSofaBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                string said = "broken off; ready False; verdict: SETUP";
                try { said = what == "make" ? PetSofaMake() : what == "force" ? PetSofaForce() : PetSofaClean(); }
                catch (ResetException) { throw; }
                catch (Exception e) { said = e.GetType().Name + " " + e.Message + "; ready False; verdict: SETUP"; }
                finally { sPetSofaSaid = said; sPetSofaAsked = key; sPetSofaBusy = false; DiagLine(head + said); }
            }));
            return head + "running";
        }

        static float PetSofaNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }

        static string PetSofaRingAway()
        {
            int bad = 0;
            for (int i = sPetSofaThings.Count - 1; i >= 1; i--)
            {
                try { sPetSofaThings[i].Destroy(); } catch (ResetException) { throw; } catch (Exception) { bad++; }
                sPetSofaThings.RemoveAt(i);
            }
            return bad == 0 ? "" : ", " + bad + " chairs not taken away";
        }

        static string PetSofaClean()
        {
            string bad = PetSofaRingAway();
            if (sPetSofaCat != null)
            {
                Sim s = sPetSofaCat.CreatedSim;
                if (sPetSofaCat.Household != null) sPetSofaCat.Household.Remove(sPetSofaCat);
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
                sPetSofaCat = null;
            }
            if (sPetSofaThings.Count > 0) { sPetSofaThings[0].Destroy(); sPetSofaThings.Clear(); }
            return "cleaned" + (bad == "" ? ", failed 0" : bad);
        }

        static GameObject PetSofaChair()
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (o != null) sPetSofaThings.Add(o);
            return o;
        }

        static string PetSofaMake()
        {
            PetSofaClean();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; ready False";
            Lot home = Sim.ActiveActor != null ? Sim.ActiveActor.LotHome : null;
            if (home == null) return "no played family with a home; ready False";
            sPetSofaCat = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (sPetSofaCat == null) return "no cat made; ready False";
            sPetSofaCat.FirstName = "Mitzi"; sPetSofaCat.LastName = "Petsofa";
            Sim.ActiveActor.Household.Add(sPetSofaCat);
            sPetSofaStart = home.EntryPoint();
            Sim cat = sPetSofaCat.Instantiate(sPetSofaStart);
            if (cat == null) return "the cat has no body; ready False";
            cat.Autonomy.IncrementAutonomyDisabled();
            GameObject seat = PetSofaChair();
            if (seat == null || seat.PetSurfaceComponent == null || !seat.PetSurfaceComponent.CanUsePetSurface(cat)) return "no chair a cat may use; ready False";
            string no = PetSofaPlace(cat, seat, home);
            if (no != "") return no + "; ready False";
            for (int i = 0; i < kPetSofaRing; i++)
            {
                GameObject o = PetSofaChair();
                if (o == null) return "no chair for the ring; ready False";
                double a = i * 2 * Math.PI / kPetSofaRing;
                Vector3 off = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)), at = seat.Position + off * 1.2f;
                at.y = World.GetTerrainHeight(at.x, at.z);
                o.SetPosition(at);
                o.SetForward(off);
                o.AddToWorld();
            }
            return "a cat and a chair closed in by " + kPetSofaRing + " chairs; ready True";
        }

        // Out of doors on the home lot, 5 to 12 m from the cat (further than EA's ring of 3 m), with a way to it.
        static string PetSofaPlace(Sim cat, GameObject seat, Lot home)
        {
            int free = 0;
            for (int i = 0; i < 60; i++)
            {
                double a = i * 0.7;
                float far = 5f + i % 8;
                Vector3 near = sPetSofaStart + new Vector3((float)Math.Cos(a) * far, 0f, (float)Math.Sin(a) * far), at, facing;
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (!GlobalFunctions.FindGoodLocation(seat, new World.FindGoodLocationParams(near), out at, out facing) || !World.IsPositionOutside(at) || LotManager.GetLotAtPoint(at) != home) continue;
                if ((at - sPetSofaStart).Length() < 4.5f) continue;
                free++;
                Route way = cat.CreateRoute();
                way.PlanToPointRadialRange(at, 2f, 3f);
                if (!way.PlanResult.Succeeded()) continue;
                seat.SetPosition(at);
                seat.SetForward(facing);
                seat.AddToWorld();
                return "";
            }
            return "no place for the chair, " + free + " free";
        }

        // Does free will still get the seat offered? Goes through the game's own method with our hook in it.
        static bool PetSofaOffered(Sim cat, GameObject seat)
        {
            object was = sPetSofaSearch.GetValue(cat.Autonomy);
            int refused = PatchCounters()[kPetSofaSlot + 1];
            try
            {
                sPetSofaSearch.SetValue(cat.Autonomy, AutonomySearchType.Autonomy);
                cat.Autonomy.CalculateScoreAndAddToCandidates(new InteractionObjectPair(JumpOnObject.Singleton, seat));
            }
            finally { sPetSofaSearch.SetValue(cat.Autonomy, was); }
            return PatchCounters()[kPetSofaSlot + 1] == refused;
        }

        // One order to jump on, from the start place. False: it did not end in time or never asked for the way.
        static bool PetSofaOrder(Sim cat, GameObject seat, bool player)
        {
            if (!(cat.Posture is PetSurfacePosture)) cat.SetPosition(sPetSofaStart);
            int tries = PatchCounters()[kPetSofaSlot + 5];
            sPetSofaLast = null;
            InteractionInstance order = JumpOnObject.Singleton.CreateInstance(seat, cat, new InteractionPriority(player ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.Autonomous), !player, true);
            cat.InteractionQueue.Add(order);
            for (float t = PetSofaNow(); cat.InteractionQueue.HasInteraction(order) && PetSofaNow() - t < 60f; ) Simulator.Sleep(0u);
            bool ended = !cat.InteractionQueue.HasInteraction(order);
            for (float t = PetSofaNow(); PetSofaNow() - t < 2f; ) Simulator.Sleep(0u);
            return ended && sPetSofaLast != null && PatchCounters()[kPetSofaSlot + 5] > tries;
        }

        // An order of her own, cancelled on the way: what is learned? "" = nothing, as it should be.
        static string PetSofaCancelled(Sim cat, GameObject seat, out bool caught)
        {
            caught = false;
            if (!(cat.Posture is PetSurfacePosture)) cat.SetPosition(sPetSofaStart);
            int notes = PatchCounters()[kPetSofaSlot + 3];
            sPetSofaLast = null;
            InteractionInstance order = JumpOnObject.Singleton.CreateInstance(seat, cat, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            cat.InteractionQueue.Add(order);
            for (float t = PetSofaNow(); cat.InteractionQueue.HasInteraction(order) && PetSofaNow() - t < 60f; )
            {
                PetSofaTry now;
                if (!caught && sPetSofaTries.TryGetValue(cat.ObjectId.Value, out now) && now.Fails == 0 && (now.Walks > 0 || now.SeatWay) && (cat.Position - sPetSofaStart).LengthSqr() > 0.1f)
                {
                    caught = true;
                    cat.InteractionQueue.CancelInteraction(order.Id, ExitReason.UserCanceled);
                }
                Simulator.Sleep(0u);
            }
            if (cat.InteractionQueue.HasInteraction(order) || sPetSofaLast == null || cat.Posture is PetSurfacePosture) caught = false;
            for (float t = PetSofaNow(); PetSofaNow() - t < 2f; ) Simulator.Sleep(0u);
            return PatchCounters()[kPetSofaSlot + 3] == notes ? "" : "a note";
        }

        static string PetSofaForce()
        {
            Sim cat = sPetSofaCat != null ? sPetSofaCat.CreatedSim : null;
            if (cat == null || cat.HasBeenDestroyed || sPetSofaThings.Count <= kPetSofaRing) return "no cat or chairs, make first; verdict: SETUP";
            GameObject seat = sPetSofaThings[0];
            bool on = ShortcutOn("petsofa");
            int[] c = PatchCounters();
            int errors = c[kPetSofaSlot + 2], orders = 0, failed = 0, walks = 0, most = 0;
            bool caught, caughtOpen;
            string learned = PetSofaCancelled(cat, seat, out caught);
            if (!caught) return "the first walk was not cancelled on the way; verdict: SETUP";
            if (learned != "") return "cancelled on the way: " + learned + "; verdict: WRONG";
            for (int i = 0; i < kPetSofaRounds; i++)
            {
                if (!PetSofaOffered(cat, seat)) continue;
                int f = c[kPetSofaSlot + 6];
                if (!PetSofaOrder(cat, seat, false)) return "round " + (i + 1) + ": the order did not run to its end; verdict: SETUP";
                orders++;
                if (c[kPetSofaSlot + 6] > f) failed++;
                walks += sPetSofaLast.Walks;
                most = Math.Max(most, sPetSofaLast.Walks);
            }
            string line = "own tries " + orders + " of " + kPetSofaRounds + ", no way " + failed + ", walks to the ring " + walks + " (most in one " + most + ")";
            if (orders == 0 || failed < orders) return line + ": the ring does not close the seat off, or nothing was named in the way; verdict: SETUP";
            // an order of the player is tried in both arms
            int before = c[kPetSofaSlot + 6];
            bool tried = PetSofaOrder(cat, seat, true) && c[kPetSofaSlot + 6] > before;
            line += ", player's order tried " + tried;
            // the way is cleared: offered again, and the jump works
            line += PetSofaRingAway();
            for (float t = PetSofaNow(); PetSofaNow() - t < 3f; ) Simulator.Sleep(0u);
            bool again = PetSofaOffered(cat, seat);
            learned = PetSofaCancelled(cat, seat, out caughtOpen);
            PetSofaOrder(cat, seat, false);
            bool sits = cat.Posture is PetSurfacePosture && cat.Posture.Container == seat;
            line += ", ring gone: offered " + again + ", cancelled walks noted " + (learned != "") + ", on the seat " + sits + ", errors " + (c[kPetSofaSlot + 2] - errors);
            if (!sits || !caughtOpen) return line + (caughtOpen ? "" : ", the walk was not cancelled on the way") + "; verdict: SETUP";
            if (!tried || !again || learned != "" || most > 1 || c[kPetSofaSlot + 2] != errors) return line + "; verdict: WRONG";
            return line + (orders == kPetSofaRounds ? "; verdict: BROKEN" : on && orders == 1 ? "; verdict: FIXED" : "; verdict: WRONG");
        }
    }
}
