using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Harness check of Nowhere.cs (docs/12778). make, force, clean run in a task of their own; ask the same step again until the answer is there. Own Sims, cats and furniture only.
    // catjumpsafe: an own cat of the played family jumps on and off an own seat with EA's orders; the landing kept by the seat is left alone, made infinite, or set above the cat (forced).
    // lostrescue: an own cat of the played family and an own cat without a home are set to a place that is no number (forced); then only the clock runs and the fix's own step must find them.
    //   The engine refuses such a place in Objects.SetPosition, so it is written the way an animation writes it, through the whole transform (docs/12778).
    // liftlanding: EA's method on a lift part without a lift (stand-in; the Sim is in the hidden extra place, where the method asks nothing of the lift), at a point of the smallest free
    //   room of the home or, without one there, of another lot, filled with own chairs until EA's own search finds nothing.
    public static partial class Fixes
    {
        delegate string NwrtStep();

        static readonly List<SimDescription> sNwrtMade = new List<SimDescription>();
        static readonly List<GameObject> sNwrtThings = new List<GameObject>();
        static Household sNwrtFamily;
        static string sNwrtSaid = "", sNwrtAsked = "";
        static bool sNwrtBusy;
        // what one step of a check hands to the next, so that nothing of ours lies on the stack of a sleeping task
        static int sNwrtLost, sNwrtFine;
        static readonly int[] sNwrtPlain = new int[3], sNwrtLandings = new int[3];   // per round of jumps: bad jumps down the fix counted (either way), landings put right
        static int sNwrtOrdinary;   // ordinary jumps the fix called bad: every jump up, and the jump down with its landing left alone
        static Vector3 sNwrtDoor;
        static string sNwrtRoom = "";
        static InteractionInstance sNwrtOrder;

        public static object CatJumpSafeCheck(string what) { return NwrtCheck("catjumpsafe", what, kNwrJump, NwrtJumpMake, NwrtJumpForce); }
        public static object LostRescueCheck(string what) { return NwrtCheck("lostrescue", what, kNwrLost, NwrtLostMake, NwrtLostForce); }
        public static object LiftLandingCheck(string what) { return NwrtCheck("liftlanding", what, kNwrLift, NwrtLiftMake, NwrtLiftForce); }

        static object NwrtCheck(string sw, string what, int slot, NwrtStep make, NwrtStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            int[] c = PatchCounters();
            if (what == "result")
            {
                string sum = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(sum);
                return sum;
            }
            if (sNwrtBusy) return head + "running";
            if (sNwrtSaid.Length > 0 && sNwrtAsked == key) return head + sNwrtSaid;
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sNwrtBusy = true;
            Simulator.AddObject(new LoopTask(delegate { NwrtRun(what, key, head, slot, make, force); }));
            return head + "running";
        }

        static void NwrtRun(string what, string key, string head, int slot, NwrtStep make, NwrtStep force)
        {
            string r = "stopped";
            try
            {
                if (what == "force") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                r = what == "clean" ? NwrtClean() : what == "make" ? make() : force();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sNwrtSaid = r; sNwrtAsked = key; sNwrtBusy = false; }
            DiagLine(head + r);
        }

        static float NwrtNow() { return SimClock.ElapsedTime(TimeUnit.Minutes); }
        static Sim NwrtSim(int i) { return i < sNwrtMade.Count ? sNwrtMade[i].CreatedSim : null; }
        static Lot NwrtHome() { return Sim.ActiveActor == null ? null : Sim.ActiveActor.LotHome; }
        static void NwrtWait(float minutes) { for (float t = NwrtNow(); NwrtNow() - t < minutes; ) Simulator.Sleep(0u); }

        static string NwrtClean()
        {
            string bad = "";
            int n = sNwrtMade.Count + sNwrtThings.Count;
            for (int i = sNwrtMade.Count - 1; i >= 0; i--)
                try { bad += NwrtAway(sNwrtMade[i]); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + sNwrtMade[i].FirstName + " " + e.GetType().Name; }
            bad += NwrtThingsAway(0);
            sNwrtMade.Clear(); sNwrtThings.Clear();
            sNwrtFamily = null; sNwrtOrder = null;
            return "cleaned " + n + " test Sims and things" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        static string NwrtAway(SimDescription d)
        {
            Sim s = d.CreatedSim;
            sNwrSeen.Remove(d.SimDescriptionId); sNwrTodo.Remove(d.SimDescriptionId);
            MovedSims().Remove(d.FullName);
            bool lost = s != null && !s.HasBeenDestroyed && NwrLost(s.Position);
            if (lost && NwrtHome() != null) { s.SetPosition(NwrEntry(NwrtHome())); lost = NwrLost(s.Position); }
            if (d.Household != null) d.Household.Remove(d);
            if (s != null && !s.HasBeenDestroyed) s.Destroy();
            return lost ? " " + d.FirstName + " was still at no place" : "";
        }

        // the own things from number `from` on
        static string NwrtThingsAway(int from)
        {
            string bad = "";
            for (int i = sNwrtThings.Count - 1; i >= from; i--)
            {
                try { if (!sNwrtThings[i].HasBeenDestroyed) sNwrtThings[i].Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
                sNwrtThings.RemoveAt(i);
            }
            return bad;
        }

        // "" or what is missing. The earlier Sims are gone afterwards.
        static string NwrtReady(bool pets)
        {
            string old = NwrtClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old;
            if (pets && !GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets";
            if (NwrtHome() == null) return "no played family with a home";
            return "";
        }

        static Sim NwrtPut(SimDescription d, string first, Household family)
        {
            d.FirstName = first;
            d.LastName = "Nwrwhere";
            sNwrtMade.Add(d);
            family.Add(d);
            Sim s = d.Instantiate(NwrEntry(NwrtHome()));
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim NwrtCat(string first, Household family)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            return d == null ? null : NwrtPut(d, first, family);
        }

        static Household NwrtOwnFamily()
        {
            if (sNwrtFamily == null) { sNwrtFamily = Household.Create(); sNwrtFamily.Name = "Nwrwhere"; }
            return sNwrtFamily;
        }

        // ---- catjumpsafe ----

        // A seat like one of the home that cats may jump on, living room chairs first; else a garden chair.
        static GameObject NwrtSeat(Sim cat)
        {
            GameObject like = null;
            int best = 0;
            foreach (GameObject o in NwrtHome().GetObjects<GameObject>())
            {
                if (!(o is ISittable) || o is IBed || o.PetSurfaceComponent == null || !o.PetSurfaceComponent.CanUsePetSurface(cat)) continue;
                string n = o.GetType().Name;
                int rank = n.IndexOf("ChairLiving", StringComparison.Ordinal) >= 0 ? 4 : n.IndexOf("Sofa", StringComparison.Ordinal) >= 0 ? 3 : n.IndexOf("Chair", StringComparison.Ordinal) >= 0 ? 2 : 1;
                if (rank > best) { best = rank; like = o; }
            }
            GameObject seat = like == null ? null : GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as GameObject;
            if (seat == null || seat.PetSurfaceComponent == null)
            {
                if (seat != null) seat.Destroy();
                seat = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            }
            if (seat != null) sNwrtThings.Add(seat);
            return seat;
        }

        // Out of doors on the home lot, 3 to 8 m from the cat, with room around it and a way to it.
        static string NwrtSetSeat(Sim cat, GameObject seat)
        {
            int free = 0;
            for (int i = 0; i < 40; i++)
            {
                double a = i * 0.7;
                float far = 3f + i % 6;
                Vector3 near = cat.Position + new Vector3((float)Math.Cos(a) * far, 0f, (float)Math.Sin(a) * far), at, facing;
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (!GlobalFunctions.FindGoodLocation(seat, new World.FindGoodLocationParams(near), out at, out facing) || !World.IsPositionOutside(at) || LotManager.GetLotAtPoint(at) != NwrtHome()) continue;
                free++;
                Route way = cat.CreateRoute();
                way.PlanToPointRadialRange(at, 1f, 2f);
                if (!way.PlanResult.Succeeded()) continue;
                seat.SetPosition(at);
                seat.SetForward(facing);
                seat.AddToWorld();
                return "";
            }
            return "no place for the seat, " + free + " free";
        }

        static string NwrtJumpMake()
        {
            string no = NwrtReady(true);
            if (no != "") return no + "; ready False";
            Sim cat = NwrtCat("Mitzi", Sim.ActiveActor.Household);
            if (cat == null) return "no cat made; ready False";
            GameObject seat = NwrtSeat(cat);
            if (seat == null || seat.PetSurfaceComponent == null) return "no seat for cats made; ready False";
            no = NwrtSetSeat(cat, seat);
            if (no != "") return no + "; ready False";
            return "an own cat of the played family and an own " + seat.GetType().Name + " out of doors; ready True";
        }

        static bool NwrtQueued(Sim s) { return s.InteractionQueue != null && sNwrtOrder != null && s.InteractionQueue.HasInteraction(sNwrtOrder); }

        static string NwrtJumpForce()
        {
            Sim cat = NwrtSim(0);
            if (cat == null || cat.HasBeenDestroyed || sNwrtThings.Count == 0) return "no cat or seat, make first; verdict: SETUP";
            sNwrtLost = 0; sNwrtFine = 0; sNwrtOrdinary = 0;
            string a = NwrtJumpOnce(cat, 0), b = NwrtJumpOnce(cat, 1), d = NwrtJumpOnce(cat, 2), line = "landing left alone: " + a + "; no place: " + b + "; above the cat: " + d;
            if ((a + b + d).IndexOf("not on the seat", StringComparison.Ordinal) >= 0) return line + "; verdict: SETUP";
            if (a.IndexOf("on the floor", StringComparison.Ordinal) < 0) return line + "; the ordinary jump is not right; verdict: UNCLEAR";
            int[] c = PatchCounters();
            line += "; landings put right " + c[kNwrJump + 3] + ", plain jumps " + c[kNwrJump + 1] + ", ordinary jumps called bad " + sNwrtOrdinary;
            // the four ordinary jumps are the game's own; the fix must not touch them
            if (sNwrtOrdinary > 0) return line + (ShortcutOn("catjumpsafe") ? "; an ordinary jump was played the plain way; verdict: BROKEN" : "; an ordinary jump was called bad; verdict: UNCLEAR");
            if (!ShortcutOn("catjumpsafe")) return line + (sNwrtLost > 0 ? "; verdict: BROKEN" : sNwrtFine == 3 ? "; verdict: NOBUG" : "; verdict: UNCLEAR");
            return line + (sNwrtFine == 3 && NwrtJumpsCounted() ? "; verdict: FIXED" : sNwrtLost > 0 ? "; verdict: BROKEN" : "; verdict: UNCLEAR");
        }

        // One landing put right in the round without a landing, one plain jump in the round with the landing above her, nothing else.
        static bool NwrtJumpsCounted()
        {
            return sNwrtPlain[0] == 0 && sNwrtPlain[1] == 0 && sNwrtPlain[2] == 1 && sNwrtLandings[0] == 0 && sNwrtLandings[1] == 1 && sNwrtLandings[2] == 0 && PatchCounters()[kNwrJump + 2] == 0;
        }

        static int NwrtBadJumps() { return PatchCounters()[kNwrJump] + PatchCounters()[kNwrJump + 1]; }

        static string NwrtJumpOnce(Sim cat, int mode)
        {
            GameObject seat = sNwrtThings[0];
            float t;
            int bad = NwrtBadJumps(), landings = PatchCounters()[kNwrJump + 3];
            for (int n = 0; n < 3 && !(cat.Posture is PetSurfacePosture && cat.Posture.Container == seat); n++)
            {
                sNwrtOrder = JumpOnObject.Singleton.CreateInstance(seat, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                cat.InteractionQueue.Add(sNwrtOrder);
                for (t = NwrtNow(); NwrtQueued(cat) && NwrtNow() - t < 30f; ) Simulator.Sleep(0u);
            }
            PetSurfacePosture sits = cat.Posture as PetSurfacePosture;
            if (sits == null || sits.Container != seat || sits.Part.Target == null) return "not on the seat (pose " + (cat.Posture == null ? "none" : cat.Posture.GetType().Name) + ", at " + NwrAt(cat.Position) + ")";
            NwrtWait(1f);
            sNwrtOrdinary += NwrtBadJumps() - bad;   // the jump up
            bad = NwrtBadJumps();
            Vector3 from = cat.Position, landing = sits.Part.Target.StartPosition;
            if (mode == 1) sits.Part.Target.StartPosition = Vector3.Invalid;
            if (mode == 2) sits.Part.Target.StartPosition = new Vector3(landing.x, from.y + 0.05f, landing.z);
            sits = null;
            sNwrtOrder = JumpOffObject.Singleton.CreateInstance(seat, cat, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            cat.InteractionQueue.Add(sNwrtOrder);
            bool lost = false;
            // looked at all the time: lostrescue would bring her back before the order ends
            for (t = NwrtNow(); NwrtQueued(cat) && NwrtNow() - t < 15f && !lost; ) { Simulator.Sleep(0u); lost = NwrLost(cat.Position); }
            lost = lost || NwrLost(cat.Position);
            sNwrtPlain[mode] = NwrtBadJumps() - bad;
            sNwrtLandings[mode] = PatchCounters()[kNwrJump + 3] - landings;
            if (mode == 0) sNwrtOrdinary += sNwrtPlain[0];
            string r = "sat " + (from.y - landing.y).ToString("0.00") + " m up, ";
            if (lost)
            {
                sNwrtLost++;
                r += "then at " + NwrAt(cat.Position);
            }
            else
            {
                float away = (cat.Position - seat.Position).Length(), off = Math.Abs(cat.Position.y - World.SnapToFloor(cat.Position).y);
                bool ok = !NwrtQueued(cat) && !(cat.Posture is PetSurfacePosture) && away < 3.5f && off < 0.25f;
                if (ok) sNwrtFine++;
                else if (NwrtQueued(cat)) sNwrtLost++;   // the jump never ends: broken as well
                r += ok ? "then on the floor, " + away.ToString("0.0") + " m away" : "then " + away.ToString("0.0") + " m away, " + off.ToString("0.00") + " m off the floor, order still there " + NwrtQueued(cat);
                if (ok) return r;
            }
            cat.SetPosition(NwrEntry(NwrtHome()));
            cat.SetObjectToReset();
            NwrtWait(2f);
            return r;
        }

        // ---- lostrescue ----

        static string NwrtLostMake()
        {
            string no = NwrtReady(true);
            if (no != "") return no + "; ready False";
            Sim a = NwrtCat("Minka", Sim.ActiveActor.Household), b = NwrtCat("Mauzi", NwrtOwnFamily());
            return "a cat of the played family " + (a != null) + ", a cat without a home " + (b != null && b.LotHome == null) + "; ready " + (a != null && b != null);
        }

        static bool NwrtSeen(int i) { NwrSeen n; return sNwrSeen.TryGetValue(sNwrtMade[i].SimDescriptionId, out n) && n.At >= 0f; }
        // no body any more: the game took her out of the town. That proves nothing about the fix, in either arm
        static bool NwrtTaken(int i) { Sim s = NwrtSim(i); return s == null || s.HasBeenDestroyed; }
        static bool NwrtGone(int i) { return !NwrtTaken(i) && NwrLost(NwrtSim(i).Position); }

        static string NwrtLostForce()
        {
            if (NwrtTaken(0) || NwrtTaken(1)) return "no cats, make first; verdict: SETUP";
            float nan = float.NaN, t;
            bool rule = NwrLost(new Vector3(nan, nan, nan)) && NwrLost(Vector3.Invalid) && NwrLost(new Vector3(30000f, 0f, 5f)) && !NwrLost(Vector3.OutOfWorld) && !NwrLost(NwrEntry(NwrtHome()));
            float round = LotManager.Actors.Count / (float)kNwrPerStep + 2f;
            for (t = NwrtNow(); !(NwrtSeen(0) && NwrtSeen(1)) && NwrtNow() - t < round; ) Simulator.Sleep(0u);
            string line = "the rule is right " + rule + ", both seen before by the round " + (NwrtSeen(0) && NwrtSeen(1));
            if (NwrtTaken(0) || NwrtTaken(1)) return line + NwrtTakenSay();
            float waited;
            bool rest = NwrtRest(out waited);
            line += ", at rest " + rest + " after " + waited.ToString("0") + " min";
            if (NwrtTaken(0) || NwrtTaken(1)) return line + NwrtTakenSay();
            if (!rest) return line + ": " + NwrtLostSay(0) + NwrtDoes(0) + ", " + NwrtLostSay(1) + NwrtDoes(1) + "; verdict: SETUP";
            line += NwrtThrow(0) + NwrtThrow(1);
            // two frames: an animation or a walk may write a real place again, and that would not be the fix
            for (int i = 0; i < 2; i++) Simulator.Sleep(0u);
            if (NwrtTaken(0) || NwrtTaken(1)) return line + NwrtTakenSay();
            bool gone = NwrtGone(0) && NwrtGone(1);
            line += ", both at no place two frames later " + gone;
            if (!gone)
            {
                line += ": " + NwrtLostSay(0) + NwrtDoes(0) + ", " + NwrtLostSay(1) + NwrtDoes(1);
                for (int i = 0; i < 2; i++) if (NwrtGone(i)) NwrtBack(i);
                return line + "; verdict: SETUP";
            }
            sNwrtCame[0] = sNwrtCame[1] = null;
            for (t = NwrtNow(); (NwrtGone(0) || NwrtGone(1)) && NwrtNow() - t < round + 8f; ) { NwrtWatch(t); Simulator.Sleep(0u); }
            NwrtWatch(t);
            float took = NwrtNow() - t;
            // the fix gives a real place first and counts a cat when she stands right, one cat after the other
            if (ShortcutOn("lostrescue")) for (t = NwrtNow(); PatchCounters()[kNwrLost + 1] < 2 && NwrtNow() - t < 10f; ) Simulator.Sleep(0u);
            NwrtWait(2f);
            line += "; after " + took.ToString("0") + " min: " + NwrtLostSay(0) + sNwrtCame[0] + ", " + NwrtLostSay(1) + sNwrtCame[1];
            bool a = NwrtGone(0), b = NwrtGone(1);
            if (a) NwrtBack(0);
            if (b) NwrtBack(1);
            if (NwrtTaken(0) || NwrtTaken(1)) return line + NwrtTakenSay();
            if (!ShortcutOn("lostrescue")) return line + (a && b ? "; verdict: BROKEN" : a || b ? "; verdict: UNCLEAR" : "; verdict: NOBUG");
            if (a || b) return line + "; verdict: BROKEN";
            bool home = NwrtSim(0).LotCurrent == NwrtHome() && NwrtSim(1).LotCurrent == NwrtHome(), walk = NwrtCanWalk(0) && NwrtCanWalk(1);
            int done = PatchCounters()[kNwrLost + 1], errors = PatchCounters()[kNwrLost + 2], again = PatchCounters()[kNwrLost + 3];
            return line + "; on the home lot " + home + ", a walk can be planned " + walk + ", fetched " + done + ", errors " + errors + ", tried again " + again
                + (done > 2 ? "; more than the two cats were fetched, the log lines \"lostrescue:\" name them" : "") + (rule && home && walk && done == 2 && errors == 0 && again == 0 ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }

        static readonly string[] sNwrtCame = new string[2];

        // A walk that was planned before the throw can write real places again when it goes on: most likely why both cats were back with the switch off (multi-29e; not proven, docs/12778). The game sends an animal away by itself
        // (Sim.RunIdleLogic, half a sim-minute after she has nothing to do) when she stands in the way, as she does in front of the door where she is made. So: nothing to do for two minutes on end.
        static bool NwrtRest(out float waited)
        {
            float from = NwrtNow(), since = -1f;
            bool rest = false;
            while (!rest && NwrtNow() - from < 30f && !NwrtTaken(0) && !NwrtTaken(1))
            {
                if (!NwrtIdle(0) || !NwrtIdle(1)) since = -1f;
                else if (since < 0f) since = NwrtNow();
                else rest = NwrtNow() - since >= 2f;
                if (!rest) Simulator.Sleep(0u);
            }
            waited = NwrtNow() - from;
            return rest;
        }

        static bool NwrtIdle(int i) { Sim s = NwrtSim(i); return !s.IsRouting && s.InteractionQueue != null && s.InteractionQueue.GetHeadInteraction() == null; }

        // What each cat was doing in the first frame back at a real place: names who brought her.
        static void NwrtWatch(float from)
        {
            for (int i = 0; i < 2; i++)
                if (sNwrtCame[i] == null && !NwrtTaken(i) && !NwrtGone(i)) sNwrtCame[i] = " (first back after " + (NwrtNow() - from).ToString("0.0") + " min at " + NwrAt(NwrtSim(i).Position) + NwrtDoes(i) + ")";
        }

        // To the place of the finding. SetPosition first, to show what the engine does with it; then through the whole transform, which ends in the function that animations write with.
        static string NwrtThrow(int i)
        {
            Sim s = NwrtSim(i);
            string from = NwrAt(s.Position);   // to tell a return to the old spot from a walk that went on
            s.SetPosition(new Vector3(float.NaN, float.NaN, float.NaN));
            bool refused = !NwrLost(s.Position);
            if (refused)
            {
                Matrix44 m = s.Transform;
                m.pos.x = float.NaN; m.pos.y = float.NaN; m.pos.z = float.NaN;
                s.Transform = m;
            }
            return ", " + sNwrtMade[i].FirstName + " (from " + from + "): SetPosition refused " + refused + (s.Parent == null ? "" : " (held by " + s.Parent.GetType().Name + ")") + ", then at " + NwrAt(s.Position);
        }

        static string NwrtDoes(int i)
        {
            Sim s = NwrtSim(i);
            return " (order " + (s.CurrentInteraction == null ? "none" : s.CurrentInteraction.GetType().Name) + ", pose " + (s.Posture == null ? "none" : s.Posture.GetType().Name) + ", walking " + s.IsRouting + ")";
        }

        static string NwrtTakenSay() { return "; the cat was taken away: " + sNwrtMade[0].FirstName + " " + NwrtTaken(0) + ", " + sNwrtMade[1].FirstName + " " + NwrtTaken(1) + "; verdict: SETUP"; }

        static string NwrtLostSay(int i) { Sim s = NwrtSim(i); return sNwrtMade[i].FirstName + (NwrtTaken(i) ? " has no body" : " at " + NwrAt(s.Position)); }

        static void NwrtBack(int i)
        {
            Sim s = NwrtSim(i);
            if (s == null || s.HasBeenDestroyed) return;
            s.SetPosition(NwrEntry(NwrtHome()));
            s.SetObjectToReset();
        }

        static bool NwrtCanWalk(int i)
        {
            Sim s = NwrtSim(i);
            for (int n = 0; n < 3; n++)
            {
                Route r = s.CreateRoute();
                RadialRangeDestination d = new RadialRangeDestination();
                d.mCenterPoint = s.Position; d.mfMinRadius = 2f + n; d.mfMaxRadius = 12f; d.mfPreferredRadius = 5f;
                r.AddDestination(d);
                r.Plan();
                if (r.PlanResult.Succeeded()) return true;
            }
            return false;
        }

        // ---- liftlanding ----

        static string NwrtLiftMake()
        {
            string no = NwrtReady(false);
            if (no != "") return no + "; ready False";
            Sim s = NwrtPut(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Lisa", NwrtOwnFamily());
            return "an own woman at the home of the played family " + (s != null) + "; ready " + (s != null);
        }

        // The smallest inside room with nobody in it and a free spot for her: of the home, else of a community lot, else of any lot. sNwrtRoom says which, or what stood in the way.
        // Ends after a minute of real time: a search that finds nothing is slow, and the step that asks for the answer must get the reason.
        static bool NwrtSmallRoom()
        {
            int start = System.Environment.TickCount;
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (NwrRealLot(l) && l != NwrtHome() && l.IsCommunityLot) lots.Add(l);
            foreach (Lot l in LotManager.AllLots) if (NwrRealLot(l) && l != NwrtHome() && !l.IsCommunityLot) lots.Add(l);
            lots.Insert(0, NwrtHome());
            string home = "";
            int i = 0;
            for (; i < lots.Count && !NwrtLate(start); i++)
            {
                if (NwrtRoomOf(lots[i], start)) { sNwrtRoom += i == 0 ? "" : " (home: " + home + ")"; return true; }
                if (i == 0) { home = sNwrtRoom; DiagLine("liftlanding: no free room in the home: " + home); }
                Simulator.Sleep(0u);
            }
            sNwrtRoom = (NwrtLate(start) ? "within " + kNwrtSearchS + " s, stopped after " + i : "in all") + " of " + lots.Count + " lots; home: " + home;
            return false;
        }

        const int kNwrtSearchS = 60;
        static bool NwrtLate(int start) { return System.Environment.TickCount - start > kNwrtSearchS * 1000; }

        static bool NwrtSomebodyIn(Lot lot, int room)
        {
            foreach (Sim s in lot.GetAllActors()) if (s.RoomId == room) return true;
            return false;
        }

        static bool NwrtRoomOf(Lot lot, int start)
        {
            List<int> rooms = new List<int>(), sizes = new List<int>();
            int hidden = 0, busy = 0, points = 0, done = 0;
            LotDisplayLevelInfo levels = World.LotGetDisplayLevelInfo(lot.LotId);
            for (int level = levels.mMin; level <= levels.mMax; level++)
                foreach (int room in World.GetInsideRoomsAtLevel(lot.LotId, level, eRoomDefinition.PlacementBlocking) ?? new int[0])
                {
                    if (lot.IsRoomHidden(room)) { hidden++; continue; }
                    int size = (int)World.GetInformationAboutRoom(lot.LotId, room).roomData.sizeInTileQuadrants, at = 0;
                    while (at < sizes.Count && sizes[at] <= size) at++;
                    rooms.Insert(at, room); sizes.Insert(at, size);
                }
            string first = "";
            for (; done < rooms.Count && !NwrtLate(start); done++)
            {
                if (done > 0) Simulator.Sleep(0u);
                int i = done, tried = 0;
                if (NwrtSomebodyIn(lot, rooms[i])) { busy++; continue; }
                foreach (GameObject o in lot.GetObjectsInRoom<GameObject>(rooms[i]))
                {
                    if (tried >= 12) break;
                    Vector3 p = World.SnapToFloor(o.Position), at;
                    if (!NwrFinite(p) || World.GetRoomId(p) != rooms[i]) continue;
                    tried++;
                    if (NwrLandingFree(NwrtSim(0), p, out at) && World.GetRoomId(at) == rooms[i])
                    {
                        sNwrtDoor = p;
                        sNwrtRoom = "room " + rooms[i] + " of " + lot.Name + ", " + sizes[i] + " quarter tiles";
                        return true;
                    }
                    if (first == "") first = NwrtWhyNot(rooms[i], p);
                }
                points += tried;
            }
            sNwrtRoom = lot.Name + ": inside rooms on levels " + levels.mMin + " to " + levels.mMax + ": " + (hidden + rooms.Count) + ", hidden " + hidden + ", gone through " + done + ", of these with somebody in them " + busy + ", points tried in the others " + points + first;
            return false;
        }

        // What EA's search says at the same point without the wish to stay in the room.
        static string NwrtWhyNot(int room, Vector3 p)
        {
            Vector3 at, facing;
            World.FindGoodLocationParams any = new World.FindGoodLocationParams(p);
            any.BooleanConstraints |= FindGoodLocationBooleans.Routable;
            bool found = GlobalFunctions.FindGoodLocation(NwrtSim(0), any, out at, out facing);
            return ", first at " + NwrAt(p) + " in room " + room + ", without staying in the room " + (found ? "found in room " + World.GetRoomId(at) + " at " + NwrAt(at) : "nothing found either");
        }

        // One chair on the spot EA's search finds. False: it finds none.
        static bool NwrtFill()
        {
            Vector3 at;
            if (!NwrLandingFree(NwrtSim(0), sNwrtDoor, out at)) return false;
            GameObject chair = GlobalFunctions.CreateObjectOutOfWorld("ChairDiningPatioPlastic") as GameObject;
            if (chair == null) return false;
            sNwrtThings.Add(chair);
            chair.SetPosition(at);
            chair.AddToWorld();
            return true;
        }

        // EA's method for a Sim in the hidden extra place of a lift. Her place afterwards; she is taken back in the same moment.
        static Vector3 NwrtStepOut(out bool said, out bool stayed)
        {
            Sim s = NwrtSim(0);
            Vector3 before = s.Position;
            ElevatorInterior.ElevatorPortalComponent lift = new ElevatorInterior.ElevatorPortalComponent();
            object rider = Activator.CreateInstance(typeof(ElevatorInterior.ElevatorPortalComponent).GetNestedType("ActiveUserEntry", BindingFlags.NonPublic), true);
            rider.GetType().GetField("mSlotAssignment", kInstAll).SetValue(rider, Slot.ContainmentSlot_15);
            ((IDictionary)sNwrRiders.GetValue(lift)).Add(s.SimDescription, rider);
            said = lift.TeleportIfNecessary(s, false, sNwrtDoor);
            Vector3 after = s.Position;
            stayed = !NwrLost(after) && (after - before).Length() < 0.01f;
            s.SetPosition(before);
            return after;
        }

        static string NwrtLiftForce()
        {
            if (NwrtSim(0) == null) return "no Sim, make first; verdict: SETUP";
            if (sNwrRiders == null) return "the list of riders was not found; verdict: SETUP";
            if (!NwrtSmallRoom()) return "no free room " + sNwrtRoom + "; verdict: SETUP";
            bool said, stayed, full;
            Vector3 first = NwrtStepOut(out said, out stayed);
            string line = sNwrtRoom + "; a landing with room: said moved " + said + ", left where she stood " + stayed + ", at a real place " + NwrFinite(first);
            bool usual = said && !stayed && NwrFinite(first) && PatchCounters()[kNwrLift + 1] == 0;
            int chairs = 0;
            while (chairs < 150 && NwrtFill()) { chairs++; Simulator.Sleep(1u); }
            Vector3 at;
            full = !NwrLandingFree(NwrtSim(0), sNwrtDoor, out at);
            line += "; the room filled with " + chairs + " chairs, no free spot " + full;
            Vector3 second = full ? NwrtStepOut(out said, out stayed) : sNwrtDoor;
            string bad = NwrtThingsAway(0);
            if (bad != "") line += ", not cleared:" + bad;
            if (!full) return line + "; verdict: SETUP";
            bool lost = NwrLost(second), door = !lost && (second - sNwrtDoor).Length() < 0.1f;
            line += ": said moved " + said + ", " + (lost ? "at " + NwrAt(second) : stayed ? "left where she stood" : door ? "at the door" : (second - sNwrtDoor).Length().ToString("0.0") + " m from the door");
            if (!usual) return line + "; the usual case is not right; verdict: UNCLEAR";
            // the engine refuses the infinite place EA hands it: she is not on the landing, but EA's method says she is
            if (lost || said && stayed) return line + "; verdict: BROKEN";
            if (!ShortcutOn("liftlanding")) return line + "; verdict: NOBUG";
            return line + (said && door && PatchCounters()[kNwrLift + 1] == 1 ? "; verdict: FIXED" : "; verdict: UNCLEAR");
        }
    }
}
