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
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of PetLove.cs (docs/12788). "make" makes the test Sims and, for the time of the test, puts them into the played family (a pet greets at its own home only).
    // "force" and the others run in a task of their own; ask again until the answer is there. Nothing of our own classes and no enumerator is kept in a local over a wait.
    // petcompany: the scoring function in the game's tuning is asked as a search does; then real follow orders, the player's and the pet's own, for a woman who stays where she is.
    // petwelcome: the woman stands off her lot and gets the game's order GoHome. SIMULATED: the sleep of the cat (the flag), and the walk out to the road (she is put there).
    public static partial class Fixes
    {
        delegate string PlvStep();

        static readonly List<SimDescription> sPlvMade = new List<SimDescription>();
        static string sPlvSaid = "", sPlvAskedFor = "";
        static bool sPlvBusy;
        static readonly MethodInfo sPlvWay = typeof(Sim.PetGreetSim).GetMethod("GetRouteToTarget", kInstAll);
        static readonly FieldInfo sPlvSleep = typeof(Sim).GetField("mIsSleeping", kInstAll);

        static bool sPlvDogGreets, sPlvDogGlad, sPlvPipGreets, sPlvPipGlad, sPlvCatCalled, sPlvWhinnies, sPlvIn;  // what the watch saw
        static string sPlvLater = "", sPlvTrail = "", sPlvTrailLast = "", sPlvStart = "";  // what the dog was doing, and why its own order did not begin
        static long sPlvTrailAt;
        static int sPlvCame;                                              // arrivals the fix had counted before this one
        static bool sPlvArrived, sPlvTalked, sPlvTalkThen, sPlvTalkAll;  // the dog outdoors: was it spoken to at the look before, when she arrived, and in all looks with her indoors
        static bool sPlvDogFree, sPlvPipFree, sPlvDogNoted, sPlvPipNoted;  // when she arrived: free, and noted as having greeted her
        static string sPlvGladAt = "", sPlvWatched = "";  // where the dog stood when its joy was over, and how long the watch was

        public static object PetCompanyCheck(string what) { return PlvCheck("petcompany", what, kPlvCompany, PlvCompanyMake, PlvCompanyForce); }
        public static object PetWelcomeCheck(string what) { return PlvCheck("petwelcome", what, kPlvWelcome, PlvWelcomeMake, PlvWelcomeForce); }

        static object PlvCheck(string sw, string what, int slot, PlvStep make, PlvStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sPlvBusy) return head + "running";
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            if (what != "make" && what != "force" && what != "clean") return head + "unknown word";
            if (sPlvSaid.Length > 0 && sPlvAskedFor == key) return head + sPlvSaid;
            sPlvBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { PlvDo(head, key, what, slot, make, force); }
                finally { sPlvBusy = false; }
            }));
            return head + "running";
        }

        static void PlvDo(string head, string key, string what, int slot, PlvStep make, PlvStep force)
        {
            string r;
            try
            {
                if (what == "force") for (int i = 0; i < 8; i++) PatchCounters()[slot + i] = 0;
                r = what == "make" ? make() : what == "clean" ? PlvClean() : force();
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            sPlvSaid = r; sPlvAskedFor = key;
            DiagLine(head + r);
        }

        // ---- the test Sims ---------------------------------------------------------------------------------------------------

        static Sim PlvSim(int i) { return i < sPlvMade.Count ? sPlvMade[i].CreatedSim : null; }

        static string PlvJoin(SimDescription d, string name, TraitNames trait)
        {
            if (d == null) return name + " was not made";
            d.FirstName = name;
            d.LastName = "Plvlove";
            if (trait != TraitNames.Unknown)
            {
                d.TraitManager.RemoveAllElements();
                d.TraitManager.AddElement(trait);
                if (!d.TraitManager.HasElement(trait)) return name + " did not take the trait";
            }
            Sim.ActiveActor.Household.Add(d);
            sPlvMade.Add(d);
            Sim s = d.Instantiate(Sim.ActiveActor.Household.LotHome.EntryPoint());
            if (s == null) return name + " was not placed";
            s.Autonomy.IncrementAutonomyDisabled();
            return PlvOntoLot(s) ? "" : "no free place outdoors on the lot, away from doors, for " + name;
        }

        static bool PlvByDoor(Vector3 at, float near) { return Sims3.Gameplay.Queries.GetObjects<Door>(at, near).Length > 0; }

        // A free place outdoors on the lot itself and not by a door (no pet lies down there): from the outer side of the front door away from the house, straight or to the sides; without a door from the mailbox to the middle.
        static bool PlvOntoLot(Sim s) { return PlvOntoLot(s, null, 0f); }

        // stairs: this far from every end of a staircase too. dog: also away from that dog and from its way to the stairs and the front door.
        static bool PlvOntoLot(Sim s, Sim dog, float stairs)
        {
            List<Vector3> ends = stairs > 0f ? PlvStairEnds(s.LotHome) : new List<Vector3>();
            Vector3 from = s.LotHome.EntryPoint(), at, facing;
            Door door = s.LotHome.FindFrontDoor();
            Vector3 away = door != null ? from - door.Position : s.LotHome.GetCenterPosition() - from;
            away.y = 0f;
            away = away.Normalize();
            for (int i = 0; i < 120; i++)
            {
                float turn = new float[] { 0f, 0.8f, -0.8f, 1.5f, -1.5f, 2.3f, -2.3f, 3.1f }[i % 8], far = 1.5f * (1 + i / 8), cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
                Vector3 near = from + new Vector3(away.x * cos + away.z * sin, 0f, away.z * cos - away.x * sin) * far;
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (LotManager.GetLotAtPoint(near) != s.LotHome) continue;
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) || !World.IsPositionOutside(at) || World.GetRoomId(at) != 0 || LotManager.GetLotAtPoint(at) != s.LotHome || PlvByDoor(at, 3f) || PlvNearEnd(ends, at, stairs)) continue;
                if (dog != null && (PlvFlat(at, dog.Position) < kPlvApart || PlvFlat(at, from) > kPlvHorseFar - 5f || PlvInWay(at, dog.Position, ends, door != null ? door.Position : from))) continue;
                s.SetPosition(at);
                return true;
            }
            return false;
        }

        const float kPlvStairs = 4f, kPlvFoot = 1.5f, kPlvApart = 6f, kPlvWayFree = 3f;  // metres: pets are put this far from stairs; "stands at the stairs"; the horse from the dog, and from its way

        static float PlvFlat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return (a - b).Length(); }

        // Both ends of every lane of all stairs of the lot.
        static List<Vector3> PlvStairEnds(Lot lot)
        {
            List<Vector3> ends = new List<Vector3>();
            foreach (Stairs st in lot.GetObjects<Stairs>()) foreach (Slot slot in st.GetRoutingSlots()) ends.Add(st.GetPositionOfSlot(slot));
            return ends;
        }

        static bool PlvNearEnd(List<Vector3> ends, Vector3 at, float near)
        {
            foreach (Vector3 e in ends) if (Math.Abs(e.y - at.y) < 1.5f && PlvFlat(e, at) < near) return true;
            return false;
        }

        // How far is p from the straight line a to b?
        static float PlvOffLine(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0f;
            Vector3 d = b - a;
            float len = d.LengthSqr(), t = len < 0.01f ? 0f : ((p.x - a.x) * d.x + (p.z - a.z) * d.z) / len;
            return (p - (a + d * Math.Max(0f, Math.Min(1f, t)))).Length();
        }

        // Dog, foot of the stairs nearest to the door (at the dog's height), door.
        static bool PlvInWay(Vector3 at, Vector3 dog, List<Vector3> ends, Vector3 door)
        {
            Vector3 foot = door;
            float best = 8f;
            foreach (Vector3 e in ends) if (Math.Abs(e.y - dog.y) < 0.5f && PlvFlat(e, door) < best) { best = PlvFlat(e, door); foot = e; }
            return PlvOffLine(at, dog, foot) < kPlvWayFree || PlvOffLine(at, foot, door) < kPlvWayFree;
        }

        // Who stands at an end of the stairs: people and animals, or animals only.
        static string PlvAtStairs(Lot lot, Sim but, bool animals)
        {
            string r = "";
            List<Vector3> ends = PlvStairEnds(lot);
            foreach (Sim s in lot.GetSims()) if (s != but && (s.IsPet || !animals) && PlvNearEnd(ends, s.Position, kPlvFoot)) r += (r == "" ? "" : ", ") + s.FirstName;
            return r;
        }

        static string PlvAt(Sim s) { return s.Position.x.ToString("0.0") + "," + s.Position.z.ToString("0.0"); }

        // Somebody talks or is about to talk to this pet.
        static bool PlvTalk(Sim pet)
        {
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (i is SocialInteractionB) return true;
            return false;
        }

        static string PlvStart()
        {
            string old = PlvClean();
            if (old.IndexOf("failed:", StringComparison.Ordinal) >= 0) return "earlier things " + old;
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets";
            if (sPlvAsked == null || sPlvReaction == null || sPlvSleep == null) return "a field of the game was not found";
            return Sim.ActiveActor == null || Sim.ActiveActor.Household.LotHome == null ? "no played family with a home" : "";
        }

        static SimDescription PlvWoman() { return Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue); }
        static SimDescription PlvPet(CASAgeGenderFlags kind) { return GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, kind); }

        static string PlvLike(int pet, int person, float liking)
        {
            Relationship r = Relationship.Get(sPlvMade[person], sPlvMade[pet], true);
            if (r == null) return "no relationship";
            r.LTR.SetLiking(liking);
            return r.CurrentLTRLiking == liking ? "" : "the liking is " + r.CurrentLTRLiking + " and not " + liking;
        }

        static string PlvCompanyMake()
        {
            string bad = PlvStart();
            if (bad == "") bad = PlvJoin(PlvWoman(), "Ada", TraitNames.Unknown);
            if (bad == "") bad = PlvJoin(PlvWoman(), "Bea", TraitNames.Unknown);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.LittleDog), "Dot", TraitNames.PlayfulPet);
            if (bad == "") bad = PlvLike(2, 0, 80f);
            if (bad == "") bad = PlvLike(2, 1, 30f);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.LittleDog), "Rex", TraitNames.LoyalPet);
            if (bad == "") bad = PlvLike(3, 0, 80f);
            if (bad == "") bad = PlvLike(3, 1, 30f);
            return bad == "" ? "two women and two small dogs in the played family; ready True" : bad + "; ready False";
        }

        static string PlvWelcomeMake()
        {
            string bad = PlvStart();
            if (bad == "") bad = PlvJoin(PlvWoman(), "Ada", TraitNames.Unknown);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.LittleDog), "Dot", TraitNames.FriendlyPet);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.Cat), "Kit", TraitNames.FriendlyPet);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.Horse), "Hob", TraitNames.Unknown);
            if (bad == "") bad = PlvJoin(PlvPet(CASAgeGenderFlags.LittleDog), "Pip", TraitNames.FriendlyPet);
            for (int i = 1; i < 5 && bad == ""; i++) bad = PlvLike(i, 0, 80f);
            return bad == "" ? "a woman, two small dogs, a cat and a horse in the played family; ready True" : bad + "; ready False";
        }

        static string PlvClean()
        {
            string bad = "";
            int n = sPlvMade.Count;
            foreach (SimDescription d in sPlvMade)
                try
                {
                    Sim s = d.CreatedSim;
                    PlvForget(d.SimDescriptionId);
                    if (d.Household != null) d.Household.Remove(d);
                    MovedSims().Remove(d.FullName);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sPlvMade.Clear();
            return "cleaned " + n + " test Sims" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        static void PlvForget(ulong id)
        {
            sPlvFollows.Remove(id);
            sPlvFavourite.Remove(id);
            PlvForgetIn(sPlvFailed, id);
            PlvForgetIn(sPlvGreeted, id);
            for (int i = sPlvWaits.Count - 1; i >= 0; i--) if (sPlvWaits[i].Me == null || sPlvWaits[i].Me.SimDescription == null || sPlvWaits[i].Me.SimDescription.SimDescriptionId == id) sPlvWaits.RemoveAt(i);
        }

        static void PlvForgetIn(Dictionary<string, long> notes, ulong id)
        {
            List<string> keys = new List<string>(notes.Keys);
            string a = id + "|", b = "|" + id;
            foreach (string k in keys) if (k.StartsWith(a, StringComparison.Ordinal) || k.EndsWith(b, StringComparison.Ordinal)) notes.Remove(k);
        }

        static void PlvPass(float minutes)
        {
            long until = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            for (int i = 0; i < 30000 && SimClock.CurrentTicks < until; i++) Simulator.Sleep(0u);
        }

        // A fenced yard is outdoors but has a room number, and the game greets from there by itself: outdoors here means room 0, indoors a room under a roof.
        static bool PlvUnder(Sim s) { return s.RoomId != 0 && !s.IsOutside; }

        // The game notes the room a moment after SetPosition. Waits for it and answers whether the Sim is indoors (or outdoors) as asked.
        static bool PlvRoomIs(Sim s, bool indoors)
        {
            PlvPass(0.1f);
            for (int k = 0; k < 20 && !(indoors ? PlvUnder(s) : s.RoomId == 0); k++) PlvPass(0.1f);
            return indoors ? PlvUnder(s) : s.RoomId == 0;
        }

        // "" or why this test Sim is not ready. Takes its orders away and waits until they are gone. Asked again each time: PetGreetSim asks before
        // the joy only about the person, not about the pet. So a greeting without a door, like ours, whose pet is cancelled after the route plan, on the walk too, still goes on
        // to the joy and orders the follow. One round does not reach that.
        static string PlvCalm(int who, bool atHome)
        {
            Sim s = PlvSim(who);
            if (s == null) return "no test Sim " + who + " (make first)";
            s.InteractionQueue.CancelAllInteractions();
            for (int i = 0; i < 40 && s.InteractionQueue.Count > 0; i++)
            {
                PlvPass(0.25f);
                s.InteractionQueue.CancelAllInteractions();
            }
            if (s.InteractionQueue.Count > 0) return s.FirstName + " has orders that do not end, the first " + s.InteractionQueue.GetHeadInteraction().GetType().Name;
            return atHome && s.LotCurrent != s.LotHome ? s.FirstName + " is not on the home lot" : "";
        }

        static string PlvWorth(float v) { return v == 0f ? "" : v == float.MaxValue ? " top" : " " + v.ToString("0.0"); }

        // What a test Sim has to do now, for the answer: its orders (a = autonomous, p = not, the level, and its value when there is one), whether it walks, and its posture.
        static string PlvDoing(Sim s)
        {
            string r = "";
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null) r += (r == "" ? "" : ", ") + i.GetType().Name + (i.Autonomous ? " a " : " p ") + i.GetPriority().Level + PlvWorth(i.GetPriority().Value);
            return (r == "" ? "no order" : r) + (s.CurrentInteraction == null ? "" : ", running") + (s.IsRouting ? ", walking" : "") + (s.IsSleeping ? ", asleep" : "") + ", " + (s.Posture == null ? "no posture" : s.Posture.GetType().Name) + ", room " + s.RoomId;
        }

        // The game's own test of an order, by name.
        static string PlvTest(InteractionInstance order)
        {
            InteractionInstanceParameters p = order.GetInteractionParameters();
            GreyedOutTooltipCallback no = null;
            return order.InteractionDefinition.Test(ref p, ref no).ToString();
        }

        // Could the dog's greeting begin now? What the queue asks (the test, as a pet's own idea and as the game's order), the room, and the route PetGreetSim plans.
        static string PlvCould(Sim dog, Sim ada)
        {
            InteractionInstance order = PlvGreetOrder(dog, ada, true);
            string r = "she counts as inside " + PlvInside(ada) + ", dog free " + PlvFree(dog) + ", test " + PlvTest(order) + ", as no idea of its own " + PlvTest(PlvGreetOrder(dog, ada, false))
                + ", allowed in room " + ada.RoomId + " " + dog.IsAllowedInRoom(ada.LotHome.LotId, ada.RoomId);
            if (sPlvWay == null) return r + ", route not found in the game";
            try { return r + ", route " + ((Route)sPlvWay.Invoke(order, null)).Plan().mType; }
            catch (ResetException) { throw; }
            catch (Exception e) { return r + ", route error " + e.GetType().Name + " " + e.Message; }
        }

        static void PlvTrail(Sim dog, long began)
        {
            string now = PlvDoing(dog) + (PlvFree(dog) ? ", free" : ", not free"), at = dog.IsRouting && dog.LotHome != null ? PlvAtStairs(dog.LotHome, dog, false) : "";
            if (at != "") now += ", at the stairs: " + at;
            bool again = dog.IsRouting && PlvSince(sPlvTrailAt, TimeUnit.Minutes) >= 2f;  // a long walk: where is it?
            if ((now == sPlvTrailLast && !again) || sPlvTrail.Length > (sPlvIn ? 2000 : 700)) return;
            string what = now == sPlvTrailLast ? "the same" : now;
            sPlvTrailLast = now;
            sPlvTrailAt = SimClock.CurrentTicks;
            Sim ada = PlvSim(0), horse = PlvSim(3);
            sPlvTrail += " [" + PlvSince(began, TimeUnit.Minutes).ToString("0.0") + " min: " + what + ", at " + PlvAt(dog) + (horse == null ? "" : ", horse " + PlvAt(horse)) + (ada == null ? "" : ", " + dog.GetDistanceToObject(ada).ToString("0.0") + " m from her") + (dog.ExitReason == ExitReason.None ? "" : ", exit " + dog.ExitReason) + "]";
        }

        static void PlvFill(Sim s, CommodityKind k, float v) { if (s.Motives.HasMotive(k)) s.Motives.SetValue(k, v); }

        static void PlvNeeds(Sim s, float hunger)
        {
            PlvFill(s, CommodityKind.Hunger, hunger);
            PlvFill(s, CommodityKind.Energy, 80f);
            PlvFill(s, CommodityKind.Bladder, 80f);
            PlvFill(s, CommodityKind.Fun, 0f);
            PlvFill(s, CommodityKind.Social, 0f);
        }

        // ---- petcompany ------------------------------------------------------------------------------------------------------

        static InteractionDefinition PlvFollowDef() { return (InteractionDefinition)sPlvAround.GetField("FollowSimSingleton", kStaticAll).GetValue(null); }

        static InteractionInstance PlvFollowOrder(Sim dog, Sim who, bool own)
        {
            return PlvFollowDef().CreateInstance(who, dog, new InteractionPriority(own ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), own, true);
        }

        // What a search asks: the function in the tuning of this order, and the game's whole score for it.
        static float PlvAskScore(Sim dog, Sim who)
        {
            ScoringFunctionDelegate f = PlvFollowOrder(dog, who, true).InteractionObjectPair.Tuning.ScoringFunction;
            return f == null ? 1f : f(dog, PlvFollowOrder(dog, who, true).InteractionObjectPair);
        }
        static float PlvAskTotal(Sim dog, Sim who) { return dog.Autonomy.CalculateScoreForObjectInteraction(PlvFollowOrder(dog, who, true).InteractionObjectPair); }

        // The woman to a place outdoors away from doors (answering the dog may have led her into the house), and the dog beside her, on whichever side is free.
        static string PlvBeside(Sim dog, Sim who)
        {
            if (!PlvOntoLot(who)) return "no free place outdoors on the lot, away from doors, for the woman";
            if (!PlvRoomIs(who, false)) return "the woman is not outdoors";
            Vector3 at, facing, ahead = who.ForwardVector;
            for (int i = 0; i < 4; i++, ahead = new Vector3(ahead.z, 0f, -ahead.x))
            {
                if (!GlobalFunctions.FindGoodLocation(dog, new World.FindGoodLocationParams(who.Position + ahead * 1.4f), out at, out facing)) continue;
                if ((at - who.Position).Length() > 4f || LotManager.GetLotAtPoint(at) != who.LotHome || World.GetRoomId(at) != World.GetRoomId(who.Position) || PlvByDoor(at, 3f)) continue;
                dog.SetPosition(at);
                return PlvRoomIs(dog, false) ? "" : "the dog is not outdoors";
            }
            return "no free place beside the woman, away from doors";
        }

        // Gives the order and waits until its loop has run for the first time. Answers its length in minutes, or -99 when it did not run.
        static float PlvLength(Sim dog, Sim who, bool own)
        {
            InteractionInstance order = PlvFollowOrder(dog, who, own);
            sPlvStart = "before: dog " + PlvDoing(dog) + "; woman " + PlvDoing(who) + "; test " + PlvTest(order);
            if (!dog.InteractionQueue.AddNext(order)) { sPlvStart += "; refused"; return -99f; }
            for (int i = 0; i < 50 && dog.CurrentInteraction != order; i++)
            {
                PlvPass(0.1f);
                if (!dog.InteractionQueue.HasInteraction(order)) { sPlvStart += "; dropped or over after " + (i + 1) + " looks, test " + PlvTest(order) + ", dog " + PlvDoing(dog) + ", woman " + PlvDoing(who); return -99f; }
            }
            if (dog.CurrentInteraction != order) { sPlvStart += "; still waiting after 5 minutes, dog " + PlvDoing(dog); return -99f; }
            PlvPass(3f);
            return ((Sim.PetFollow)order).mTimeToFollowInMinutes;
        }

        // Would a hungry dog beg again ten minutes after the first time? The game's own formula. "no first time" when it did not beg at all.
        static string PlvBegs(Sim dog, Sim who)
        {
            InteractionInstance order = PlvFollowOrder(dog, who, true);
            if (!dog.InteractionQueue.AddNext(order)) return "no order";
            for (int i = 0; i < 40 && (long)sPlvAsked.GetValue(order) < 0L; i++) PlvPass(0.25f);
            if ((long)sPlvAsked.GetValue(order) < 0L) return "no first time";
            // The fix moves the note only when the round with its sounds and movements is over. Without the fix nobody moves it, so two minutes are enough.
            long first = (long)sPlvAsked.GetValue(order);
            int polls = ShortcutOn("petcompany") ? 60 : 8;
            for (int i = 0; i < polls && first <= SimClock.CurrentTicks && (long)sPlvAsked.GetValue(order) == first && dog.CurrentInteraction == order; i++) PlvPass(0.25f);
            return (SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime((long)sPlvAsked.GetValue(order))) + 10f > 10f).ToString();
        }

        static bool PlvLies(Sim dog, Sim who) { return dog.Posture is PetSurfacePosture && dog.GetDistanceToObject(who) <= 4f; }

        static string PlvCompanyForce()
        {
            string not = PlvCalm(0, true);
            if (not == "") not = PlvCalm(1, true);
            if (not == "") not = PlvCalm(2, true);
            if (not == "") not = PlvCalm(3, true);
            if (not == "") not = PlvBeside(PlvSim(2), PlvSim(0));
            if (not != "") return not + "; verdict: SETUP";
            Sim ada = PlvSim(0), bea = PlvSim(1), dog = PlvSim(2), rex = PlvSim(3);
            PlvForget(dog.SimDescription.SimDescriptionId);
            PlvForget(rex.SimDescription.SimDescriptionId);
            PlvNeeds(dog, 60f);
            PlvNeeds(rex, 60f);
            float loyalFirst = PlvAskScore(rex, ada), loyalSecond = PlvAskScore(rex, bea);
            float favourite = PlvAskScore(dog, ada), second = PlvAskScore(dog, bea), allFavourite = PlvAskTotal(dog, ada), allSecond = PlvAskTotal(dog, bea);
            float player = PlvLength(dog, ada, false);
            not = PlvCalm(2, true);
            if (not != "") return not + "; verdict: SETUP";

            PlvForget(dog.SimDescription.SimDescriptionId);
            PlvNeeds(dog, -60f);
            string begs = PlvBegs(dog, ada);
            not = PlvCalm(0, true);
            if (not == "") not = PlvCalm(2, true);
            if (not == "") not = PlvBeside(dog, ada);
            // Being put there can give either of them something to do. The watch starts only when both have nothing left.
            string left = PlvDoing(dog) + " and " + PlvDoing(ada);
            if (not == "") { PlvPass(1f); left += ", a minute later " + PlvDoing(dog) + " and " + PlvDoing(ada); not = PlvCalm(0, true); }
            if (not == "") not = PlvCalm(2, true);
            for (int i = 0; i < 40 && (ada.IsRouting || dog.IsRouting); i++) PlvPass(0.25f);
            if (not == "" && (ada.IsRouting || dog.IsRouting)) not = "the woman or the dog does not stop walking";
            if (not == "" && PlvByDoor(dog.Position, kPlvDoor)) not = "a door is within " + kPlvDoor + " m of the dog";
            if (not != "") return not + "; verdict: SETUP";

            PlvForget(dog.SimDescription.SimDescriptionId);
            PlvNeeds(dog, 60f);
            Vector3 stood = ada.Position;
            int lays = PatchCounters()[kPlvCompany + 4];
            long began = SimClock.CurrentTicks;
            float own = PlvLength(dog, ada, true);
            string start = sPlvStart;
            bool follows = true, lies = false;
            for (int i = 0; i < 56 && !lies; i++)
            {
                PlvPass(0.25f);
                follows = sPlvAround.IsInstanceOfType(dog.CurrentInteraction);
                lies = PlvLies(dog, ada);
            }
            float took = SimClock.ElapsedTime(TimeUnit.Minutes, new DateAndTime(began)), moved = (ada.Position - stood).Length(), apart = dog.GetDistanceToObject(ada);
            float pause = PlvAskScore(dog, ada);
            string more = "; the game's whole score " + allFavourite + " and " + allSecond + ", watched " + took + " minutes, the woman moved " + moved + " m, apart " + apart + " m, lay-downs ordered " + (PatchCounters()[kPlvCompany + 4] - lays) + ", dog by a door " + PlvByDoor(dog.Position, kPlvDoor)
                + "; put beside her: " + left + "; its own order " + start;
            not = PlvCalm(2, false);
            string line = "score for the favourite " + favourite + ", for the second woman " + second + ", of a loyal dog " + loyalFirst + " and " + loyalSecond + "; the player's follow " + player + " minutes, the dog's own " + own + "; hungry, begs again after 10 minutes "
                + begs + "; the woman stays: still standing there " + follows + ", lies beside her " + lies + ", score for the next follow " + pause;
            bool ready = player > 0f && own > 0f && (begs == "True" || begs == "False") && moved < kPlvStay;
            bool off = favourite == second && loyalFirst == loyalSecond && own == player && begs == "True" && follows && !lies && pause == favourite;
            bool on = favourite == 2f && second == 1f && loyalFirst >= 2f && loyalSecond == 1f && player > own && own == kPlvFollow && begs == "False" && !follows && lies && pause == 0f;
            return line + "; verdict: " + (!ready ? "SETUP" : off ? "BROKEN" : on ? "FIXED" : "WRONG") + more + (not == "" ? "" : ", afterwards: " + not);
        }

        // ---- petwelcome ------------------------------------------------------------------------------------------------------

        // The cat or the second dog to the inner side of the front door, if there is a free place.
        static string PlvPetIn(Sim cat)
        {
            Door door = cat.LotHome.GetFrontDoor(eFrontDoorType.kFrontDoorTypeDefault);
            if (door == null) return "the home has no front door";
            Slot slot = Sim.PetGreetSim.GetInsideSlotForDoor(door);
            if (slot == Slot.None) return "the front door has no inner side";
            int room = door.GetRoomIdOfSlot(slot);
            Vector3 at, facing, inner = door.GetPositionOfSlot(slot), step = (inner - door.Position).Normalize();
            for (int i = 1; i < 8; i++)
            {
                World.FindGoodLocationParams p = new World.FindGoodLocationParams(inner + step * (0.5f * i));
                p.RequiredRoomID = room;
                if (!GlobalFunctions.FindGoodLocation(cat, p, out at, out facing)) continue;
                cat.SetPosition(at);
                if (PlvRoomIs(cat, true)) return "";
            }
            return "no free place indoors for " + cat.FirstName;
        }

        // The woman to a free place off her lot and on no other lot, from the mailbox (or else the front door) outwards.
        static string PlvOut(Sim s)
        {
            Mailbox box = s.LotHome.FindMailbox();
            Vector3 entry = box != null ? box.Position : s.LotHome.EntryPoint(), away = entry - s.LotHome.GetCenterPosition(), at, facing;
            away.y = 0f;
            away = away.Normalize();
            for (int i = 1; i < 64; i++)  // longer than the diagonal of the biggest lot
            {
                Vector3 near = entry + away * (1.5f * i);
                near.y = World.GetTerrainHeight(near.x, near.z);
                if (!PlvRoad(near)) continue;
                if (!GlobalFunctions.FindGoodLocation(s, new World.FindGoodLocationParams(near), out at, out facing) || !PlvRoad(at)) continue;
                s.SetPosition(at);
                for (int k = 0; k < 20 && (s.LotCurrent == s.LotHome || s.RoomId != 0); k++) PlvPass(0.25f);
                if (s.LotCurrent != s.LotHome) return "";
            }
            return "no free place off the lot for the woman";
        }

        static bool PlvRoad(Vector3 at)
        {
            Lot lot = LotManager.GetLotAtPoint(at);
            return lot == null || lot.IsWorldLot;
        }

        static void PlvWatch(Sim ada, Sim dog, Sim cat, Sim horse, Sim pip)
        {
            foreach (InteractionInstance i in dog.InteractionQueue.InteractionList)
            {
                if (i == null || i.Target != ada) continue;
                if (i is Sim.PetGreetSim) sPlvDogGreets = true;
                if (i.GetType() == typeof(Sim.PetFollow)) sPlvDogGlad = true;  // the game orders it right after the joy and only then
            }
            foreach (InteractionInstance i in pip.InteractionQueue.InteractionList)
            {
                if (i == null || i.Target != ada) continue;
                if (i is Sim.PetGreetSim) sPlvPipGreets = true;
                if (i.GetType() == typeof(Sim.PetFollow)) sPlvPipGlad = true;
            }
            foreach (InteractionInstance i in cat.InteractionQueue.InteractionList) if (i is Sim.PetGreetSim && i.Target == ada) sPlvCatCalled = true;
            foreach (InteractionInstance i in horse.InteractionQueue.InteractionList) if (i is Sim.HorseWinny) sPlvWhinnies = true;
            sPlvIn |= ada.LotCurrent == ada.LotHome && PlvUnder(ada);
            bool talk = PlvTalk(dog);
            // The fix chooses who may greet once, when she comes onto the lot.
            if (!sPlvArrived && PatchCounters()[kPlvWelcome + 5] != sPlvCame)
            {
                sPlvArrived = true;
                sPlvTalkThen = talk && sPlvTalked;
                sPlvDogFree = PlvFree(dog); sPlvPipFree = PlvFree(pip);
                sPlvDogNoted = PlvGreetedLately(dog, ada); sPlvPipNoted = PlvGreetedLately(pip, ada);
            }
            sPlvTalked = talk;
            if (sPlvIn && !talk) sPlvTalkAll = false;
        }

        // A greeting under way, or one the fix will ask for again at its next look.
        static bool PlvPending(Sim pet, Sim ada)
        {
            if (PlvGreetingOf(pet, ada) != null) return true;
            foreach (PlvWait w in sPlvWaits)
            {
                if (w.Me != ada) continue;
                if (w.Pets.Contains(pet)) return true;
                foreach (PlvGreeting g in w.Sent) if (g.Pet == pet && g.Ours && !g.Joy) return true;
            }
            return false;
        }

        // She stands on the road and gets the game's order to go home. Watches until everything was seen, or for some minutes after she is indoors. At the first arrival a greeting
        // that is still under way then, or is asked for again, is watched to its end (30 minutes more at most): the walk alone can take a quarter of an hour, and the joy comes after it.
        static string PlvHome(float after, bool first)
        {
            Sim ada = PlvSim(0), dog = PlvSim(1), cat = PlvSim(2), horse = PlvSim(3), pip = PlvSim(4);
            sPlvDogGreets = sPlvDogGlad = sPlvPipGreets = sPlvPipGlad = sPlvCatCalled = sPlvWhinnies = sPlvIn = false;
            sPlvArrived = sPlvTalked = sPlvTalkThen = sPlvDogFree = sPlvPipFree = sPlvDogNoted = sPlvPipNoted = false;
            sPlvTalkAll = true;
            sPlvGladAt = sPlvWatched = "";
            string not = PlvCalm(0, false);
            if (not == "") not = PlvOut(ada);
            if (not != "") return not;
            sPlvSleep.SetValue(cat, true);
            // The people of the home may have begun to talk to a dog meanwhile.
            for (int i = 0; i < 10 && not == "" && !(PlvFree(dog) && PlvFree(pip)); i++)
            {
                not = PlvCalm(1, true);
                if (not == "") not = PlvCalm(4, true);
                PlvPass(0.2f);
            }
            if (not != "") return not;
            if (!PlvFree(dog)) return "the dog outdoors is not free before she comes home: " + PlvDoing(dog);
            if (!PlvFree(pip)) return "the dog indoors is not free before she comes home: " + PlvDoing(pip);
            sPlvCame = PatchCounters()[kPlvWelcome + 5];
            if (!ada.InteractionQueue.Add(GoHome.Singleton.CreateInstance(ada.LotHome, ada, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) return "the order to go home was refused";
            float since = 0f;
            long began = SimClock.CurrentTicks, cameIn = 0;
            bool wasIn = false;
            while ((sPlvIn || PlvSince(began, TimeUnit.Minutes) < 40f) && !(sPlvIn && sPlvDogGlad && sPlvPipGlad && sPlvWhinnies))
            {
                if (since >= after && !(first && since < after + 30f && (PlvPending(dog, ada) || PlvPending(pip, ada)))) break;
                PlvPass(0.1f);
                PlvWatch(ada, dog, cat, horse, pip);
                PlvTrail(dog, began);
                if (sPlvIn && !wasIn) { wasIn = true; cameIn = SimClock.CurrentTicks; sPlvTrail += " [" + PlvSince(began, TimeUnit.Minutes).ToString("0.0") + " min: she is indoors; " + PlvCould(dog, ada) + "]"; PlvWatch(ada, dog, cat, horse, pip); }
                if (sPlvDogGlad && sPlvGladAt == "") sPlvGladAt = PlvSince(began, TimeUnit.Minutes).ToString("0.0") + " min, " + dog.GetDistanceToObject(ada).ToString("0.0") + " m from her, rooms " + dog.RoomId + " and " + ada.RoomId;
                if (sPlvIn) since = PlvSince(cameIn, TimeUnit.Minutes);  // by the clock: a pass is not exactly 0.1 minutes
            }
            sPlvWatched = PlvSince(began, TimeUnit.Minutes).ToString("0.0") + " min, she was indoors for " + since.ToString("0.0");
            return sPlvIn ? "" : "the woman did not get into the house in 40 minutes, now in room " + ada.RoomId + (ada.LotCurrent == ada.LotHome ? " at home" : " elsewhere");
        }

        static string PlvWelcomeForce()
        {
            string not = "";
            for (int i = 0; i < 5 && not == ""; i++) not = PlvCalm(i, i > 0);
            if (not != "") return not + "; verdict: SETUP";
            Sim dog = PlvSim(1), cat = PlvSim(2), horse = PlvSim(3), pip = PlvSim(4);
            for (int i = 0; i < 5; i++) PlvForget(sPlvMade[i].SimDescriptionId);
            for (int i = 1; i < 5; i++) PlvNeeds(PlvSim(i), 60f);
            PlvFill(horse, CommodityKind.HorseWinnied, -50f);
            if (!PlvOntoLot(dog, null, kPlvStairs)) return "no free place outdoors for the dog, away from doors and stairs; verdict: SETUP";
            if (!PlvOntoLot(horse, dog, kPlvStairs)) return "no free place outdoors for the horse, away from doors, stairs and the way of the dog at " + PlvAt(dog) + "; verdict: SETUP";
            not = PlvPetIn(cat);
            if (not == "") not = PlvPetIn(pip);
            if (not == "" && (!PlvRoomIs(dog, false) || !PlvRoomIs(horse, false))) not = "the dog or the horse is not outdoors: dog at " + PlvAt(dog) + " in room " + dog.RoomId + ", horse at " + PlvAt(horse) + " in room " + horse.RoomId;
            // Being put somewhere can give a pet something to do, and the fix leaves a busy pet alone.
            if (not == "") PlvPass(1f);
            for (int i = 1; i < 5 && not == ""; i++) not = PlvCalm(i, true);
            if (not == "" && (!PlvRoomIs(dog, false) || !PlvRoomIs(horse, false) || !PlvRoomIs(cat, true) || !PlvRoomIs(pip, true))) not = "a pet left its place: dog in room " + dog.RoomId + ", horse " + horse.RoomId + ", cat " + cat.RoomId + ", second dog " + pip.RoomId;
            if (not == "")
            {
                string who = PlvAtStairs(dog.LotHome, null, true);
                if (who != "") not = "an animal stands at the stairs: " + who;
            }
            if (not != "") return not + "; verdict: SETUP";
            bool on = ShortcutOn("petwelcome");
            sPlvTrail = sPlvTrailLast = sPlvDrop = sPlvJoy = "";
            sPlvDrops = 0;
            try
            {
                not = PlvHome(on ? 15f : 4f, true);
                string failed = not == "" ? "" : "first time: " + not;
                // Somebody else's talk kept the dog from being asked at all: the fix leaves it alone then, so that says nothing about the greeting.
                if (on && failed == "" && !sPlvDogGreets && (sPlvTalkThen || sPlvTalkAll)) failed = "first time: the dog outdoors was busy with somebody's talk " + (sPlvTalkThen ? "when she came home" : "all the time she was indoors") + " and was never sent";
                bool greets = sPlvDogGreets, glad = sPlvDogGlad, called = sPlvCatCalled, whinnies = sPlvWhinnies, pipGreets = sPlvPipGreets, pipGlad = sPlvPipGlad;
                PlvSettleAll();
                int[] c = PatchCounters();
                int gaveUp = c[kPlvWelcome + 6], came = c[kPlvWelcome + 5];
                string joy = sPlvJoy;  // ours: on a home whose middle is in a room only the dog outdoors gets it, else the other one too
                bool beside = joy.IndexOf(dog.FirstName + " ", StringComparison.Ordinal) >= 0;
                string more = ", other pets of the home " + (PlvSim(0).LotHome.Household.Pets.Count - 4) + ", arrivals " + c[kPlvWelcome + 5] + ", pets left alone " + c[kPlvWelcome + 4] + ", greetings added " + c[kPlvWelcome + 1] + ", ended without joy and asked again " + c[kPlvWelcome + 7] + ", dropped before they began " + sPlvDrops + (sPlvDrop == "" ? "" : " (last: " + sPlvDrop + ")") + ", noted as greeted: outdoors " + PlvGreetedLately(dog, PlvSim(0)) + ", indoors " + PlvGreetedLately(pip, PlvSim(0))
                    + ", watched " + (sPlvWatched == "" ? "not at all" : sPlvWatched) + ", the outdoor dog had its joy behind it after " + (sPlvGladAt == "" ? "no time (not seen)" : sPlvGladAt) + ", the joy of ours began: " + (joy == "" ? "none" : joy) + "; the dog outdoors:" + sPlvTrail;
                sPlvTrail = sPlvTrailLast = "";
                sPlvLater = "not tried";
                if (on && failed == "")
                {
                    sPlvDogGreets = sPlvPipGreets = sPlvWhinnies = sPlvCatCalled = false;
                    not = PlvCalm(1, true);
                    if (not == "") not = PlvCalm(3, true);
                    if (not == "") not = PlvCalm(4, true);
                    if (not == "") not = PlvHome(4f, false);
                    PlvSettleAll();
                    if (not == "" && c[kPlvWelcome + 5] == came) not = "the fix was not told that she came home";
                    bool again = sPlvDogGreets || sPlvPipGreets || sPlvWhinnies || sPlvCatCalled;
                    // A busy dog is passed over before the six hours are asked. Then "nobody greeted" proves nothing.
                    if (not == "" && !again && !(sPlvDogFree && sPlvPipFree)) not = "the " + (sPlvDogFree ? "dog indoors" : "dog outdoors") + " was busy when she came home";
                    if (not != "") failed = "second time: " + not;
                    else sPlvLater = again.ToString();
                    more += "; the second time: " + (not == "" ? "" : "not finished, marks so far: ") + "arrivals " + (c[kPlvWelcome + 5] - came) + ", outdoors " + sPlvDogGreets + ", indoors " + sPlvPipGreets + ", horse " + sPlvWhinnies + ", cat " + sPlvCatCalled + ", when she came home the dog outdoors was free " + sPlvDogFree + " and noted " + sPlvDogNoted + ", the one indoors free " + sPlvPipFree + " and noted " + sPlvPipNoted + ", dropped " + sPlvDrops + " in all" + (sPlvDrop == "" ? "" : " (last: " + sPlvDrop + ")") + ", the dog outdoors:" + sPlvTrail;
                }
                string line = "she comes home: the dog outdoors greets her " + greets + " and is glad " + glad + ", the horse whinnies " + whinnies + ", the sleeping cat is called " + called
                    + "; she comes home again soon after: greeted " + sPlvLater;
                bool off = !greets && !glad && !whinnies && called;
                bool good = greets && glad && beside && pipGreets && pipGlad && whinnies && !called && sPlvLater == "False";
                return (failed == "" ? "" : failed + "; ") + line + "; verdict: " + (failed != "" ? "SETUP" : off ? "BROKEN" : good ? "FIXED" : "WRONG") + "; the dog awake indoors greets " + pipGreets + " and is glad " + pipGlad
                    + ", the middle of the lot is in room " + World.GetRoomId(PlvSim(0).LotHome.Position) + ", given up " + gaveUp + more;
            }
            finally { sPlvSleep.SetValue(cat, false); }
        }
    }
}
