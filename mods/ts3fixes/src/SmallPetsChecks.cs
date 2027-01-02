using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of SmallPets.cs (docs/12780). It makes its own Sims and things, gives the game's own orders and takes everything away. SIMULATED: the pick-up (the game's own carrying
    // postures are set at once, without the walk to the pet and its consent) and the bladder (set to -60). Every step but "result" runs in its own task; the harness asks again.
    public static partial class Fixes
    {
        delegate string YptStep(string what, Sim me);

        static readonly List<SimDescription> sYptMade = new List<SimDescription>();
        static readonly List<GameObject> sYptThings = new List<GameObject>();
        static readonly List<LotLocation> sYptPuddles = new List<LotLocation>();  // on the test lot before the test
        static ulong sYptLot;
        static bool sYptBusy;
        static string sYptAnswer = "", sYptAsked = "";

        static object YptCheck(string sw, string what, int slot, YptStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sYptBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                head += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(head);
                return head;
            }
            if (sYptAnswer.Length > 0 && sYptAsked == key) return head + sYptAnswer;
            sYptBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { YptRun(head, key, what, slot, step); }
                finally { sYptBusy = false; }
            }));
            return head + "running";
        }

        static void YptRun(string head, string key, string what, int slot, YptStep step)
        {
            string said;
            try
            {
                if (what == "make" || what == "clean") { YptLetGo(); Simulator.Sleep(5u); said = YptAway(); }
                else said = "";
                if (what == "force") for (int i = 0; i < 10; i++) PatchCounters()[slot + i] = 0;
                if (what != "clean")
                    said = !GameUtils.IsInstalled(ProductVersion.EP5) ? "Pets is not installed; verdict: SETUP"
                        : Sim.ActiveActor == null || Sim.ActiveActor.Household == null || Sim.ActiveActor.SimDescription.LotHome == null ? "no played family with a home; verdict: SETUP"
                        : step(what, Sim.ActiveActor);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sYptAnswer = said;
            sYptAsked = key;
            DiagLine(head + said);
        }

        static void YptLetGo()
        {
            for (int i = 0; i < sYptMade.Count; i++)
                try
                {
                    Sim s = YptSim(i);
                    if (s == null) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    CarryingPetPosture c = s.Posture as CarryingPetPosture;
                    if (c != null) YptDrop(s, c.CarriedPet);
                    s.SetObjectToReset();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("smallpets: letting go of test Sim " + i + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        static string YptAway()
        {
            string bad = "";
            YptPuddles(true);
            int n = sYptMade.Count;
            for (int i = 0; i < n; i++)
                try
                {
                    SimDescription d = sYptMade[i];
                    Sim s = d.CreatedSim;
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.UnParent(); s.Destroy(); }
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " Sim " + i + " " + e.GetType().Name; }
            sYptMade.Clear();
            bad += YptThingsAway();
            sYptPuddles.Clear();
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static string YptThingsAway()
        {
            string bad = "";
            for (int i = 0; i < sYptThings.Count; i++)
                try { if (!sYptThings[i].HasBeenDestroyed) sYptThings[i].Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + sYptThings[i].GetType().Name + " " + e.GetType().Name; }
            sYptThings.Clear();
            return bad;
        }

        static Sim YptSim(int i) { Sim s = i < sYptMade.Count ? sYptMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static bool YptBorn(SimDescription d, Sim me)
        {
            if (d == null) return false;
            d.FirstName = "Small" + sYptMade.Count;
            d.LastName = "Yptpet";
            sYptMade.Add(d);
            me.Household.Add(d);  // orders on the family's lot are for the family
            Sim s = d.Instantiate(me.SimDescription.LotHome.EntryPoint());
            if (s == null) return false;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // a trait has its own likings
            s.Motives.MaxEverything();
            return true;
        }

        static bool YptPet(CASAgeGenderFlags kind, CASAgeGenderFlags age, Sim me) { return YptBorn(GeneticsPet.MakeRandomPet(age, CASAgeGenderFlags.Female, kind), me); }

        static bool YptThing(string name, ProductVersion v, Vector3 at, Vector3 fwd)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name, v) as GameObject;
            if (o == null) return false;
            sYptThings.Add(o);
            if (o is FailureObject) return false;
            o.SetPosition(at);
            o.SetForward(fwd);
            o.AddToWorld();
            return true;
        }

        // Gives the order and waits until it is over, 90 seconds at most.
        static bool YptOrder(Sim s, InteractionInstance i)
        {
            s.ClearExitReasons();
            if (!s.InteractionQueue.Add(i)) return false;
            int t = System.Environment.TickCount;
            while (!s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i) && unchecked(System.Environment.TickCount - t) < 90000) Simulator.Sleep(5u);
            return !s.HasBeenDestroyed && !s.InteractionQueue.HasInteraction(i);
        }

        static InteractionPriority YptAsked(InteractionPriorityLevel l) { return new InteractionPriority(l); }

        // ---- petputdown --------------------------------------------------------------------------------------------------

        // As Sim.PickUpPet.Run ends: the pet in the arms, both in the game's postures.
        static bool YptHold(Sim a, Sim pet)
        {
            a.InteractionQueue.CancelAllInteractions();
            pet.InteractionQueue.CancelAllInteractions();
            SocialJig jig = SocialJigTwoPerson.CreateJigForTwoPersonSocial(a, pet);
            jig.RegisterParticipants(a, pet);
            jig.SetPosition(a.Position);
            jig.SetForward(a.ForwardVector);
            StateMachineClient smc = StateMachineClient.Acquire(a, "PickUpPet");
            smc.SetActor("x", a);
            smc.SetActor("y", pet);
            smc.EnterState("x", "Enter");
            smc.EnterState("y", "Enter");
            smc.SetActor("socialJig", jig);
            smc.RequestState(false, "y", "PickUp");
            smc.RequestState(true, "x", "PickUp");
            smc.RemoveActor("socialJig");
            smc.RequestState(false, "x", "Carry");
            smc.RequestState(true, "y", "Carry");
            Slots.AttachToSlot(pet.ObjectId, a.ObjectId, (uint)Sim.ContainmentSlots.RightCarry, true, false);
            a.Posture = new CarryingPetPosture(a, pet, smc);
            pet.Posture = new BeingCarriedPetPosture(a, pet, smc);
            pet.SimRoutingComponent.DisableDynamicFootprint();
            jig.Destroy();
            return YptCarries(a, pet);
        }

        static void YptDrop(Sim a, Sim pet)
        {
            pet.InteractionQueue.CancelAllInteractions();
            pet.UnParent(a.Position, a.ForwardVector);
            YptStandUp(a);
            YptStandUp(pet);
        }

        static Sim.PutDownPet YptPutDown(Sim a, Sim pet) { return YptPutDown(a, pet, InteractionPriorityLevel.UserDirected, Vector3.Invalid); }

        static Sim.PutDownPet YptPutDown(Sim a, Sim pet, InteractionPriorityLevel l, Vector3 to)
        {
            Sim.PutDownPet p = (Sim.PutDownPet)Sim.PutDownPet.Singleton.CreateInstance(pet, a, YptAsked(l), false, true);
            p.Destination = to;
            return p;
        }

        static void YptJigAway(Sim.PutDownPet p)
        {
            SocialJig j = p.SocialJig;
            p.SocialJig = null;
            if (j != null && !j.HasBeenDestroyed) j.Destroy();
        }

        // What EA is going to find: 2 room where the carrier stands or where the order says (no search), 1 a place with a way, 0 none. Sleeps, so that its jig is gone when an order follows.
        static int YptGamesPlace(Sim a, Sim pet, Vector3 to)
        {
            Sim.PutDownPet p = YptPutDown(a, pet);
            int n;
            YptJig(p);
            try
            {
                YptJigAt(p, to, a.ForwardVector);
                n = World.TestObjectPlacement(p.SocialJig.ObjectId, TestObjectPlacementBooleans.Routable, to) ? 2 : YptSucceeds(YptWay(p, 1)) ? 1 : 0;
            }
            finally { YptJigAway(p); }
            Simulator.Sleep(10u);
            return n;
        }

        // Waits until the pet has given up the other half of an order that is over.
        static void YptCalm(Sim pet)
        {
            pet.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 200 && pet.InteractionQueue.Count > 0; i++) Simulator.Sleep(5u);
        }

        // The carrier on open ground of the home lot, where the two have room.
        static bool YptOpenGround(Sim a, Sim pet, Lot home)
        {
            Sim.PutDownPet p = YptPutDown(a, pet);
            YptJig(p);
            try
            {
                for (int i = 0; i < 5; i++)
                {
                    Vector3 at = i == 0 ? home.EntryPoint() : (home.Corners[i - 1] + home.GetCenterPosition()) * 0.5f, fwd = Vector3.UnitZ;
                    if (!GlobalFunctions.FindGoodLocationNearby(p.SocialJig, ref at, ref fwd) || LotManager.GetLotAtPoint(at) != home || !World.IsPositionOutside(at)) continue;
                    a.SetPosition(at);
                    a.SetForward(fwd);
                    YptJigAway(p);
                    Simulator.Sleep(5u);
                    if (YptGamesPlace(a, pet, a.Position) == 2) return true;
                    YptJig(p);
                }
                return false;
            }
            finally { YptJigAway(p); }
        }

        // Twelve garden chairs, drawn closer until the game finds no place with a way.
        static string YptRing(Sim a, Sim pet)
        {
            float[] wide = { 1.3f, 1.1f, 0.95f, 0.8f };
            int last = -1;
            for (int k = 0; k < wide.Length; k++)
            {
                string bad = YptThingsAway();
                if (bad.Length > 0) return "chairs not taken away:" + bad;
                Simulator.Sleep(10u);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 o = YptTurn(Vector3.UnitZ, i * Math.PI / 6.0), at = a.Position + wide[k] * o;
                    if (!YptThing("ChairDiningPatioPlastic", ProductVersion.BaseGame, World.SnapToFloor(at), o)) return "no garden chair could be made";
                }
                Simulator.Sleep(60u);  // the ground is taken a moment later
                last = YptGamesPlace(a, pet, a.Position);
                DiagLine("petputdown: 12 chairs at " + wide[k] + " m, the game's place: " + (last == 2 ? "here" : last == 1 ? "with a way" : "none with a way"));
                if (last == 0) return null;
            }
            return "no ring shuts the carrier in, the game still has a place (" + last + ")";
        }

        // One pet: open ground first (the control), then shut in. Ends with "down", "held" or a word about what is missing.
        static string YptShutIn(Sim a, Sim pet, Lot home, out bool open)
        {
            open = false;
            string bad = YptThingsAway();
            if (bad.Length > 0) return "things not taken away:" + bad;
            Simulator.Sleep(10u);
            if (!YptOpenGround(a, pet, home)) return "no open ground";
            int[] c = PatchCounters();
            int before = c[kYptDown] + c[kYptDown + 1];
            if (!YptHold(a, pet)) return "the pet is not in the arms";
            Vector3 was = a.Position;
            if (!YptOrder(a, YptPutDown(a, pet))) return "the first order is not taken or not over";
            DiagLine("petputdown: open ground, carrier moved " + (a.Position - was).Length().ToString("0.00") + " m");
            open = !YptCarries(a, pet) && YptNear(was, a.Position, 0.15f) && YptNear(pet.Position, a.Position, 2.5f) && c[kYptDown] + c[kYptDown + 1] == before;
            if (YptCarries(a, pet)) return "not put down on open ground";
            Simulator.Sleep(30u);
            if (!YptHold(a, pet)) return "the pet is not in the arms again";
            string no = YptRing(a, pet);
            if (no != null) { YptDrop(a, pet); return no; }
            was = a.Position;
            bool over = YptOrder(a, YptPutDown(a, pet)), held = YptCarries(a, pet);
            DiagLine("petputdown: shut in, order over " + over + ", still carried " + held + ", carrier moved " + (a.Position - was).Length().ToString("0.00") + " m, pet " + (pet.Position - a.Position).Length().ToString("0.00") + " m away");
            if (held) { YptDrop(a, pet); return over ? "held" : "the second order is not over"; }
            return YptNear(was, a.Position, 0.6f) && YptNear(pet.Position, a.Position, 2f) && pet.Posture == pet.Standing ? "down" : "put down, but not where the carrier stood";
        }

        // A chair where the pet would be set down: that side must count as shut, and a free one must be chosen.
        static string YptSides(Sim a, Sim pet, Lot home)
        {
            string bad = YptThingsAway();
            if (bad.Length > 0) return "things not taken away:" + bad;
            Simulator.Sleep(10u);
            if (!YptOpenGround(a, pet, home)) return "no open ground";
            Vector3 ahead = a.ForwardVector, at, side = ahead;
            int free, shut, best;
            Sim.PutDownPet p = YptPutDown(a, pet);
            YptJig(p);
            try
            {
                YptJigAt(p, a.Position, ahead);
                free = YptStand(p);
                at = YptPetPlace(p);
                YptJigAway(p);
                if (!YptThing("ChairDiningPatioPlastic", ProductVersion.BaseGame, World.SnapToFloor(at + 0.2f * ahead), ahead)) return "no garden chair could be made";
                Simulator.Sleep(60u);
                YptJig(p);
                YptJigAt(p, a.Position, ahead);
                shut = YptStand(p);
                best = YptSide(p, ahead, ref side);
            }
            finally { YptJigAway(p); }
            DiagLine("petputdown: the pet's place " + (at - a.Position).Length().ToString("0.00") + " m ahead: " + free + ", with a chair there " + shut + ", the side chosen " + best);
            return free == 2 && shut < 2 && best == 2 && side.x * ahead.x + side.z * ahead.z < 0.99f ? "True" : "False (" + free + "," + shut + "," + best + ")";
        }

        const float kYptPenIn = 1.6f;

        // Garden chairs close together around a place some metres away: room inside, no way in. (24 at 2.2 m hold a horse, but a Sim has a way in: run of 2 January 2027.)
        static string YptPen(Sim a, Sim pet, Lot home, out Vector3 inside)
        {
            inside = Vector3.Invalid;
            float[] far = { 6f, 4.5f, 8f }, wide = { 1.3f, kYptPenIn };
            int[] chairs = { 26, 32 };
            int places = 0;
            for (int k = 0; k < 24 && places < 4; k++)
            {
                Vector3 at = World.SnapToFloor(a.Position + far[k / 8] * YptTurn(Vector3.UnitZ, k % 8 * Math.PI / 4.0));
                if (LotManager.GetLotAtPoint(at) != home || !World.IsPositionOutside(at) || YptGamesPlace(a, pet, at) != 2) continue;
                places++;
                for (int w = 0; w < wide.Length; w++)
                {
                    for (int i = 0; i < chairs[w]; i++)
                    {
                        Vector3 o = YptTurn(Vector3.UnitZ, i * 2.0 * Math.PI / chairs[w]);
                        if (!YptThing("ChairDiningPatioPlastic", ProductVersion.BaseGame, World.SnapToFloor(at + wide[w] * o), o)) return "no garden chair could be made";
                    }
                    Simulator.Sleep(60u);
                    float way;
                    bool room = YptGamesPlace(a, pet, at) == 2, open = YptWayTo(a, pet, at, out way), here = YptGamesPlace(a, pet, a.Position) == 2;
                    DiagLine("petputdown: " + chairs[w] + " chairs at " + wide[w] + " m around a place " + far[k / 8] + " m away: room inside " + room + ", a way in " + open + (open ? " (" + way.ToString("0.0") + " m long)" : "") + ", room at the carrier " + here);
                    if (room && !open && here) { inside = at; return null; }
                    string bad = YptThingsAway();
                    if (bad.Length > 0) return "chairs not taken away:" + bad;
                    Simulator.Sleep(60u);
                }
            }
            return "no place could be closed off (" + places + " tried)";
        }

        static bool YptWayTo(Sim a, Sim pet, Vector3 at, out float far)
        {
            Sim.PutDownPet p = YptPutDown(a, pet);
            bool way;
            YptJig(p);
            try
            {
                YptJigAt(p, at, a.ForwardVector);
                Route r = p.SocialJig.RouteToJigA(a);
                way = YptSucceeds(r);
                far = way ? r.GetDistanceRemaining() : 0f;
            }
            finally { YptJigAway(p); }
            Simulator.Sleep(10u);
            return way;
        }

        // Planned only, not walked: front door, mailbox, lot corners.
        static int YptLater(Sim a, Sim pet)
        {
            Sim.PutDownPet p = YptPutDown(a, pet);
            int n = 0;
            string said = "";
            YptJig(p);
            try { for (int i = 2; i < kYptPlaces; i++) if (YptSucceeds(YptWay(p, i))) { n++; said += " " + i; } }
            finally { YptJigAway(p); }
            DiagLine("petputdown: later places with a way (2 door, 3 mailbox, 4-7 corners):" + said);
            Simulator.Sleep(10u);
            return n;
        }

        // An order as EA leaves it when the walk ended on the way (the jig 3 m off, the pet's half waiting, no exit reason), then the same with one thing changed. Nobody walks and nothing
        // sleeps in between. A cancelled order, a pet's half that is gone and a carrier on its place must not count as such a walk.
        static string YptTold(Sim a, Sim pet)
        {
            Sim.PutDownPet p = YptPutDown(a, pet);
            bool cut, cancelled, arrived, off;
            YptJig(p);
            try
            {
                a.ClearExitReasons();
                p.LinkedInteractionInstance = Sim.PutDownPet.Singleton.CreateInstance(a, pet, p.GetPriority(), false, true);
                if (!pet.InteractionQueue.AddNext(p.LinkedInteractionInstance)) return "False (the pet does not take its half)";
                YptJigAt(p, a.Position + 3f * a.ForwardVector, a.ForwardVector);
                cut = YptCutShort(p);
                int[] c = PatchCounters();
                int before = c[kYptDown];
                a.AddExitReason(ExitReason.UserCanceled);
                cancelled = YptStill(p) || c[kYptDown] != before;
                a.ClearExitReasons();
                YptJigAt(p, a.Position, a.ForwardVector);
                arrived = YptCutShort(p);
                YptJigAt(p, a.Position + 3f * a.ForwardVector, a.ForwardVector);
                pet.InteractionQueue.CancelAllInteractions();
                off = YptCutShort(p);
            }
            finally { a.ClearExitReasons(); YptJigAway(p); }
            YptCalm(pet);
            return cut && !cancelled && !arrived && !off ? "True" : "False (" + cut + "," + cancelled + "," + arrived + "," + off + ")";
        }

        // The order names a closed-off place. Clicked by the player: it fails as before. Chosen by another fix (lower priority): the pet goes down at a later place.
        static string YptClosedOff(Sim a, Sim pet, Lot home, out string clicked, out bool later, out string told)
        {
            later = false;
            clicked = told = "not asked";
            string bad = YptThingsAway();
            if (bad.Length > 0) return "things not taken away:" + bad;
            Simulator.Sleep(10u);
            if (!YptOpenGround(a, pet, home)) return "no open ground";
            later = YptLater(a, pet) > 0;
            Vector3 inside;
            string no = YptPen(a, pet, home, out inside);
            if (no != null) return no;
            if (!YptHold(a, pet)) return "the pet is not in the arms";
            int[] c = PatchCounters();
            int before = c[kYptDown] + c[kYptDown + 1];
            if (!YptOrder(a, YptPutDown(a, pet, InteractionPriorityLevel.UserDirected, inside))) return "the clicked order is not taken or not over";
            clicked = YptCarries(a, pet) && c[kYptDown] + c[kYptDown + 1] == before ? "True" : "False";
            DiagLine("petputdown: clicked place, still carried " + YptCarries(a, pet) + ", counted " + (c[kYptDown] + c[kYptDown + 1] - before) + ", carrier " + (a.Position - inside).Length().ToString("0.00") + " m from it");
            YptCalm(pet);
            if (!YptCarries(a, pet)) return "put down after the click";
            told = YptTold(a, pet);
            if (!YptCarries(a, pet)) return "put down by the test itself";
            bool over = YptOrder(a, YptPutDown(a, pet, InteractionPriorityLevel.Autonomous, inside)), held = YptCarries(a, pet);
            DiagLine("petputdown: closed-off place, order over " + over + ", still carried " + held + ", carrier " + (a.Position - inside).Length().ToString("0.00") + " m from it, pet " + (pet.Position - a.Position).Length().ToString("0.00") + " m away");
            if (held) { YptDrop(a, pet); return over ? "held" : "the order is not over"; }
            return !YptNear(a.Position, inside, kYptPenIn) && YptNear(pet.Position, a.Position, 2.5f) && pet.Posture == pet.Standing ? "down" : "put down, but in the closed-off place";
        }

        static string YptDownStep(string what, Sim me)
        {
            Lot home = me.SimDescription.LotHome;
            if (what == "make")
                return YptBorn(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), me)
                    && YptPet(CASAgeGenderFlags.Cat, CASAgeGenderFlags.Child, me) && YptPet(CASAgeGenderFlags.LittleDog, CASAgeGenderFlags.Adult, me) ? "ready True" : "a test Sim could not be made; ready False; verdict: SETUP";
            if (what != "force") return "make|force|result|clean";
            Sim a = YptSim(0), kitten = YptSim(1), dog = YptSim(2);
            if (a == null || kitten == null || dog == null) return "no test Sims; verdict: SETUP";
            bool open1, open2, later, on = ShortcutOn("petputdown");
            string one = YptShutIn(a, kitten, home, out open1), two = YptShutIn(a, dog, home, out open2), side = YptSides(a, dog, home), clicked, told, three = YptClosedOff(a, kitten, home, out clicked, out later, out told);
            YptThingsAway();
            int[] c = PatchCounters();
            return "open ground as before: kitten " + open1 + ", small dog " + open2 + "; a free side chosen beside a chair " + side + "; shut in by chairs: kitten " + one + ", small dog " + two
                + "; own place closed off: kitten " + three + "; clicked place kept " + clicked + "; a walk cut short told from a cancelled one " + told + "; later places with a way " + later
                + "; counted " + c[kYptDown] + ", done " + c[kYptDown + 1] + ", errors " + c[kYptDown + 2] + "; verdict: "
                + (c[kYptDown + 2] != 0 || !open1 || !open2 || side != "True" || clicked != "True" || told != "True" || !later ? "WRONG" : on && one == "down" && two == "down" && three == "down" && c[kYptDown + 1] >= 3 ? "FIXED"
                    : !on && one == "held" && two == "held" && three == "held" && c[kYptDown] >= 3 ? "BROKEN" : "WRONG");
        }

        public static object PetPutDownCheck(string what) { return YptCheck("petputdown", what, kYptDown, YptDownStep); }

        // ---- puppypee ----------------------------------------------------------------------------------------------------

        // The home lot first, then other homes: a place in the house that only steps lead away from, with no litter box in reach.
        static List<Lot> YptHouses(Lot home)
        {
            List<Lot> l = new List<Lot>();
            l.Add(home);
            foreach (Lot o in LotManager.AllLots) if (o != home && !o.IsWorldLot && o.IsResidentialLot && o.Household != null && !o.IsHouseboatLot() && l.Count < 15) l.Add(o);
            return l;
        }

        static string YptUpstairs(Sim kitten, Sim puppy, Sim cat, Lot home)
        {
            List<Lot> lots = YptHouses(home);
            int tried = 0;
            for (int k = 0; k < lots.Count; k++)
            {
                GameObject[] things = lots[k].GetObjects<GameObject>();
                int here = 0;
                for (int i = 0; i < things.Length && here < 12; i++)
                {
                    GameObject o = things[i];
                    if (o.HasBeenDestroyed || o is Sim || o.RoomId <= 0 || o.Level < 1) continue;
                    if (!YptPut(kitten, o)) continue;
                    here++;
                    tried++;
                    Simulator.Sleep(1u);
                    if (!YptBehindSteps(kitten) || YptBox(kitten) != null || !YptRoomy(kitten, null)) continue;
                    if (!YptPut(puppy, o) || !YptPut(cat, o)) continue;
                    Simulator.Sleep(1u);
                    DiagLine("puppypee: place " + tried + " on lot " + (k + 1) + " of " + lots.Count + ", level " + kitten.Level + ", room " + kitten.RoomId + ", floor \"" + World.GetFloorSurfaceType(lots[k].LotId, kitten.Position) + "\"");
                    if (YptBehindSteps(puppy) && puppy.LotCurrent == kitten.LotCurrent && !cat.IsOutside && YptDoorWay(cat)) return null;
                }
            }
            return "no house with a roomy place where only steps lead out and a grown cat has a way, " + tried + " places tried on " + lots.Count + " lots";
        }

        static bool YptDoorWay(Sim a)
        {
            Door used = null;
            Route r = null;
            Lot lot = a.LotCurrent;
            return lot.RouteToDoor(lot.FindFrontDoor(), a, Sim.MinDistanceFromDoorWhenGoingIntoYard, Sim.MaxDistanceFromDoorWhenGoingIntoYard, ref used, true, ref r, false, true, null, float.MaxValue);
        }

        // Two places of the room, two or three metres away, that the kitten can walk to: room to step away from a bowl. With a bowl, only places that are away from it count.
        static bool YptRoomy(Sim s, GameObject bowl)
        {
            int n = 0, plans = 0;
            for (int i = 0; i < 16 && n < 2 && plans < 6; i++)
            {
                Vector3 at = World.SnapToFloor(s.Position + (i < 8 ? 2.1f : 2.8f) * YptTurn(Vector3.UnitZ, i % 8 * Math.PI / 4.0));
                if (Math.Abs(at.y - s.Position.y) > 0.2f || World.GetRoomId(at) != World.GetRoomId(s.Position) || ShlNearPortal(s.LotCurrent, at) || !World.TestObjectPlacement(s.ObjectId, TestObjectPlacementBooleans.Routable, at)
                    || bowl != null && YptNear(bowl.Position, at, 1.4f)) continue;
                plans++;
                if (s.CreateRoute().PlanToPoint(at).Succeeded()) n++;
            }
            return n == 2;
        }

        static bool YptPut(Sim s, GameObject by)
        {
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(by.Position);
            f.RequiredRoomID = by.RoomId;
            f.MaximumSearchRadius = 4f;
            Vector3 pos, fwd;
            if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != by.LotCurrent) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return true;
        }

        // Notes the puddles that are on the test lot already, or takes away those that came since.
        static void YptPuddles(bool away)
        {
            if (!away) sYptLot = YptSim(1).LotCurrent.LotId;
            if (sYptLot == 0) return;
            LotLocation[] l = World.GetPuddles(sYptLot, LotLocation.Invalid);
            for (int k = 0; l != null && k < l.Length; k++)
                if (!away) sYptPuddles.Add(l[k]);
                else if (!sYptPuddles.Contains(l[k])) PuddleManager.RemovePuddle(sYptLot, l[k]);
            if (away) sYptLot = 0;
        }

        // Where the three animals stand for the test.
        static readonly Vector3[] sYptSpot = new Vector3[3];

        // The house of the test can belong to other people. The game then makes the animal a guest there, and a guest left alone (nobody at home) loses its orders and is sent home, at once and
        // then every ten minutes. Ending the visit does not help: at the next change of room the game makes a new one, which cancels the order. So the visit is kept and set to greeted (the
        // game's own state), and its two alarms are taken away: one looks every ten minutes who is at home and makes the animal a guest left alone again, the other ends a visit that is late.
        static void YptGreet(Sim s)
        {
            VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            if (v != null && v.Lot != s.LotCurrent) v.Exit();
            if (s.LotCurrent != null && !s.LotCurrent.IsWorldLot) VisitSituation.Create(s, s.LotCurrent);  // gives back the one that is there; none at home or in an empty house
            v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            if (v == null) return;
            VisitSituation.SetVisitToGreeted(s);
            foreach (string name in new string[] { "mCheckForArrivingAndLeaving", "mAlarmHandle" })
            {
                FieldInfo f = typeof(VisitSituation).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
                if (f == null) { DiagLine("puppypee: the visit has no " + name + ", the game can send the animal home"); continue; }
                AlarmManager.Global.RemoveAlarm((AlarmHandle)f.GetValue(v));
                f.SetValue(v, AlarmHandle.kInvalidHandle);
            }
        }

        // An animal that has left its place by more than a step, or stands where the game calls it unsafe (the cat of the run multi-29e, on its walk home), is put back. NRaas Overwatch moves a
        // Sim whose ways have failed for half an hour at one and the same point: first the minute it takes for that is waited out, then the animal is set a centimetre aside, which starts its
        // count anew.
        static void YptStay(int i)
        {
            Sim s = YptSim(i);
            InteractionInstance now = s.InteractionQueue.GetCurrentInteraction();
            string was = YptVisit(s);
            YptGreet(s);
            YptCalm(s);
            Simulator.Sleep(60u);
            bool safe = s.IsInSafeLocation(), away = !safe || !YptNear(s.Position, sYptSpot[i], 0.5f) || World.GetRoomId(s.Position) != World.GetRoomId(sYptSpot[i]);
            string from = YptWhere(s);
            sYptAside[i] = 0.01f - sYptAside[i];
            s.SetPosition(sYptSpot[i] + sYptAside[i] * Vector3.UnitX);
            if (away) Simulator.Sleep(5u);  // back on the lot it is a guest again
            YptGreet(s);
            YptCalm(s);
            DiagLine("puppypee: animal " + i + " before: visit " + was + ", order " + (now == null ? "none" : now.GetType().Name) + ", stood " + from + ", a safe place to the game " + safe + ", put back " + away
                + "; now " + YptWhere(s) + ", safe " + s.IsInSafeLocation() + ", visit " + YptVisit(s) + ", orders " + s.InteractionQueue.Count);
        }

        static readonly float[] sYptAside = new float[3];  // one for each animal: 0.01 and 0 in turn, so never the same point twice running

        static string YptWhere(Sim s)
        {
            Vector3 p = s.Position;
            return p.x.ToString("0.0") + "," + p.y.ToString("0.0") + "," + p.z.ToString("0.0") + " room " + World.GetRoomId(p) + (s.IsOutside ? " outside" : " indoors")
                + (s.LotCurrent == s.LotHome ? " at home" : s.LotCurrent == null || s.LotCurrent.IsWorldLot ? " on no lot" : " on lot " + s.LotCurrent.LotId.ToString("X"));
        }

        static string YptVisit(Sim s)
        {
            VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            return v == null ? "none" : v.Child == null ? "no state" : v.Child.GetType().Name;
        }

        // YptOrder with a record of how the order ends. A walk that fails or is cut short, a cancelled order and a reset look the same in the bladder; the exit reasons, the visit, the place
        // and the order that follows tell them apart.
        static bool YptWatch(Sim s, InteractionInstance i)
        {
            s.ClearExitReasons();
            if (!s.InteractionQueue.Add(i)) { DiagLine("puppypee: " + s.FullName + " does not take the order"); return false; }
            int t = System.Environment.TickCount, ran = -1, shown = 0;
            ExitReason why = ExitReason.None, all = ExitReason.None;
            string visit = "", at = "";
            while (!s.HasBeenDestroyed && s.InteractionQueue.HasInteraction(i) && unchecked(System.Environment.TickCount - t) < 90000)
            {
                int ms = unchecked(System.Environment.TickCount - t);
                if (ran < 0 && s.CurrentInteraction == i) ran = ms;
                why = s.ExitReason;
                string v = YptVisit(s), w = s.IsOutside ? "outside" : "indoors";
                if ((v != visit || w != at || (why & ~all) != 0) && shown++ < 12)
                    DiagLine("puppypee: " + s.FullName + " after " + ms + " ms: " + YptWhere(s) + ", visit " + v + ", exit reasons " + why + ", bladder " + (int)s.Motives.GetValue(CommodityKind.Bladder));
                visit = v;
                at = w;
                all |= why;
                Simulator.Sleep(1u);
            }
            if (s.HasBeenDestroyed) return false;
            bool over = !s.InteractionQueue.HasInteraction(i);
            InteractionInstance next = s.InteractionQueue.GetCurrentInteraction();
            DiagLine("puppypee: " + s.FullName + " order over " + over + " after " + unchecked(System.Environment.TickCount - t) + " ms, began after " + ran + " ms, cancelled " + i.Cancelled + " " + i.CancelledReason + ", exit reasons seen " + all
                + ", last " + why + ", " + YptWhere(s) + ", visit " + YptVisit(s) + ", next order " + (next == null ? "none" : next.GetType().Name));
            return over;
        }

        // As YptGo. With the switch off a puppy or kitten that was moved to another lot (NRaas Overwatch does that after failed ways) has given no answer: it is put back and asked again, twice at most. With the switch on that is a failure.
        static string YptAsk(int i, InteractionDefinition outdoors)
        {
            for (int again = 0; ; again++)
            {
                YptStay(i);
                Sim s = YptSim(i);
                Lot lot = s.LotCurrent;
                string said = YptGo(s, outdoors);
                if (s.HasBeenDestroyed) return "gone";
                if (i == 0 || s.LotCurrent == lot) return said;
                VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
                DiagLine("puppypee: animal " + i + " was sent to another lot during the order (" + said + "), at home " + (s.LotCurrent == s.LotHome) + ", visit now " + (v == null ? "none" : "yes") + ", time " + again);
                if (ShortcutOn("puppypee") || again == 2) return "sent to another lot";
            }
        }

        static bool YptFull(Sim s) { return s.Motives.GetValue(CommodityKind.Bladder) > 50f; }

        // "indoors": relieved in the house. "box": relieved at the litter box. "gave up": the order is over and nothing came of it.
        static string YptGo(Sim s, InteractionDefinition outdoors)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.Motives.MaxEverything();
            s.Motives.SetValue(CommodityKind.Bladder, -60f);
            int room = s.RoomId;
            if (!s.SimDescription.AdultOrAbove && !YptBehindSteps(s)) return "has a way out";
            if (s.IsOutside) return "is outside already";
            if (!YptWatch(s, outdoors.CreateInstance(s, s, YptAsked(InteractionPriorityLevel.UserDirected), true, true))) return "the order is not taken or not over";
            int t = System.Environment.TickCount;  // the litter box is an order of its own; without one nothing more can come, and a minute of waiting only lets other orders move the animal
            while (sYptThings.Count > 0 && sYptThings[0] is LitterBox && !YptFull(s) && s.InteractionQueue.Count > 0 && unchecked(System.Environment.TickCount - t) < 60000) Simulator.Sleep(5u);
            bool full = YptFull(s), box = sYptThings.Count > 0 && sYptThings[0] is LitterBox && YptNear(s.Position, sYptThings[0].Position, 1.6f);
            DiagLine("puppypee: bladder " + (int)s.Motives.GetValue(CommodityKind.Bladder) + ", outside " + s.IsOutside + ", same room " + (s.RoomId == room) + ", at the box " + box);
            return !full ? (s.Motives.GetValue(CommodityKind.Bladder) < -40f ? "gave up" : "half done") : s.IsOutside ? "went outside" : box ? "box" : "indoors";
        }

        // The bowl and the litter box are a question for the kitten alone. Cat and puppy stand about a metre from it after "make" and take the free floor: they go home.
        static void YptKittenAlone()
        {
            for (int i = 0; i < 3; i += 2)
            {
                Sim s = YptSim(i);
                if (s.LotCurrent == s.LotHome && s.LotHome != YptSim(1).LotCurrent) continue;
                YptCalm(s);
                s.SetPosition(s.LotHome.EntryPoint());
                Simulator.Sleep(5u);
                YptGreet(s);  // the visit in the other house ends
                YptCalm(s);
            }
        }

        // A free place for the bowl 0.6 to 1 m from "by", in the same room. The game's own search is no help here: it prefers empty tiles and begins in any direction, so it goes past a free
        // place beside the kitten (run multi-29f).
        static bool YptBowlPlace(GameObject bowl, Vector3 by, out Vector3 pos, out Vector3 fwd)
        {
            pos = by;
            fwd = Vector3.UnitZ;
            for (int i = 0; i < 48; i++)
            {
                fwd = YptTurn(Vector3.UnitZ, i % 16 * Math.PI / 8.0);
                pos = World.SnapToFloor(by + (i < 16 ? 0.8f : i < 32 ? 1f : 0.6f) * fwd);
                if (Math.Abs(pos.y - by.y) < 0.2f && World.GetRoomId(pos) == World.GetRoomId(by) && World.TestObjectPlacement(bowl.ObjectId, TestObjectPlacementBooleans.Routable, pos, fwd)) return true;
            }
            return false;
        }

        // Puts the bowl beside the kitten so that the kitten can still walk to places away from it. Without such a place where it stands, the kitten is set down elsewhere in the same room.
        static string YptBowlBeside(Sim kitten, GameObject bowl)
        {
            Vector3 first = sYptSpot[1];
            int stood = 0, placed = 0;
            for (int i = 0; i < 41 && placed < 12; i++)
            {
                Vector3 at = i == 0 ? first : World.SnapToFloor(first + 0.7f * ((i - 1) / 8 + 1) * YptTurn(Vector3.UnitZ, (i - 1) % 8 * Math.PI / 4.0));
                if (i > 0 && (Math.Abs(at.y - first.y) > 0.2f || World.GetRoomId(at) != World.GetRoomId(first) || ShlNearPortal(kitten.LotCurrent, at)
                    || !World.TestObjectPlacement(kitten.ObjectId, TestObjectPlacementBooleans.Routable, at))) continue;
                stood++;
                kitten.SetPosition(at);
                Simulator.Sleep(1u);
                Vector3 pos, fwd;
                if (!YptBowlPlace(bowl, at, out pos, out fwd)) continue;
                placed++;
                bowl.SetPosition(pos);
                bowl.SetForward(fwd);
                if (!bowl.InWorld) bowl.AddToWorld();
                Simulator.Sleep(10u);
                if (!YptNear(kitten.Position, bowl.Position, 1.1f) || !YptRoomy(kitten, bowl) || !YptBehindSteps(kitten)) continue;
                sYptSpot[1] = at;
                DiagLine("puppypee: the pet bowl stands " + (bowl.Position - kitten.Position).Length().ToString("0.00") + " m from the kitten, place " + stood + " of the kitten, bowl set down " + placed + " times");
                return "a pet bowl beside the kitten True";
            }
            kitten.SetPosition(first);
            return "no place for a pet bowl beside the kitten, " + stood + " places of the kitten tried, bowl set down " + placed + " times; verdict: SETUP";
        }

        // Puts the litter box where the kitten has a way to it: near the kitten first (2 m, eight sides), then wherever the game finds room.
        static string YptBoxInReach(Sim kitten, GameObject box)
        {
            int placed = 0;
            for (int i = 0; i < 12; i++)
            {
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(i < 8 ? kitten.Position + 2f * YptTurn(Vector3.UnitZ, i * Math.PI / 4.0) : kitten.Position);
                f.RequiredRoomID = kitten.RoomId;
                if (i < 8) f.MaximumSearchRadius = 1f;
                Vector3 pos, fwd;
                if (!World.FindGoodLocation(box.ObjectId, f, out pos, out fwd) || YptNear(kitten.Position, pos, 1f)) continue;
                placed++;
                box.SetPosition(pos);
                box.SetForward(fwd);
                if (!box.InWorld) box.AddToWorld();
                Simulator.Sleep(10u);  // the game's searches find a new thing a moment later
                if (YptBox(kitten) != box) continue;
                DiagLine("puppypee: the litter box stands " + (box.Position - kitten.Position).Length().ToString("0.00") + " m from the kitten, set down " + placed + " times");
                return "litter box in the room True";
            }
            return "no place for a litter box with a way for the kitten, set down " + placed + " times; verdict: SETUP";
        }

        static string YptPeeStep(string what, Sim me)
        {
            if (what == "make")
            {
                if (!YptBorn(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat), me) || !YptPet(CASAgeGenderFlags.Cat, CASAgeGenderFlags.Child, me)
                    || !YptPet(CASAgeGenderFlags.Dog, CASAgeGenderFlags.Child, me)) return "a test animal could not be made; ready False; verdict: SETUP";
                string no = YptUpstairs(YptSim(1), YptSim(2), YptSim(0), me.SimDescription.LotHome);
                if (no != null) return no + "; ready False; verdict: SETUP";
                for (int i = 0; i < 3; i++) sYptSpot[i] = YptSim(i).Position;
                YptPuddles(false);
                return "ready True";
            }
            Sim cat = YptSim(0), kitten = YptSim(1), puppy = YptSim(2);
            if (cat == null || kitten == null || puppy == null) return "no test animals; verdict: SETUP";
            bool on = ShortcutOn("puppypee");
            int[] c = PatchCounters();
            if (what == "force")
            {
                int before = c[kYptPee] + c[kYptPee + 1];
                for (int i = 1; i < 3; i++) YptStay(i);  // no orders to go home while the cat is asked
                string big = YptAsk(0, Sim.CatPee.PeeOutdoorSingleton);
                bool alone = c[kYptPee] + c[kYptPee + 1] == before;
                string one = YptAsk(1, Sim.CatPee.PeeOutdoorSingleton), two = YptAsk(2, Sim.DogPee.PeeOutdoorSingleton);
                return "only steps lead out; told to go outside: grown cat " + big + ", not touched " + alone + ", kitten " + one + ", puppy " + two + "; verdict: "
                    + (c[kYptPee + 2] != 0 || !alone || big != "went outside" ? "WRONG" : on && one == "indoors" && two == "indoors" && c[kYptPee + 1] >= 2 ? "FIXED" : !on && one == "gave up" && two == "gave up" && c[kYptPee] >= 2 ? "BROKEN" : "WRONG");
            }
            if (what == "bowlput")  // on its own, as the litter box
            {
                YptThingsAway();
                YptKittenAlone();
                YptStay(1);
                Simulator.Sleep(10u);
                GameObject bowl = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(0x98A4ADUL, 0x319E4F1D, 0x48000000)) as GameObject;  // petBowlCheap
                if (bowl != null) sYptThings.Add(bowl);
                if (!(bowl is PetBowl)) return "no pet bowl could be made; verdict: SETUP";
                return YptBowlBeside(kitten, bowl);
            }
            if (what == "bowl")
            {
                YptStay(1);
                if (sYptThings.Count == 0 || !YptNear(kitten.Position, sYptThings[0].Position, 1.2f)) return "the kitten is not beside the pet bowl; verdict: SETUP";
                string one = YptAsk(1, Sim.CatPee.PeeOutdoorSingleton);
                bool away = !YptNear(kitten.Position, sYptThings[0].Position, 1.2f);
                DiagLine("puppypee: " + (kitten.Position - sYptThings[0].Position).Length().ToString("0.00") + " m from the pet bowl, floor \"" + World.GetFloorSurfaceType(kitten.LotCurrent.LotId, kitten.Position) + "\"");
                return "beside a pet bowl; told to go outside: kitten " + one + ", away from the bowl " + away + "; verdict: "
                    + (c[kYptPee + 2] != 0 ? "WRONG" : on && one == "indoors" && away ? "FIXED" : !on && one == "gave up" && !away ? "BROKEN" : "WRONG");
            }
            if (what == "put")
            {
                YptThingsAway();
                YptKittenAlone();
                YptStay(1);
                Simulator.Sleep(10u);
                GameObject box = GlobalFunctions.CreateObjectOutOfWorld("LitterBoxCheap", ProductVersion.EP5) as GameObject;
                if (box != null) sYptThings.Add(box);
                return box is LitterBox ? YptBoxInReach(kitten, box) : "no litter box could be made; verdict: SETUP";
            }
            if (what == "box")
            {
                YptStay(1);
                if (sYptThings.Count == 0 || YptBox(kitten) != sYptThings[0]) return "the kitten has no way to the litter box; verdict: SETUP";
                string one = YptAsk(1, Sim.CatPee.PeeOutdoorSingleton);
                return "a litter box in reach; told to go outside: kitten " + one + "; verdict: " + (c[kYptPee + 2] != 0 ? "WRONG" : on && one == "box" && c[kYptPee + 3] > 0 ? "FIXED" : !on && one == "gave up" ? "BROKEN" : "WRONG");
            }
            return "make|force|bowlput|bowl|put|box|result|clean";
        }

        public static object PuppyPeeCheck(string what) { return YptCheck("puppypee", what, kYptPee, YptPeeStep); }
    }
}
