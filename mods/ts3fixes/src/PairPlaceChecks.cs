using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using GF = Sims3.Gameplay.GlobalFunctions;

namespace Ts3Fixes
{
    // Harness check of PairPlace.cs (docs/12793). "make": two horses as members of the played family for the time of the test, side by side in the open. "force": the game's own
    // order Horseplay twice. First as it is (control), then with the place of the pair set where no horse can go before the game plans the walks. Judged by what the horses
    // do: both stand on the place and the play has begun, or the order ended without that. "clean" takes the horses away. Each step runs in a task of its own.
    public static partial class Fixes
    {
        static readonly List<SimDescription> sPrpMade = new List<SimDescription>();
        static string sPrpSaid = "", sPrpAsked = "";
        static bool sPrpBusy;

        static Sim PrpSim(int i) { return i < sPrpMade.Count ? sPrpMade[i].CreatedSim : null; }

        public static object PairPlaceCheck(string what)
        {
            bool on = ShortcutOn("pairplace");
            string head = "pairplace " + what + " (switch " + (on ? "on" : "off") + "): ", key = what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + kPrp + "=" + c[kPrp] + ", done " + (kPrp + 1) + "=" + c[kPrp + 1] + ", errors " + (kPrp + 2) + "=" + c[kPrp + 2] + ", failures " + c[kPrp + 3] + ", at the end of the way " + c[kPrp + 4]
                    + ", near the starter " + c[kPrp + 5] + ", too far to come " + c[kPrp + 6] + ", nothing found " + c[kPrp + 7] + ", left alone " + c[kPrp + 8] + ", waiting " + c[kPrp + 9] + "; last: " + sPrpLast;
            }
            if (sPrpBusy) return head + "running";
            if (sPrpAsked == key) return head + sPrpSaid;  // asked again: the same answer
            if (what != "make" && what != "force" && what != "clean") return head + "make, force, clean or result";
            sPrpBusy = true;
            Simulator.AddObject(new LoopTask(delegate { PrpRun(head, key, what); }));
            return head + "running";
        }

        static void PrpRun(string head, string key, string what)
        {
            string r = "stopped";
            try { r = what == "make" ? PrpMake() : what == "force" ? PrpForce() : PrpClean(); }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally
            {
                sPrpSaid = r;
                sPrpAsked = key;
                sPrpBusy = false;
            }
            DiagLine(head + r);
        }

        static string PrpClean()
        {
            int bad = 0, n = sPrpMade.Count;
            string who = "";
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sPrpMade[i];
                    Sim s = d.CreatedSim;
                    if (s != null && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    ulong id = d.SimDescriptionId;
                    if (d.IsValidDescription) d.Dispose(true, false, false);  // the acquaintances with the family go with it
                    MiniSimDescription.RemoveMSD(id);                         // and the short record Household.Add made
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad++; who += " " + e.GetType().Name + " " + e.Message; }
            sPrpMade.Clear();
            sPrpTried.Clear();
            return "taken away " + n + ", failed " + bad + who;
        }

        static void PrpPause(float minutes)
        {
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 20000 && SimClock.ElapsedTime(TimeUnit.Minutes, t) < minutes; i++) Simulator.Sleep(0u);
        }

        static string PrpMake()
        {
            PrpClean();
            Household family = Household.ActiveHousehold;
            Lot home = family == null ? null : family.LotHome;
            if (home == null) return "the played family has no home; verdict: SETUP";
            for (int i = 0; i < 2; i++)
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse);
                d.FirstName = "Prp" + i;
                d.LastName = "Prptester";
                family.Add(d);
                sPrpMade.Add(d);
                Sim s = d.Instantiate(home.EntryPoint());
                if (s == null) return "horse " + i + " was not made; verdict: SETUP";
                s.Autonomy.IncrementAutonomyDisabled();
            }
            PrpPause(1f);
            string why = PrpMeet(PrpSim(0), PrpSim(1));
            return "two horses " + (why ?? PrpFlat(PrpSim(0).Position, PrpSim(1).Position).ToString("0.0") + " m apart, room to play") + ", ready " + (why == null);
        }

        static SocialJigTwoPerson PrpTestJig() { return GF.CreateObjectOutOfWorld("horsePlay_Jig", ProductVersion.EP5) as SocialJigTwoPerson; }

        // Can the two play from where they stand? null: yes.
        static string PrpApart(Sim a, Sim b)
        {
            float far = PrpFlat(a.Position, b.Position);
            string at = far.ToString("0.0") + " m apart, floors " + a.Level + " and " + b.Level;
            if (far > 4.5f || a.Level != b.Level || a.LotCurrent != b.LotCurrent) return at;  // from 5 m on the game plans a walk to the other horse first
            if (!World.IsPositionOutside(a.Position) || !World.IsPositionOutside(b.Position)) return at + ", not outdoors";
            SocialJigTwoPerson jig = PrpTestJig();
            if (jig == null) return "no play jig, Pets is not installed";
            try
            {
                if (!jig.EnsurePlacement(a, b)) return at + ", no room to play";
                if (!jig.RouteToJigA(a, b.ObjectId, Vector3.Invalid).PlanResult.Succeeded()) return at + ", no way for the first horse";
                return jig.RouteToJigB(b, a.ObjectId).PlanResult.Succeeded() ? null : at + ", no way for the second horse";
            }
            finally { jig.Destroy(); }
        }

        static bool PrpStand(Sim s, Vector3 at, out Vector3 pos)
        {
            Vector3 fwd;
            if (!GF.FindGoodLocation(s, new World.FindGoodLocationParams(at), out pos, out fwd) || PrpFlat(pos, at) > 4f) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return true;
        }

        // Brings the two together in the open, home yard first, then fields and community lots around it. null: they can play.
        static string PrpMeet(Sim a, Sim b)
        {
            string why = PrpApart(a, b);
            if (why == null) return null;
            Lot home = Household.ActiveHousehold.LotHome;
            int[] rings = new int[] { 30, 24, 18, 12, 45, 60, 80, 110 };
            int tried = 0;
            for (int n = 0; n < rings.Length * 16 && tried < 12; n++)
            {
                double turn = (n % 16) * Math.PI / 8.0;
                float x = home.Position.x + rings[n / 16] * (float)Math.Cos(turn), z = home.Position.z + rings[n / 16] * (float)Math.Sin(turn);
                Vector3 at = new Vector3(x, World.GetLevelHeight(x, z, 0), z), pa, pb;
                Lot lot = LotManager.GetLotAtPoint(at);
                if (lot == null || (lot != home && !lot.IsWorldLot && !lot.IsCommunityLot) || !World.IsPositionOutside(at)) continue;
                a.InteractionQueue.CancelAllInteractions();
                b.InteractionQueue.CancelAllInteractions();
                if (!PrpStand(a, at, out pa) || !PrpStand(b, new Vector3(pa.x + 3f, pa.y, pa.z), out pb)) continue;
                tried++;
                PrpPause(1f);  // a horse the game moves away right after is seen here
                why = PrpApart(a, b);
                if (why == null) return null;
            }
            return "no place to play, " + tried + " tried, last: " + why;
        }

        // A place for the pair no horse can get to: in the air, under the ground, or the far corner of the map. Tried with a jig of its own.
        static bool PrpShut(Sim a, Sim b, out Vector3 shut)
        {
            shut = Vector3.Invalid;
            SocialJigTwoPerson jig = PrpTestJig();
            if (jig == null) return false;
            try
            {
                jig.RegisterParticipants(a, b);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 h = a.Position;
                    shut = i == 0 ? new Vector3(h.x + 7f, h.y + 4f, h.z) : i == 1 ? new Vector3(h.x + 7f, h.y - 8f, h.z) : new Vector3(3f, World.GetTerrainHeight(3f, 3f), 3f);
                    jig.SetPosition(shut);
                    jig.SetForward(a.ForwardVector);
                    jig.AddToWorld();
                    Simulator.Sleep(0u);
                    if (!jig.RouteToJigA(a, b.ObjectId, Vector3.Invalid).PlanResult.Succeeded()) return true;
                }
                return false;
            }
            finally { jig.Destroy(); }
        }

        // One order to play, with the place set to "shut" when that is a place. True when both stood on the place of the pair and the play (or the no) had begun.
        static bool PrpPlay(Sim a, Sim b, Vector3 shut, out string said)
        {
            bool set = false, met = false, ended = false;
            Relationship.Get(a, b, true).LTR.SetLiking(80f);
            a.InteractionQueue.CancelAllInteractions();
            b.InteractionQueue.CancelAllInteractions();
            PrpPause(1f);
            SocialInteraction order = (SocialInteraction)Sim.Horseplay.Singleton.CreateInstance(b, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (!a.InteractionQueue.AddNext(order)) { said = "order refused by its test"; return false; }
            DateAndTime t = SimClock.CurrentTime();
            for (int i = 0; i < 100000 && !met && SimClock.ElapsedTime(TimeUnit.Minutes, t) < 60f; i++)
            {
                SocialJigTwoPerson jig = order.SocialJig as SocialJigTwoPerson;
                if (jig != null && !jig.HasBeenDestroyed)
                {
                    if (!set && shut != Vector3.Invalid && !jig.InWorld)
                    {
                        jig.RegisterParticipants(a, b);  // as PlaceJig does: the search for room lets the place overlap these two
                        jig.SetPosition(shut);
                        jig.SetForward(a.ForwardVector);
                        jig.SetOpacity(0f, 0f);
                        jig.AddToWorld();
                        set = true;
                    }
                    met = jig.InWorld && order.mCurrentStateMachine != null && PrpFlat(a.Position, PrpSlot(jig, a, true)) < 1f && PrpFlat(b.Position, PrpSlot(jig, b, false)) < 1f;
                }
                if (!a.InteractionQueue.HasInteraction(order)) { ended = true; break; }
                if (!met) Simulator.Sleep(0u);
            }
            said = "place set " + set + ", both met and began " + met + ", ended without " + ended;
            a.InteractionQueue.CancelAllInteractions();
            b.InteractionQueue.CancelAllInteractions();
            PrpPause(3f);
            return met;
        }

        static string PrpForce()
        {
            Sim a = PrpSim(0), b = PrpSim(1);
            if (a == null || b == null || a.InteractionQueue == null || b.InteractionQueue == null) return "the horses are not there, \"make\" comes first; verdict: SETUP";
            bool on = ShortcutOn("pairplace");
            int[] c = PatchCounters();
            string why = PrpMeet(a, b), free, said = "";
            if (why != null) return why + "; verdict: SETUP";
            for (int i = 0; i < 10; i++) c[kPrp + i] = 0;
            sPrpTried.Clear();
            bool control = PrpPlay(a, b, Vector3.Invalid, out free);
            string head = "control, place as the game sets it: " + free + ", failures " + c[kPrp + 3];
            if (!control) return head + "; verdict: SETUP";
            if (c[kPrp + 3] != 0) return head + "; verdict: WRONG";
            bool met = false;
            int turn = 0;
            while (turn < 3 && c[kPrp + 3] == 0)  // again only when the game did not plan to the shut place at all
            {
                turn++;
                Vector3 shut;
                why = PrpMeet(a, b);
                if (why != null) return head + "; " + why + "; verdict: SETUP";
                if (!PrpShut(a, b, out shut)) return head + "; every test place could be reached; verdict: SETUP";
                sPrpTried.Clear();
                met = PrpPlay(a, b, shut, out said);
            }
            string line = head + "; place without a way: " + said + ", orders " + turn + ", failures " + c[kPrp + 3] + ", another place " + c[kPrp + 1] + ", errors " + c[kPrp + 2];
            string verdict = c[kPrp + 3] == 0 ? "NOBUG" : !met && !on && c[kPrp] > 0 ? "BROKEN" : met && on && c[kPrp + 1] > 0 && c[kPrp + 2] == 0 ? "FIXED" : "WRONG";
            return line + "; verdict: " + verdict;
        }
    }
}
