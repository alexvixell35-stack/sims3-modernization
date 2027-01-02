using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of PetRest.cs (docs/12774): makes its own animals on the home lot, asks the game's own scoring, sends the dog to lie down on the floor, then the dog into a pet house and the
    // cat into a pet bed, takes everything away. "make", "force", "bed" and "clean" run in their own task, the harness asks again until the answer is there.
    public static partial class Fixes
    {
        delegate string PrqStep(string what, Sim me);

        static readonly List<SimDescription> sPrqMade = new List<SimDescription>();
        static bool sPrqBusy;
        static string sPrqAnswer = "", sPrqAsked = "";
        static InteractionInstance sPrqOrder;
        static readonly List<GameObject> sPrqThings = new List<GameObject>();  // petlierest: pet house, pet bed (from "bed" on), then the floor places of the pets; wildgraze: plant, picked food, soil
        static readonly InteractionInstance[] sPrqRests = new InteractionInstance[2];  // the dog's in the house, the cat's in the bed
        static readonly PrqNote[] sPrqNotes = { new PrqNote(), new PrqNote() };  // what happened to these two, written down by the orders themselves
        static readonly List<Sim> sPrqCalm = new List<Sim>();  // others on the lot, without their own wishes while the two lie
        static readonly string[] kPrqPlaces = { "pet house", "pet bed" };

        sealed class PrqNote
        {
            public bool Ran, Inside, Hour, Rang, Over, Done;
            public float From, Lasted, Need;
            public string Why = "", Queue = "";
        }

        static object PrqCheck(string sw, string what, int slot, PrqStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPrqBusy) return head + "running";
            if (what != "result" && sPrqAnswer.Length > 0 && sPrqAsked == key) return head + sPrqAnswer;
            if (what != "make" && what != "force" && what != "bed" && what != "clean") return PrqRun(head, key, what, slot, step);
            sPrqBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try
                {
                    if (what == "make" || what == "clean") { PrqLetGo(); Simulator.Sleep(5u); }
                    PrqRun(head, key, what, slot, step);
                }
                finally { sPrqBusy = false; }
            }));
            return head + "running";
        }

        static string PrqRun(string head, string key, string what, int slot, PrqStep step)
        {
            string line = head, said = null;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") said = PrqAway();
                else if (!GameUtils.IsInstalled(ProductVersion.EP5)) said = "Pets is not installed; verdict: SETUP";
                else if (Sim.ActiveActor == null || Sim.ActiveActor.Household == null || Sim.ActiveActor.Household.LotHome == null) said = "no played family with a home; verdict: SETUP";
                else
                {
                    if (what == "make") PrqAway();
                    if (what == "force") for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    said = step(what, Sim.ActiveActor);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (said != null)
            {
                if (said.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) { sPrqAnswer = said; sPrqAsked = key; }
                line += said;
            }
            DiagLine(line);
            return line;
        }

        // The animals leave bed, house and floor by the game's own reset; PrqAway takes them out of the world afterwards.
        static void PrqLetGo()
        {
            foreach (SimDescription d in sPrqMade)
                try
                {
                    Sim s = d.CreatedSim;
                    if (s == null || s.HasBeenDestroyed) continue;
                    PetSurfacePosture lies = s.Posture as PetSurfacePosture;
                    GameObject under = lies == null ? null : lies.Container as PetSurfacePosture.PetSurfaceFloorJig;
                    if (under != null && !sPrqThings.Contains(under)) sPrqThings.Add(under);
                    s.InteractionQueue.CancelAllInteractions();
                    s.SetObjectToReset();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { DiagLine("petrest: letting go of " + d.FirstName + " failed: " + e.GetType().Name + " " + e.Message); }
        }

        static string PrqAway()
        {
            string bad = "";
            foreach (SimDescription d in sPrqMade)
                try
                {
                    Sim s = d.CreatedSim;
                    PetPoolManager.RemovePet(PetPoolType.WildHorse, d);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.UnParent(); s.Destroy(); }
                    d.Dispose(true, false, false);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            int n = sPrqMade.Count;
            sPrqMade.Clear();
            foreach (GameObject o in sPrqThings)
                try { if (!o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + o.GetType().Name + " " + e.GetType().Name; }
            sPrqThings.Clear();
            for (int i = 0; i < 2; i++) { sPrqRests[i] = null; sPrqNotes[i] = new PrqNote(); }
            foreach (Sim s in sPrqCalm) if (!s.HasBeenDestroyed && s.Autonomy != null) s.Autonomy.DecrementAutonomyDisabled();
            sPrqCalm.Clear();
            sPrqOrder = null; sPrqAnswer = ""; sPrqAsked = "";
            return "cleaned " + n + " test animals" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static Sim PrqSim(int i) { Sim s = i < sPrqMade.Count ? sPrqMade[i].CreatedSim : null; return s == null || s.HasBeenDestroyed ? null : s; }

        static SimDescription PrqDesc(CASAgeGenderFlags species)
        {
            SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) return null;
            d.FirstName = "Rest" + sPrqMade.Count; d.LastName = "Prqpet";
            sPrqMade.Add(d);
            return d;
        }

        static Sim PrqBorn(SimDescription d, Lot home)
        {
            Sim s = d.Instantiate(home.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.TraitManager.RemoveAllElements();  // a trait has its own likings
            return s;
        }

        // A place indoors, away from doors and stairs, the ground floor first; the yard when there is none. A room number does not say indoors: a fenced yard or a terrace has one
        // too, and the game calls a room with a number outdoors when less than half of it is covered. So the place itself is asked. Up to 3 tries in each room.
        static bool PrqInside(GameObject s, Lot home)
        {
            Vector3 pos, fwd;
            List<GameObject> all = new List<GameObject>(home.GetObjects<GameObject>());
            for (int ground = 1; ground >= 0; ground--)
            {
                Dictionary<int, int> tries = new Dictionary<int, int>();
                foreach (GameObject o in all)
                {
                    int room = o.RoomId, n;
                    if (o is Sim || o.InInventory || room <= 0 || (o.Level == 0) != (ground == 1) || o.IsOutside) continue;
                    tries.TryGetValue(room, out n);
                    if (n >= 3) continue;
                    tries[room] = n + 1;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(o.Position);
                    f.RequiredRoomID = room;
                    f.MaximumSearchRadius = 4f;
                    if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != home || World.IsPositionOutside(pos) || ShlNearPortal(home, pos)) continue;
                    s.SetPosition(pos);
                    s.SetForward(fwd);
                    return true;
                }
            }
            return PrqYard(s, home);
        }

        static string PrqSpot(Sim s)
        {
            return (s.IsOutside ? "outdoors" : "indoors") + " (room " + s.RoomId + ", level " + s.Level + ", roof or floor above " + World.HasAnyRoofOrFloorAbovePos(s.Position) + ")";
        }

        static string PrqSky() { return "weather " + (Sims3.Gameplay.Seasons.SeasonsManager.Enabled ? Sims3.Gameplay.Seasons.SeasonsManager.CurrentWeather.ToString() : "none, no Seasons"); }

        static bool PrqYard(GameObject s, Lot home)
        {
            Vector3 pos = home.EntryPoint(), fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd)) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return true;
        }

        // The large bed takes cats and dogs of every size. Both are made by their key in the game's own list of objects.
        static string PrqFurnish(Lot home)
        {
            ulong[] keys = { 0x000000000098AA00ul, 0x000000000098AA06ul };
            for (int i = 0; i < 2; i++)
            {
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(keys[i], 0x319E4F1Du, 0x48000000u)) as GameObject;
                if (o != null) sPrqThings.Add(o);
                if (i == 0 ? !(o is PetHouse) : !(o is PetBedLarge)) return "no " + kPrqPlaces[i] + " could be made";
                if (i == 0 ? !PrqYard(o, home) : !PrqInside(o, home)) return "no place for the " + kPrqPlaces[i];
                o.AddToWorld();
            }
            return null;
        }

        static InteractionObjectPair PrqLieOf(GameObject o)
        {
            foreach (InteractionObjectPair p in o.Interactions) if (p.Tuning != null && sPrqOffers.Contains(p.Tuning)) return p;
            return null;
        }

        static float PrqScore(Sim s, InteractionDefinition d) { return s.Autonomy.CalculateScoreForObjectInteraction(new InteractionObjectPair(d, s)); }

        // Waits for the next tick of the game's clock. Within one tick the fix desireslope (on by default) keeps how much a Sim wants each need, so a need changed by hand
        // does not count until the clock has moved on.
        static bool PrqTick()
        {
            long was = SimClock.CurrentTicks;
            for (int i = 0; i < 300 && SimClock.CurrentTicks == was; i++) Simulator.Sleep(1u);
            return SimClock.CurrentTicks != was;
        }

        static void PrqContent(Sim s, float lie)
        {
            s.Motives.MaxEverything();
            s.Motives.SetValue(CommodityKind.LieDown, lie);
        }

        static string PrqN(float f) { return ((int)Math.Round(f)).ToString(); }

        // ---- petlierest: make, force, look, clean ---------------------------------------------------------------------------

        static string PrqRestStep(string what, Sim me)
        {
            Lot home = me.Household.LotHome;
            if (what == "make")
            {
                CASAgeGenderFlags[] kinds = { CASAgeGenderFlags.Dog, CASAgeGenderFlags.Cat };
                foreach (CASAgeGenderFlags k in kinds)
                {
                    SimDescription d = PrqDesc(k);
                    if (d == null) return "no " + k + " could be made; verdict: SETUP";
                    me.Household.Add(d);
                    Sim s = PrqBorn(d, home);
                    if (s == null || !PrqInside(s, home)) return "no place for the " + k + "; verdict: SETUP";
                }
                return "ready True, dog " + PrqSpot(PrqSim(0)) + ", cat " + PrqSpot(PrqSim(1)) + ", " + PrqSky() + ", lying down is " + sPrqSaid;
            }
            Sim dog = PrqSim(0), cat = PrqSim(1);
            if (dog == null || cat == null) return "no dog or no cat; verdict: SETUP";
            if (what == "force") return PrqRestForce(dog, cat);
            if (what == "look") return PrqRestLook(dog);
            if (what == "bed") return PrqBedOrder(dog, cat, home);
            if (what == "bedlook") return PrqBedLook(dog, cat);
            return "make|force|look|bed|bedlook|result|clean";
        }

        static string PrqRestForce(Sim dog, Sim cat)
        {
            InteractionDefinition lie = PetSurfacePosture.LayDownHere.Singleton;
            bool on = ShortcutOn("petlierest");
            if (sPrqOffers.Count == 0) return "lying down is " + sPrqSaid + "; verdict: NOBUG";
            bool need = dog.Motives.HasMotive(CommodityKind.LieDown) && cat.Motives.HasMotive(CommodityKind.LieDown);
            List<InteractionObjectPair> listed = dog.SimCommodityInteractionMap.InteractionsForCommodity(CommodityKind.LieDown);
            bool inList = false;
            if (listed != null) foreach (InteractionObjectPair p in listed) if (object.ReferenceEquals(p.InteractionDefinition, lie)) inList = true;
            PrqContent(dog, -80f); PrqContent(cat, -80f);
            foreach (Sim s in new Sim[] { dog, cat })
                if (s.LotCurrent != s.LotHome || s.IsOutside)  // walked out since "make"
                {
                    s.InteractionQueue.CancelAllInteractions(); Simulator.Sleep(5u);
                    PrqInside(s, s.LotHome);
                }
            string spots = "dog " + PrqSpot(dog) + ", cat " + PrqSpot(cat) + ", " + PrqSky();
            DiagLine("petlierest spots: " + spots);
            if (!need || dog.LotCurrent != dog.LotHome || cat.LotCurrent != cat.LotHome) return "the need is there " + need + ", at home " + (dog.LotCurrent == dog.LotHome && cat.LotCurrent == cat.LotHome) + "; verdict: SETUP";
            // Both pets are kept out of the rain, so this step gives no verdict on PrqWet; the answer names places and weather.
            if (PrqWet(dog) || PrqWet(cat)) return "no free place indoors on the home lot: " + spots + "; verdict: SETUP";
            bool clock = PrqTick();
            PrqContent(dog, -80f); PrqContent(cat, -80f);
            float d1 = PrqScore(dog, lie), c1 = PrqScore(cat, lie);
            clock &= PrqTick();
            PrqContent(dog, 100f);
            float d2 = PrqScore(dog, lie);
            clock &= PrqTick();
            if (!clock) return "the game's clock stands still; verdict: SETUP";
            PrqContent(dog, -80f);
            dog.Motives.SetValue(CommodityKind.Hunger, -70f);
            int kept = PatchCounters()[kPrqRest + 4];
            float d3 = PrqScore(dog, lie);
            bool held = PatchCounters()[kPrqRest + 4] > kept;  // it wanted to, and the hunger held it back
            PrqContent(dog, -100f);
            bool start = on && PrqStart(dog) && dog.Motives.GetValue(CommodityKind.LieDown) > -99f;
            PrqContent(dog, -80f);
            DiagLine("petlierest scores: dog " + PrqN(d1) + ", cat " + PrqN(c1) + ", rested dog " + PrqN(d2) + ", hungry dog " + PrqN(d3));
            bool wants = d1 > 50f && c1 > 50f, never = d1 <= 0.01f && c1 <= 0.01f;
            if (wants)
            {
                sPrqOrder = lie.CreateInstance(dog, dog, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (!dog.InteractionQueue.Add(sPrqOrder)) return "the dog did not take the order to lie down; verdict: SETUP";
            }
            int[] c = PatchCounters();
            bool calm = d2 < 5f && d3 <= 0.01f;
            return "tired of standing, needs fine: dog wants to lie down " + (d1 > 50f) + ", cat " + (c1 > 50f) + "; a rested dog " + (d2 >= 5f) + ", a hungry one " + (d3 > 0.01f) + " (held back " + held + ")"
                + "; listed for the need " + inList + "; old save given a start " + start + "; " + spots + "; rain rule not tested; verdict: "
                + (c[kPrqRest + 2] != 0 || !inList ? "WRONG" : !on && never && calm && c[kPrqRest] > 0 ? "BROKEN" : on && wants && calm && held && start && c[kPrqRest + 1] > 0 ? "FIXED" : "WRONG");
        }

        static string PrqRestLook(Sim dog)
        {
            if (!ShortcutOn("petlierest")) return "never lies down just to rest, need still low " + (dog.Motives.GetValue(CommodityKind.LieDown) < -60f) + "; verdict: BROKEN";
            if (sPrqOrder == null) return "no order was given; verdict: SETUP";
            PetSurfacePosture p = dog.Posture as PetSurfacePosture;
            bool lies = p != null && p.IsOnFloor;
            if (!lies) return "on its way " + dog.InteractionQueue.HasInteraction(sPrqOrder) + "; verdict: WAIT";
            float v = dog.Motives.GetValue(CommodityKind.LieDown);
            bool clear = !ShlNearPortal(dog.LotCurrent, dog.Position);
            return "lies on the floor True, need filled " + (v > 60f) + ", away from doors and stairs " + clear + "; verdict: " + (v > 60f && clear ? "FIXED" : "WRONG");
        }

        // ---- petlierest: bed, bedlook: the offers of the pet house and the pet bed, and the end of a rest there ------------

        static PrqNote PrqNoteOf(InteractionInstance i)
        {
            for (int k = 0; k < 2; k++) if (sPrqRests[k] != null && object.ReferenceEquals(sPrqRests[k], i)) return sPrqNotes[k];
            return null;
        }

        // The order has begun and its hour runs. For the two orders of this check the alarm is set forward to ring in three minutes.
        static void PrqTimed(InteractionInstance i, AlarmHandle h)
        {
            PrqNote n = PrqNoteOf(i);
            if (n == null) return;
            n.Ran = true;
            n.From = SimClock.ElapsedTime(TimeUnit.Minutes);
            n.Inside = i.InstanceActor.Posture != null && i.InstanceActor.Posture.Container == i.Target;
            float left = AlarmManager.Global.GetTimeLeft(h, TimeUnit.Minutes);
            n.Hour = left > 0f && left <= kPrqRestMinutes;
            AlarmManager.Global.SetNewAlarmTime(h, 3f, TimeUnit.Minutes);
        }

        static void PrqRang(InteractionInstance i)
        {
            PrqNote n = PrqNoteOf(i);
            if (n != null) n.Rang = true;
        }

        // Right after the game's own method: why it ended and who waited.
        static void PrqOver(InteractionInstance i, bool done)
        {
            PrqNote n = PrqNoteOf(i);
            if (n == null) return;
            try
            {
                Sim s = i.InstanceActor;
                n.Done = done;
                n.Lasted = SimClock.ElapsedTime(TimeUnit.Minutes) - n.From;
                n.Need = s.Motives.GetValue(CommodityKind.LieDown);
                n.Why = s.ExitReason.ToString();
                n.Queue = PrqWaiting(s, i);
                n.Over = true;
                DiagLine("petlierest rest over: " + s.FirstName + " after " + PrqN(n.Lasted) + " min, done " + done + ", reason " + n.Why + ", our alarm rang " + n.Rang + ", waiting: " + n.Queue);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { PrqError("petlierest", kPrqRest, e); }
        }

        // The other orders in the queue, "nothing" when there is none.
        static string PrqWaiting(Sim s, InteractionInstance but)
        {
            string line = "";
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList)
                if (!object.ReferenceEquals(q, but)) line += (line.Length == 0 ? "" : " + ") + (q.InteractionDefinition == null ? "?" : q.InteractionDefinition.GetType().FullName);
            return line.Length == 0 ? "nothing" : line;
        }

        // Any second order ends a rest in a pet bed (the game's own rule, LieDownPet.LoopFunc), and a Sim who comes to pet the cat gives her one. So nobody else on the lot
        // follows a wish of its own until PrqAway.
        static void PrqQuiet(Lot home, Sim dog, Sim cat)
        {
            foreach (Sim s in new List<Sim>(home.GetAllActors()))
            {
                if (s == dog || s == cat || s.HasBeenDestroyed || s.Autonomy == null || sPrqCalm.Contains(s)) continue;
                s.Autonomy.IncrementAutonomyDisabled();
                sPrqCalm.Add(s);
                InteractionInstance now = s.CurrentInteraction;
                if (now != null && (now.Target == dog || now.Target == cat)) s.InteractionQueue.CancelAllInteractions();
            }
        }

        static string PrqBedOrder(Sim dog, Sim cat, Lot home)
        {
            if (sPrqOffers.Count == 0) return "lying down is " + sPrqSaid + "; verdict: NOBUG";
            if (cat.Posture is PetSurfacePosture) return "the cat does not stand; verdict: SETUP";
            if (sPrqThings.Count == 0)
            {
                string no = PrqFurnish(home);  // only now: standing free for longer, the offer would draw the family's pets and strays there first
                if (no != null) return no + "; verdict: SETUP";
                Simulator.Sleep(5u);
            }
            if (sPrqThings.Count < 2) return "no pet house or no pet bed; verdict: SETUP";
            bool on = ShortcutOn("petlierest"), wants = true, never = true, listed = true;
            string hooks = EpJoin(EpLive(typeof(PrqHouseHook), 1), EpLive(typeof(PrqBedHook), 1)), line = "", log = "petlierest places:";
            Sim[] pets = { dog, cat };
            InteractionObjectPair[] lies = new InteractionObjectPair[2];
            PrqContent(cat, -80f);
            for (int i = 0; i < 2; i++)
            {
                GameObject o = sPrqThings[i];
                if (o.HasBeenDestroyed || o.LotCurrent != home || pets[i].LotCurrent != home) return "the " + kPrqPlaces[i] + " stands at home " + (!o.HasBeenDestroyed && o.LotCurrent == home) + ", its pet is at home " + (pets[i].LotCurrent == home) + "; verdict: SETUP";
                if (o.InUse) return "the " + kPrqPlaces[i] + " is in use by " + o.ActorsUsingMe[0].FirstName + "; verdict: SETUP";
                lies[i] = PrqLieOf(o);
                if (lies[i] == null) return "the " + kPrqPlaces[i] + " does not offer to lie down; verdict: WRONG";
                List<InteractionObjectPair> l = home.Map == null ? null : home.Map.InteractionsForCommodity(CommodityKind.LieDown);
                if (l == null || !l.Contains(lies[i])) listed = false;
                PrqContent(pets[i], -80f);
                float v = cat.Autonomy.CalculateScoreForObjectInteraction(lies[i]);  // the cat stands; to the dog on the floor everything else is worth nothing for an hour
                if (v <= 20f) wants = false;
                if (v >= 5f) never = false;
                line += (i == 0 ? "" : ", ") + kPrqPlaces[i] + " wanted " + (v > 20f);
                log += " " + kPrqPlaces[i] + " " + PrqN(v);
            }
            DiagLine(log);
            line += "; listed for the need " + listed + "; hooks " + (hooks.Length == 0 ? "in place" : hooks) + "; verdict: ";
            if (hooks.Length != 0 || !listed) return line + "WRONG";
            if (!on) return line + (never ? "BROKEN" : "WRONG");
            if (!wants) return line + "WRONG";
            PrqQuiet(home, dog, cat);
            for (int i = 0; i < 2; i++)
            {
                InteractionInstance order = lies[i].InteractionDefinition.CreateInstance(sPrqThings[i], pets[i], new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                sPrqRests[i] = order;
                pets[i].InteractionQueue.CancelAllInteractions();
                if (!pets[i].InteractionQueue.Add(order)) return "the order for the " + kPrqPlaces[i] + " was not taken; verdict: SETUP";
            }
            return line + "FIXED";
        }

        // Judged by what the orders wrote down themselves, as an order can begin and end between two looks. Each pet must have lain in its place by the offered order with the
        // need filled. The game's own rule may end the rest in the bed early, when something else waits in the queue; the answer says so. At least one rest must have been ended by
        // the alarm of this fix, otherwise that part is not shown.
        static string PrqBedLook(Sim dog, Sim cat)
        {
            if (!ShortcutOn("petlierest")) return "no rest in a pet house or a pet bed without the offer; verdict: BROKEN";
            Sim[] pets = { dog, cat };
            string line = "";
            bool wait = false, never = false, wrong = false;
            int rang = 0;
            for (int i = 0; i < 2; i++)
            {
                if (sPrqRests[i] == null) return "no order was given; verdict: SETUP";
                PrqNote n = sPrqNotes[i];
                bool inside = pets[i].Posture != null && pets[i].Posture.Container == sPrqThings[i], filled = n.Need > 60f;
                line += (i == 0 ? "" : ", ") + kPrqPlaces[i] + ": ";
                if (n.Over)
                {
                    bool second = i == 1 && !n.Rang && n.Queue != "nothing";
                    line += "lay there " + n.Inside + ", need filled " + filled + ", hour set " + n.Hour + ", over after " + PrqN(n.Lasted) + " min by " + (n.Rang ? "the alarm" : second ? "the game's rule, another order waited" : "something else")
                        + " (" + n.Why + "; queue " + n.Queue + ")";
                    if (n.Rang) rang++;
                    if (!n.Inside || !filled || !n.Hour || !n.Done || !n.Rang && !second) wrong = true;
                    continue;
                }
                if (pets[i].InteractionQueue.HasInteraction(sPrqRests[i]) || object.ReferenceEquals(pets[i].CurrentInteraction, sPrqRests[i])) { wait = true; line += n.Ran ? "lies there" : "on its way"; continue; }
                never = true;  // gone from the queue: never begun, or broken off by a reset
                line += (n.Ran ? "the rest was broken off without an end" : "the order was dropped before the pet lay down") + ", it is in there " + inside + ", queue " + PrqWaiting(pets[i], null);
            }
            return line + "; verdict: " + (wrong ? "WRONG" : never ? "SETUP" : wait ? "WAIT" : rang > 0 ? "FIXED" : "SETUP");
        }

        public static object PetLieRestCheck(string what) { return PrqCheck("petlierest", what, kPrqRest, PrqRestStep); }

        // ---- wildgraze: make, force, clean -----------------------------------------------------------------------------------

        static bool PrqPool(SimDescription d)
        {
            if (PetPoolManager.AddPet(PetPoolType.WildHorse, d)) return true;
            PetPool pool;
            if (Household.PetHousehold == null || !PetPoolManager.TryGetPetPool(PetPoolType.WildHorse, out pool) || pool.SimDescriptionIds == null) return false;
            List<ulong> ids = pool.SimDescriptionIds, town = new List<ulong>(ids);
            ids.RemoveRange(1, ids.Count - 1);  // the pool is full: room for the length of this one call, the town's horses stay where they are
            try { return PetPoolManager.AddPet(PetPoolType.WildHorse, d); }
            finally { foreach (ulong id in town) if (!ids.Contains(id)) ids.Add(id); }
        }

        // First the game's search, for an object in the world already as the game's own spawner of plants has it; when it finds nothing, set down at the lot's entry without a
        // search. Nobody walks to these things, but the score counts the way: it is the wish * 1 hour / (1 hour + distance / speed), and a grown horse is put beside each of them.
        static string PrqSetDown(GameObject o, Lot home)
        {
            o.AddToWorld();
            if (PrqYard(o, home)) return "by the game's search";
            o.SetPosition(World.SnapToFloor(home.EntryPoint()));
            return "without a search";
        }

        // A tomato plant and a picked tomato in the yard. Null when something is missing, then "no" says what.
        static string PrqSow(Lot home, out string no)
        {
            IngredientData tomato;
            no = "no tomato in the game";
            if (!IngredientData.NameToDataMap.TryGetValue("Tomato", out tomato)) return null;
            no = "no soil could be made";
            Soil soil = GlobalFunctions.CreateObjectOutOfWorld("GardenSoil") as Soil;
            if (soil == null) return null;
            sPrqThings.Add(soil);
            string where = "plant set down " + PrqSetDown(soil, home);
            soil.SetPlanted();
            Ingredient seed = Ingredient.Create(tomato, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed), food = Ingredient.Create(tomato);
            if (food != null) sPrqThings.Insert(0, food);
            Plant plant = seed == null ? null : Plant.CreatePlantFromSeed(seed, soil, null);
            if (seed != null) seed.Destroy();
            if (plant != null) sPrqThings.Insert(0, plant);  // goes before its soil
            no = "plant made " + (plant != null) + ", tomato made " + (food != null);
            if (plant == null || food == null) return null;
            plant.SetGrowthState(PlantGrowthState.Mature);  // a fresh seed is refused to a horse
            return where + ", tomato " + PrqSetDown(food, home);
        }

        static InteractionObjectPair PrqEatOf(int i)
        {
            GameObject o = i < sPrqThings.Count ? sPrqThings[i] : null;
            InteractionTuning t = PrqTuning(kPrqFood[i]);
            if (o == null || o.HasBeenDestroyed || o.LotCurrent == null || t == null) return null;
            foreach (InteractionObjectPair p in o.Interactions) if (object.ReferenceEquals(p.Tuning, t)) return p;
            return null;
        }

        static InteractionTestResult PrqAllows(InteractionObjectPair eat, Sim horse)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(eat, horse, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback why = null;
            return eat.InteractionDefinition.Test(ref p, ref why);
        }

        // What the game's own scoring says for the plant (0) or the picked tomato (1): at ease, then very hungry, where the game's own curve wants food (it is flat above -36).
        // The clock moves on before each, see PrqTick. Null when it stands still.
        static float[] PrqFoodScores(Sim horse, InteractionObjectPair eat)
        {
            float[] v = new float[2];
            for (int i = 0; i < 2; i++)
            {
                if (!PrqTick()) return null;
                horse.Motives.MaxEverything();
                if (i == 1) horse.Motives.SetValue(CommodityKind.Hunger, -70f);
                v[i] = horse.Autonomy.CalculateScoreForObjectInteraction(eat);
            }
            horse.Motives.MaxEverything();
            return v;
        }

        // Beside the plant or the tomato, where there is room.
        static void PrqBeside(Sim horse, GameObject o)
        {
            Vector3 pos = o.Position, fwd = Vector3.UnitZ;
            if (!GlobalFunctions.FindGoodLocationNearby(horse, ref pos, ref fwd)) return;
            horse.SetPosition(pos);
            horse.SetForward(fwd);
        }

        static string PrqWildStep(string what, Sim me)
        {
            Lot home = me.Household.LotHome;
            if (what == "make")
            {
                string no, where = PrqSow(home, out no);
                if (where == null) return no + "; verdict: SETUP";
                return "ready " + (Household.PetHousehold != null) + ", " + where;
            }
            if (what != "force") return "make|force|result|clean";
            SimDescription wd = PrqDesc(CASAgeGenderFlags.Horse), fd = PrqDesc(CASAgeGenderFlags.Horse);
            if (wd == null || fd == null || !PrqPool(wd)) return "no horse or no wild pool; verdict: SETUP";
            me.Household.Add(fd);
            Sim wild = PrqBorn(wd, home), own = PrqBorn(fd, home);
            if (wild == null || own == null) return "wild horse in the world " + (wild != null) + ", the family's " + (own != null) + "; verdict: SETUP";
            PrqYard(wild, home); PrqYard(own, home);  // where there is no room they stay at the entry where they came in, they are only scored
            bool isWild = WildHorses.IsWildHorse(wd), ownWild = WildHorses.IsWildHorse(fd);
            if (!isWild || ownWild) return "the first is a wild horse " + isWild + ", the second " + ownWild + "; verdict: SETUP";
            bool born = wild.Motives.HasMotive(CommodityKind.RoleWildHorse), ownHas = own.Motives.HasMotive(CommodityKind.RoleWildHorse);
            InteractionDefinition graze = (InteractionDefinition)Sim.HorseGrazeAutonomy.Singleton;
            wild.Motives.MaxEverything(); own.Motives.MaxEverything();
            wild.Motives.SetValue(CommodityKind.RoleWildHorse, 0f);  // where the game keeps it: it neither sinks nor fills
            wild.Motives.SetValue(CommodityKind.BeHorse, 100f); own.Motives.SetValue(CommodityKind.BeHorse, 100f);
            float w = PrqScore(wild, graze), o = PrqScore(own, graze);
            string[] names = { "garden plant", "picked tomato" };
            string foods = "", log = "";
            bool spared = true;
            for (int i = 0; i < 2; i++)
            {
                InteractionObjectPair eat = PrqEatOf(i);
                if (eat == null) return "the " + names[i] + " is gone or does not offer to be eaten; verdict: SETUP";
                PrqBeside(wild, sPrqThings[i]);
                if (born && !wild.Motives.HasMotive(CommodityKind.RoleWildHorse)) wild.Motives.CreateMotive(CommodityKind.RoleWildHorse);  // taken away below for the first of the two
                InteractionTestResult may = PrqAllows(eat, wild);
                float[] with = PrqFoodScores(wild, eat);
                wild.Motives.RemoveMotive(CommodityKind.RoleWildHorse);  // as without the fix
                float[] bare = PrqFoodScores(wild, eat);
                if (with == null || bare == null) return "the game's clock stands still; verdict: SETUP";
                // The need would add 12 or more to either score, when it still counted for food.
                bool eats = bare[1] > 1f, same = Math.Abs(with[0] - bare[0]) <= 0.01f && Math.Abs(with[1] - bare[1]) <= 1f;
                if (!same) spared = false;
                foods += "; " + names[i] + " wanted as without the need " + (same ? eats && (may == InteractionTestResult.Pass || may == InteractionTestResult.PassWithoutCustomTest) ? "True" : "not tested (hungry horse wants it " + eats + ", the game's test says " + may + ")" : "False");
                log += "; " + names[i] + " " + PrqN(wild.GetDistanceToObject(sPrqThings[i])) + " m away, at ease " + PrqN(with[0]) + ", without the need " + PrqN(bare[0]) + ", hungry " + PrqN(with[1]) + ", without " + PrqN(bare[1]);
            }
            PrqWild(wild);
            bool again = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            bool left = PetPoolManager.RemovePet(PetPoolType.WildHorse, wd);  // as the adoption does
            bool after = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            me.Household.Add(wd);
            bool family = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);
            me.Household.Remove(wd);
            bool rejoined = PrqPool(wd), joined = wild.Motives.HasMotive(CommodityKind.RoleWildHorse);  // in the world already, as a ghost brought back to life
            DiagLine("wildgraze scores: at ease the wild horse wants to graze " + PrqN(w) + ", the family's " + PrqN(o)
                + log);
            if (!rejoined) return "the horse could not join the pool a second time; verdict: SETUP";
            bool more = w > 10f && w > o * 5f, on = ShortcutOn("wildgraze");
            int[] c = PatchCounters();
            return "a wild horse has its own need " + born + ", given to one that is there already " + again + ", at ease it wants to graze much more than the family's horse " + more + "; the family's horse has the need "
                + ownHas + "; adopted (" + left + "): still has it " + (after || family) + "; joins the pool again (" + rejoined + "): has it " + joined + foods + "; verdict: "
                + (c[kPrqWild + 2] != 0 || ownHas || !left || after || family || !spared ? "WRONG" : !on && !born && !again && !joined && !more && c[kPrqWild] > 0 ? "BROKEN" : on && born && again && joined && more && c[kPrqWild + 1] > 0 ? "FIXED" : "WRONG");
        }

        public static object WildGrazeCheck(string what) { return PrqCheck("wildgraze", what, kPrqWild, PrqWildStep); }
    }
}
