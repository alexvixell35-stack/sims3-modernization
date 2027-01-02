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
    // the failure and the way into the scoring are the game's own; the cat is put back to her start before each round, her own orders get the priority High, and the
    // search is opened by writing the search type, because EA's own search asks for a random choice among hundreds of things.
    public static partial class Fixes
    {
        const int kPetSofaRounds = 3, kPetSofaRing = 12, kPetSofaSpoiled = 3;
        const float kPetSofaRingFar = 1.2f, kPetSofaLong = 840f;   // the ring's radius in m; game minutes after which no new order is begun
        static readonly FieldInfo sPetSofaSearch = typeof(Autonomy).GetField("mCurrentSearchType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly List<GameObject> sPetSofaThings = new List<GameObject>();   // the seat first, then the ring
        static SimDescription sPetSofaCat;
        static Vector3 sPetSofaStart;
        static bool sPetSofaBusy;
        static string sPetSofaAsked = "", sPetSofaSaid = "", sPetSofaLeft = "";   // Left: how the last order left her queue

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
                finally { sPetSofaWatch = new PetSofaKey(0, 0); sPetSofaLast = null; sPetSofaSaid = said; sPetSofaAsked = key; sPetSofaBusy = false; DiagLine(head + said); }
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
                Vector3 off = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a)), at = seat.Position + off * kPetSofaRingFar;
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
            int refused = sPetSofaWatchNo;
            try
            {
                sPetSofaSearch.SetValue(cat.Autonomy, AutonomySearchType.Autonomy);
                cat.Autonomy.CalculateScoreAndAddToCandidates(new InteractionObjectPair(JumpOnObject.Singleton, seat));
            }
            finally { sPetSofaSearch.SetValue(cat.Autonomy, was); }
            return sPetSofaWatchNo == refused;
        }

        static string PetSofaAt(Vector3 v) { return v.x.ToString("0.0") + "," + v.y.ToString("0.0") + "," + v.z.ToString("0.0"); }

        static float PetSofaFar(Vector3 a, Vector3 b) { float x = a.x - b.x, z = a.z - b.z; return (float)Math.Sqrt(x * x + z * z); }

        // Everything needed to understand a round that went wrong: the place, the cat, her queue and who uses the seat.
        static string PetSofaState(Sim cat, GameObject seat)
        {
            try
            {
                if (cat == null || cat.HasBeenDestroyed || seat == null || seat.HasBeenDestroyed) return "the cat or the chair is gone";
                Lot lot = seat.LotCurrent;
                string queue = "", users = "";
                foreach (InteractionInstance i in cat.InteractionQueue.InteractionList)
                    queue += (queue == "" ? "" : ", ") + i.GetType().Name + " " + i.GetPriority().Level + (i.Target is Sim ? " with " + ((Sim)i.Target).FullName : "");
                foreach (Sim u in seat.ActorsUsingMe) if (u != null) users += (users == "" ? "" : ", ") + u.FullName;
                return "[lot " + (lot != null ? lot.Name + " / " + lot.Address : "none") + ", " + cat.FullName + " at " + PetSofaAt(cat.Position) + ", start " + PetSofaAt(sPetSofaStart)
                    + ", " + (cat.Posture != null ? cat.Posture.GetType().Name + (cat.Posture.Container == seat ? " on the seat" : "") : "no posture") + ", queue " + (queue == "" ? "empty" : queue)
                    + ", exit " + cat.ExitReason + "; seat " + PetSofaAt(seat.Position) + (users == "" ? " free" : " used by " + users) + (seat.IsBlocked ? ", blocked by the game for a minute" : "")
                    + ", may use " + seat.PetSurfaceComponent.CanUsePetSurface(cat) + ", room allowed " + cat.IsAllowedInRoom(seat.RoomId) + "]";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return "[" + e.GetType().Name + " " + e.Message + "]"; }
        }

        static string PetSofaTryText(GameObject seat)
        {
            PetSofaTry t = sPetSofaLast;
            if (t == null) return "no try";
            return "try: walks " + t.Walks + ", failed " + t.Fails + ", seat reachable " + t.SeatWay + ", a Sim in the way or no answer " + t.Unsure + ", named " + t.Blockers.Count
                + (t.Ended ? ", noted " + t.Noted + ", ended " + PetSofaFar(t.EndAt, seat.Position).ToString("0.0") + " m from the seat at " + PetSofaAt(t.EndAt) + ", exit " + t.Exit : ", broken off");
        }

        // Her queue emptied, off any seat, back at the start. False: something holds her.
        static bool PetSofaReady(Sim cat)
        {
            for (int i = 0; i < 2; i++)
            {
                cat.InteractionQueue.CancelAllInteractions();
                for (float t = PetSofaNow(); cat.InteractionQueue.Count > 0 && PetSofaNow() - t < 20f; ) Simulator.Sleep(0u);
                if (cat.InteractionQueue.Count > 0) return false;
                if (!(cat.Posture is PetSurfacePosture)) { cat.SetPosition(sPetSofaStart); return true; }
                GameObject on = cat.Posture.Container as GameObject;
                if (on == null) return false;
                InteractionInstance off = JumpOffObject.Singleton.CreateInstance(on, cat, new InteractionPriority(InteractionPriorityLevel.High), false, true);
                if (!cat.InteractionQueue.Add(off)) return false;
                for (float t = PetSofaNow(); cat.InteractionQueue.HasInteraction(off) && PetSofaNow() - t < 20f; ) Simulator.Sleep(0u);
            }
            return false;
        }

        // A round that is thrown away must not leave its note behind: the next one would not be offered in the on arm.
        static void PetSofaForget() { sPetSofaNotes.Remove(sPetSofaWatch); }

        // One order to jump on, from the start place. "" = it ran to its end and asked for the way to this seat (sPetSofaLast).
        // Her own orders carry the priority High (still marked as her own): a social or a need of the same moment must not push
        // the round aside. With catchIt the order is cancelled on the way; caught tells whether that worked.
        static string PetSofaOrder(Sim cat, GameObject seat, bool player, bool catchIt, out bool caught)
        {
            caught = false;
            sPetSofaLast = null;
            if (!PetSofaReady(cat)) return "she could not be put back to the start " + PetSofaState(cat, seat);
            sPetSofaLast = null;
            InteractionInstance order = JumpOnObject.Singleton.CreateInstance(seat, cat, new InteractionPriority(player ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.High), !player, true);
            if (!cat.InteractionQueue.Add(order)) return "the game refused the order " + PetSofaState(cat, seat);
            for (float t = PetSofaNow(); cat.InteractionQueue.HasInteraction(order) && PetSofaNow() - t < 60f; )
            {
                PetSofaTry now = sPetSofaLast;
                if (catchIt && !caught && now != null && !now.Ended && now.Fails == 0 && (now.Walks > 0 || now.SeatWay) && PetSofaFar(cat.Position, sPetSofaStart) > 0.3f)
                {
                    caught = true;
                    cat.InteractionQueue.CancelInteraction(order.Id, ExitReason.UserCanceled);
                }
                Simulator.Sleep(0u);
            }
            // told at once: the game clears her exit reasons when the next order starts
            string left = (order.Cancelled ? "cancelled, " + order.CancelledReason : "not cancelled") + " " + PetSofaState(cat, seat);
            if (cat.InteractionQueue.HasInteraction(order)) return "the order still ran after an hour, " + left + " " + PetSofaTryText(seat);
            for (float t = PetSofaNow(); PetSofaNow() - t < 2f; ) Simulator.Sleep(0u);
            if (sPetSofaLast == null) return "the order never asked for the way, " + left;
            sPetSofaLeft = left;
            return sPetSofaLast.Ended ? "" : "the order was broken off on the way, " + left + " " + PetSofaTryText(seat);
        }

        // "" = a failure without doubt: she asked for the way to this seat, found none, a thing was named and she stayed outside the ring.
        static string PetSofaNoWay(Sim cat, GameObject seat, bool player)
        {
            bool no;
            string bad = PetSofaOrder(cat, seat, player, false, out no);
            if (bad != "") return bad;
            PetSofaTry t = sPetSofaLast;
            bad = t.SeatWay || cat.Posture is PetSurfacePosture ? "she found a way to the seat"
                : PetSofaFar(t.EndAt, seat.Position) < kPetSofaRingFar ? "the ring has a gap"
                : t.Unsure ? "a Sim was in the way" : !t.Noted ? "no note could be made" : "";
            return bad == "" ? "" : bad + ", " + sPetSofaLeft + " " + PetSofaTryText(seat);
        }

        // An order of her own, cancelled on the way, up to three times until one is caught. True = that one left a note, which it must not.
        static bool PetSofaCancelled(Sim cat, GameObject seat, float end, out bool caught, out string why)
        {
            caught = false;
            why = "";
            for (int i = 0; i < kPetSofaSpoiled && !caught && PetSofaNow() < end; i++)
            {
                string bad = PetSofaOrder(cat, seat, false, true, out caught);
                if (caught && sPetSofaLast != null && sPetSofaLast.Noted) return true;
                if (bad == "" && caught && !(cat.Posture is PetSurfacePosture)) return false;
                caught = false;
                PetSofaForget();
                PetSofaSpoil(ref why, "cancelled walk " + (i + 1) + ": " + (bad != "" ? bad : "not caught on the way, " + sPetSofaLeft + " " + PetSofaTryText(seat)));
            }
            return false;
        }

        static void PetSofaSpoil(ref string why, string bad)
        {
            DiagLine("petsofa: " + bad);
            // the whole text is in the log; the answer stays short enough that the verdict at its end is never cut off
            if (why.Length < 1200) why += (why == "" ? "" : "; ") + bad;
            else if (!why.EndsWith("(more in the log)", StringComparison.Ordinal)) why += "; (more in the log)";
        }

        static string PetSofaForce()
        {
            Sim cat = sPetSofaCat != null ? sPetSofaCat.CreatedSim : null;
            if (cat == null || cat.HasBeenDestroyed || sPetSofaThings.Count <= kPetSofaRing) return "no cat or chairs, make first; verdict: SETUP";
            GameObject seat = sPetSofaThings[0];
            bool on = ShortcutOn("petsofa");
            int[] c = PatchCounters();
            int errors = c[kPetSofaSlot + 2], orders = 0, walks = 0, most = 0, spoiled = 0;
            float end = PetSofaNow() + kPetSofaLong;
            // everything below is judged by this cat at this chair; the counters are for the whole town and only printed
            sPetSofaWatch = new PetSofaKey(cat.ObjectId.Value, seat.ObjectId.Value);
            PetSofaForget();
            bool caught;
            string why, why2;
            bool noted = PetSofaCancelled(cat, seat, end, out caught, out why);
            if (noted) return "cancelled on the way: a note, " + sPetSofaLeft + " " + PetSofaTryText(seat) + "; verdict: WRONG";
            if (!caught) return "no walk was cancelled on the way: " + why + "; verdict: SETUP";
            for (int i = 0; i < kPetSofaRounds; i++)
            {
                if (!PetSofaOffered(cat, seat)) continue;
                // a round that is no failure without doubt shows nothing: said in the answer and done again
                string bad = PetSofaNow() < end ? PetSofaNoWay(cat, seat, false) : "no time left";
                if (bad != "")
                {
                    PetSofaForget();
                    PetSofaSpoil(ref why, "round " + (i + 1) + ": " + bad);
                    if (++spoiled > kPetSofaSpoiled || PetSofaNow() >= end) return "too many spoiled rounds: " + why + "; verdict: SETUP";
                    i--;
                    continue;
                }
                orders++;
                walks += sPetSofaLast.Walks;
                most = Math.Max(most, sPetSofaLast.Walks);
            }
            string line = "own tries " + orders + " of " + kPetSofaRounds + ", no way " + orders + ", walks to the ring " + walks + " (most in one " + most + ")";
            if (orders == 0) return line + ": never offered " + PetSofaState(cat, seat) + " " + why + "; verdict: SETUP";
            // an order of the player is tried in both arms: a refusal by the fix is WRONG, an order that shows nothing is done again
            bool tried = false;
            int kept = sPetSofaWatchNo;
            for (int i = 0; i < kPetSofaSpoiled && !tried && PetSofaNow() < end; i++)
            {
                string bad = PetSofaNoWay(cat, seat, true);
                if (sPetSofaLast == null && sPetSofaWatchNo != kept) return line + ", the fix refused the player's order: " + bad + "; verdict: WRONG";
                tried = bad == "";
                if (!tried) PetSofaSpoil(ref why, "player's order " + (i + 1) + ": " + bad);
            }
            line += ", player's order tried " + tried;
            if (!tried) return line + ": " + why + "; verdict: SETUP";
            // the way is cleared: offered again, and the jump works
            string stays = PetSofaRingAway();
            line += stays;
            if (stays != "") return line + "; verdict: SETUP";
            for (float t = PetSofaNow(); PetSofaNow() - t < 3f; ) Simulator.Sleep(0u);
            bool again = PetSofaOffered(cat, seat), sits = false;
            noted = PetSofaCancelled(cat, seat, end, out caught, out why2);
            for (int i = 0; i < kPetSofaSpoiled && !sits && PetSofaNow() < end; i++)
            {
                bool no;
                string bad = PetSofaOrder(cat, seat, false, false, out no);
                sits = cat.Posture is PetSurfacePosture && cat.Posture.Container == seat;
                if (!sits) PetSofaSpoil(ref why2, "jump " + (i + 1) + ": " + (bad != "" ? bad : "not on the seat, " + sPetSofaLeft + " " + PetSofaTryText(seat)));
            }
            line += ", ring gone: offered " + again + ", cancelled walk noted " + noted + ", on the seat " + sits + ", errors " + (c[kPetSofaSlot + 2] - errors);
            if (why2 != "") why += (why == "" ? "" : "; ") + "ring gone: " + why2;
            if (why != "") line += ", done again (" + why + ")";
            if (!again || noted || most > 1 || c[kPetSofaSlot + 2] != errors) return line + "; verdict: WRONG";
            if (!sits || !caught) return line + (caught ? "" : ", no walk was cancelled on the way") + " " + PetSofaState(cat, seat) + "; verdict: SETUP";
            return line + (orders == kPetSofaRounds ? "; verdict: BROKEN" : on && orders == 1 ? "; verdict: FIXED" : "; verdict: WRONG");
        }
    }
}
