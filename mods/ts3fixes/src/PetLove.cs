using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // petcompany, petwelcome (docs/12788), ON by default. Nothing new in a save, no tuning file changes, nobody is moved.
    // petcompany: a pet's own idea to follow somebody (PetFollowSimAround) lasts 60 minutes, fills nothing, is offered for everybody alike and ends with the pet standing there.
    //   Here: its favourite person first, 20 minutes (8 to 30 by trait), one begging per follow, a pause afterwards, and it lies down beside a person who stays in one place.
    //   Whom: InteractionTuning.ScoringFunction of that one order. How long and how it ends: PetFollow.LoopDelegate, for that one order and only when it is the pet's own idea.
    // petwelcome: RunPetGreetBehavior passes over every pet outdoors and calls up pets that sleep or eat. Here: whoever comes home to the played family is greeted by at most two pets
    //   that are free. Those the game leaves out are sent when the person is indoors, because PetGreetSim drops the joy before that. One horse near her whinnies.
    //   PetGreetSim asks the room of her order's target. For GoHome that is the lot, whose point is its middle on the ground: on a home with no room there, the game's own order always
    //   ends without joy while GoHome runs. There everybody waits until she is indoors.
    //   PetGreetSim asks before the joy only about the person. Stopped on its way, a pet would be glad where it stands, behind the wall. Ours is glad only beside her, else it is sent again.
    public static partial class Fixes
    {
        const int kPlvCompany = 126030;  // own follows of EA's length (off) / shaped (on) / errors / ended beside a person who stays / lay-downs ordered / begging held / failed walks noted / offers held back
        const int kPlvWelcome = 126040;  // greetings missed or given to a busy pet (off) / greetings added that began (on) / errors / whinnies / busy pets left alone / arrivals / given up: she did not get indoors, or no greeting came about in the looks after that / our greetings that ended without joy and are asked again
        const float kPlvFollow = 20f, kPlvFollowLong = 30f, kPlvFollowShort = 8f;  // minutes
        const float kPlvPause = 3f, kPlvPauseShort = 1f, kPlvFailedHours = 2f;     // hours
        const float kPlvStay = 1.5f, kPlvStayMinutes = 5f, kPlvBeside = 3f, kPlvDoor = 1.5f;
        const float kPlvNeed = -20f, kPlvHungry = -50f;
        const float kPlvGreetHours = 6f, kPlvHorseFar = 25f, kPlvHorseLiking = 50f, kPlvNear = 5f;  // kPlvNear: the greeting's route ends up to 4 m from her
        const int kPlvGreeters = 2, kPlvTries = 5, kPlvBusy = 15, kPlvLooks = 10, kPlvLooksAll = 40, kPlvLooksEnd = 180;  // kPlvTries: greetings of ours per pet that ended without joy; kPlvBusy: looks (one a minute) at a pet that is busy; kPlvLooks: looks while she is not on her way; kPlvLooksAll: after these nothing new is sent, one that runs is still watched; kPlvLooksEnd: over in any case
        const string kPlvRow = "Sims3.Gameplay.Actors.Sim+PetFollowSimAround+FollowSimDefinition";

        sealed class PlvFollow
        {
            public InteractionInstance Order, Reaction;
            public ulong Person;
            public Vector3 At;
            public int Room, Asks;
            public long Since, Last;
            public bool Begged, Failed;
        }

        sealed class PlvWait
        {
            public Sim Me;
            public readonly List<Sim> Pets = new List<Sim>();             // still to be asked
            public readonly List<PlvGreeting> Sent = new List<PlvGreeting>();  // ordered; the game's own until they begin, ours until they are over
            public readonly Dictionary<Sim, int> Tries = new Dictionary<Sim, int>(), Busy = new Dictionary<Sim, int>();  // by pet
            public int Looks, All, Inside, Ever;
            public bool HorseDone;
        }

        sealed class PlvGreeting
        {
            public Sim Pet;
            public InteractionInstance Order;
            public bool Ours, Begun, Joy;
        }

        static readonly Type sPlvAround = typeof(Sim).GetNestedType("PetFollowSimAround", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPlvAsked = sPlvAround == null ? null : sPlvAround.GetField("mLastReactionTime", kInstAll);
        static readonly FieldInfo sPlvReaction = sPlvAround == null ? null : sPlvAround.GetField("mFollowReaction", kInstAll);

        static readonly FieldInfo sPlvFails = typeof(Sim.PetFollow).GetField("mRouteFailures", kInstAll), sPlvMaxFails = typeof(Sim.PetFollow).GetField("kMaxRouteFailures", kStaticAll);

        // In memory only. By pet, and by pet and person.
        static readonly Dictionary<ulong, PlvFollow> sPlvFollows = new Dictionary<ulong, PlvFollow>();
        static readonly Dictionary<ulong, KeyValuePair<ulong, long>> sPlvFavourite = new Dictionary<ulong, KeyValuePair<ulong, long>>();
        static readonly Dictionary<string, long> sPlvFailed = new Dictionary<string, long>(), sPlvGreeted = new Dictionary<string, long>();
        static readonly List<PlvWait> sPlvWaits = new List<PlvWait>();

        static InteractionTuning sPlvTuning;
        static ScoringFunctionDelegate sPlvBefore;
        static Sim sPlvArriving;           // only while the game's own greeting runs, which never sleeps
        static List<Sim> sPlvChosen;
        static bool sPlvHold;              // the game's order would be dropped this time: nobody gets it, all chosen pets wait
        static bool sPlvLooking;
        static int sPlvDrops;              // greetings that left the queue before they began, and the last of them in words
        static string sPlvDrop = "";
        static string sPlvJoy = "";        // the joys of ours: who, how far from her, in which room (for the check)

        static void ApplyPetLove()
        {
            if (sPlvAround == null || sPlvAsked == null || sPlvReaction == null || sPlvFails == null || sPlvMaxFails == null) AppliedLog().Add("petcompany: not found: Sim.PetFollowSimAround members");
            else Patch(typeof(Sim.PetFollow), "LoopDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PlvLoopHook), "LoopHook", "LoopOrig");
            Patch(typeof(Sim), "RunPetGreetBehavior", new Type[] { typeof(bool), typeof(bool) }, typeof(PlvGreetHook), "GreetHook", "GreetOrig");
            Patch(typeof(Sim.PetGreetSim.Definition), "ShouldRun", new Type[] { typeof(Sim) }, typeof(PlvRollHook), "RollHook", "RollOrig");
            Patch(typeof(Sim.PetGreetSim), "ShouldCancelInteraction", Type.EmptyTypes, typeof(PlvJoyHook), "JoyHook", "JoyOrig");
            PlvScoreIn();
            World.OnWorldLoadStartedEventHandler -= PlvLoad;
            World.OnWorldLoadStartedEventHandler += PlvLoad;
            World.OnWorldLoadFinishedEventHandler -= PlvLoad;
            World.OnWorldLoadFinishedEventHandler += PlvLoad;
            World.OnWorldQuitEventHandler -= PlvQuit;
            World.OnWorldQuitEventHandler += PlvQuit;
        }

        static void PlvError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void PlvLoad(object sender, EventArgs e) { PlvScoreIn(); }

        static void PlvQuit(object sender, EventArgs e)
        {
            sPlvFollows.Clear(); sPlvFavourite.Clear(); sPlvFailed.Clear(); sPlvGreeted.Clear(); sPlvWaits.Clear();
            sPlvLooking = false; sPlvArriving = null; sPlvChosen = null; sPlvHold = false;
        }

        static long PlvNow() { return SimClock.CurrentTicks; }
        static float PlvSince(long then, TimeUnit unit) { return SimClock.ElapsedTime(unit, new DateAndTime(then)); }
        static string PlvKey(Sim pet, ulong person) { return pet.SimDescription.SimDescriptionId + "|" + person; }
        static float PlvNeed(Sim pet, CommodityKind k) { return pet.Motives != null && pet.Motives.HasMotive(k) ? pet.Motives.GetValue(k) : 100f; }

        // Is the note younger than this? An old one is taken out, so the list stays short.
        static bool PlvYoung(Dictionary<string, long> notes, string key, float hours)
        {
            long then;
            if (!notes.TryGetValue(key, out then)) return false;
            float since = PlvSince(then, TimeUnit.Hours);
            if (since >= 0f && since < hours) return true;
            notes.Remove(key);
            return false;
        }

        // ---- petcompany: whom ------------------------------------------------------------------------------------------------

        // Once per tuning object: a new world may bring a new one. A function that is there already is kept and asked first. When somebody puts his own around ours later, ours is
        // still in the chain, so nothing is done again.
        static void PlvScoreIn()
        {
            try
            {
                InteractionTuning t = AutonomyTuning.GetTuning(kPlvRow, "Sims3.Gameplay.Actors.Sim");
                if (t == null || (object.ReferenceEquals(t, sPlvTuning) && t.ScoringFunction != null)) return;
                sPlvBefore = t.ScoringFunction;
                t.ScoringFunction = new ScoringFunctionDelegate(PlvScore);
                sPlvTuning = t;
            }
            catch (Exception e) { PlvError("petcompany", kPlvCompany, e); }
        }

        public static float PlvScore(Sim pet, InteractionObjectPair iop)
        {
            float before = sPlvBefore == null ? 1f : sPlvBefore(pet, iop);
            if (!ShortcutOn("petcompany")) return before;
            try { return before * PlvFactor(pet, iop.Target as Sim); }
            catch (Exception e) { PlvError("petcompany", kPlvCompany, e); return before; }
        }

        static float PlvFactor(Sim pet, Sim person)
        {
            if (pet == null || pet.SimDescription == null || person == null || person.SimDescription == null || !person.IsHuman) return 1f;
            ulong who = person.SimDescription.SimDescriptionId;
            bool loyal = pet.TraitManager.HasElement(TraitNames.LoyalPet);
            PlvFollow f;
            if (sPlvFollows.TryGetValue(pet.SimDescription.SimDescriptionId, out f))
            {
                // A hungry pet may ask again after an hour: that is what the game made this order for.
                float since = PlvSince(f.Last, TimeUnit.Hours), pause = loyal || PlvNeed(pet, CommodityKind.Hunger) < kPlvHungry ? kPlvPauseShort : kPlvPause;
                if (since >= 0f && since < pause) { PatchCounters()[kPlvCompany + 7]++; return 0f; }
            }
            if (PlvYoung(sPlvFailed, PlvKey(pet, who), kPlvFailedHours)) { PatchCounters()[kPlvCompany + 7]++; return 0f; }
            if (PlvFavourite(pet) == who) return loyal && pet.IsADogSpecies ? Math.Max(2f, TraitTuning.LoyalDogPetFollowScoringMultiplier) : 2f;  // the game's number, which its tuning gives only to another order (PetFollow), and there for every person alike
            return person.Household != null && person.Household == pet.Household ? 1f : 0.3f;
        }

        // Once a day: with several best friends the game answers with a random one each time.
        static ulong PlvFavourite(Sim pet)
        {
            ulong id = pet.SimDescription.SimDescriptionId;
            KeyValuePair<ulong, long> known;
            if (sPlvFavourite.TryGetValue(id, out known))
            {
                float since = PlvSince(known.Value, TimeUnit.Hours);
                if (since >= 0f && since < 24f) return known.Key;
            }
            Sim best = Relationship.GetBFFOrSimWithHighestLikingForPet(pet);
            ulong who = best == null || best.SimDescription == null ? 0uL : best.SimDescription.SimDescriptionId;
            sPlvFavourite[id] = new KeyValuePair<ulong, long>(who, PlvNow());
            return who;
        }

        // ---- petcompany: how long, and how it ends ---------------------------------------------------------------------------

        static float PlvMinutes(Sim pet)
        {
            TraitManager t = pet.TraitManager;
            if (t.HasElement(TraitNames.IndependentPet) || t.HasElement(TraitNames.ShyPet)) return kPlvFollowShort;
            if (pet.SimDescription.Child) return kPlvFollow;
            return t.HasElement(TraitNames.LoyalPet) || t.HasElement(TraitNames.FriendlyPet) ? kPlvFollowLong : kPlvFollow;
        }

        // Before each round of a pet's own follow. True: the follow is over, the game's round is left out. A follow the player ordered is never touched.
        static bool PlvRound(Sim.PetFollow me)
        {
            try
            {
                if (me.GetType() != sPlvAround || !me.Autonomous) return false;
                Sim pet = me.Actor, person = me.Target;
                if (pet == null || person == null || pet.SimDescription == null || person.SimDescription == null || !pet.IsPet) return false;
                bool on = ShortcutOn("petcompany");
                ulong id = pet.SimDescription.SimDescriptionId;
                PlvFollow f;
                if (!sPlvFollows.TryGetValue(id, out f) || !object.ReferenceEquals(f.Order, me))
                {
                    f = new PlvFollow();
                    f.Order = me;
                    f.Person = person.SimDescription.SimDescriptionId;
                    f.At = person.Position;
                    f.Room = person.RoomId;
                    f.Since = f.Last = PlvNow();
                    sPlvFollows[id] = f;
                    float minutes = PlvMinutes(pet);
                    bool longer = me.mTimeToFollowInMinutes == -1f || me.mTimeToFollowInMinutes > minutes;
                    if (longer) PatchCounters()[kPlvCompany + (on ? 1 : 0)]++;
                    if (longer && on) me.mTimeToFollowInMinutes = minutes;
                }
                if (!on) return false;
                f.Last = PlvNow();
                return PlvEnds(me, pet, person, f);
            }
            catch (Exception e) { PlvError("petcompany", kPlvCompany, e); return false; }
        }

        static bool PlvEnds(Sim.PetFollow me, Sim pet, Sim person, PlvFollow f)
        {
            InteractionInstance answer = sPlvReaction.GetValue(me) as InteractionInstance;
            if (answer != null && !object.ReferenceEquals(answer, f.Reaction)) { f.Reaction = answer; f.Asks++; }
            bool answering = f.Reaction != null && person.InteractionQueue.HasInteraction(f.Reaction);
            if (answering) return false;
            // The game would order the next answer at once, without end when the person cannot do it. With hunger a second one: first the bowl is filled, then the pet is called to it.
            if (f.Asks >= (PlvNeed(pet, CommodityKind.Hunger) < kPlvHungry ? 2 : 1)) { PlvOver(pet); return true; }
            if (person.RoomId != f.Room || person.IsRouting || (person.Position - f.At).Length() > kPlvStay)
            {
                f.At = person.Position; f.Room = person.RoomId; f.Since = PlvNow();
                return false;
            }
            if (PlvSince(f.Since, TimeUnit.Minutes) < kPlvStayMinutes || pet.RoomId != person.RoomId || pet.GetDistanceToObject(person) > kPlvBeside) return false;
            PatchCounters()[kPlvCompany + 3]++;
            PlvLie(me, pet);
            PlvOver(pet);
            return true;
        }

        static void PlvOver(Sim pet) { pet.AddExitReason(ExitReason.Finished); }

        // Dogs and cats lie down where they stand. The game looks for the free place itself. Free-will priority, so every other order goes first.
        static void PlvLie(Sim.PetFollow me, Sim pet)
        {
            if (!pet.IsADogSpecies && !pet.IsCat) return;
            if (pet.InteractionQueue.Count > 1) return;
            if (PlvNeed(pet, CommodityKind.Hunger) < kPlvNeed || PlvNeed(pet, CommodityKind.Bladder) < kPlvNeed || PlvNeed(pet, CommodityKind.Energy) < kPlvNeed) return;
            if (Sims3.Gameplay.Queries.GetObjects<Door>(pet.Position, kPlvDoor).Length > 0) return;
            PetSurfacePosture.LayDownHere.Definition def = new PetSurfacePosture.LayDownHere.Definition(PetSurfacePosture.LayDownHere.LayDownType.Laydown, pet.Position);
            InteractionInstance lie = def.CreateInstance(pet, pet, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            if (pet.InteractionQueue.PushAsContinuation(lie, false)) PatchCounters()[kPlvCompany + 4]++;
        }

        // After each round: the game means to end the follow at the third failed walk in a row, but only stops taking the exit reason away, and not every failed walk leaves one
        // (smallways, docs/12784, adds it too; either order works). The person is left alone for two hours. The first begging is the last of this follow.
        static void PlvAfter(Sim.PetFollow me)
        {
            try
            {
                if (me.GetType() != sPlvAround || !me.Autonomous || !ShortcutOn("petcompany")) return;
                Sim pet = me.Actor;
                PlvFollow f;
                if (pet == null || pet.SimDescription == null || !sPlvFollows.TryGetValue(pet.SimDescription.SimDescriptionId, out f) || !object.ReferenceEquals(f.Order, me)) return;
                f.Last = PlvNow();
                if (!f.Failed && (int)sPlvFails.GetValue(me) >= (int)sPlvMaxFails.GetValue(null))
                {
                    f.Failed = true;
                    if (!pet.HasExitReason(ExitReason.RouteFailed)) pet.AddExitReason(ExitReason.RouteFailed);
                    sPlvFailed[PlvKey(pet, f.Person)] = PlvNow();
                    PatchCounters()[kPlvCompany + 6]++;
                }
                if (!f.Begged && (long)sPlvAsked.GetValue(me) >= 0L)
                {
                    f.Begged = true;
                    sPlvAsked.SetValue(me, PlvNow() + SimClock.ConvertToTicks(30f, TimeUnit.Days));
                    PatchCounters()[kPlvCompany + 5]++;
                }
            }
            catch (Exception e) { PlvError("petcompany", kPlvCompany, e); }
        }

        public class PlvLoopHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                Sim.PetFollow me = (Sim.PetFollow)(object)this;
                if (PlvRound(me)) return;
                LoopOrig(smc, loopData);  // walks and sleeps
                PlvAfter(me);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }  // Sim.PetFollow.LoopDelegate
        }

        // ---- petwelcome ------------------------------------------------------------------------------------------------------

        // Does this order fill hunger, thirst, bladder or energy?
        static bool PlvFills(InteractionInstance i)
        {
            InteractionTuning t = i == null || i.InteractionObjectPair == null ? null : i.InteractionObjectPair.Tuning;
            if (t == null || t.mTradeoff == null || t.mTradeoff.mOutputs == null) return false;
            foreach (CommodityChange o in t.mTradeoff.mOutputs)
                if (o.Value > 0f && (o.Commodity == CommodityKind.Hunger || o.Commodity == CommodityKind.HorseThirst || o.Commodity == CommodityKind.Bladder || o.Commodity == CommodityKind.Energy)) return true;
            return false;
        }

        // Nothing important to do: not asleep, not ridden, no need being filled, nobody it is busy with, no order of the player and no greeting already.
        static bool PlvFree(Sim pet)
        {
            if (pet == null || pet.HasBeenDestroyed || pet.SimDescription == null || pet.InteractionQueue == null || !pet.IsAtHome) return false;
            if (pet.IsSleeping || pet.IsInBeingRiddenPosture || pet.Parent is Vehicle || (pet.Posture != null && pet.Posture.Container is IBoxStall)) return false;
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                if (i.GetPriority().Level >= InteractionPriorityLevel.UserDirected || !i.Autonomous || i is Sim.PetGreetSim || i is Sim.HorseWinny || i is SocialInteractionB) return false;
                if (PlvFills(i)) return false;
            }
            InteractionInstance now = pet.InteractionQueue.GetHeadInteraction();
            return now == null || (now.LinkedInteractionInstance == null && !(now is SocialInteraction));
        }

        static float PlvLikes(Sim pet, Sim person)
        {
            Relationship r = Relationship.Get(person, pet, false);
            return r == null ? 0f : r.CurrentLTRLiking;
        }

        static bool PlvGreetedLately(Sim pet, Sim me) { return PlvYoung(sPlvGreeted, PlvKey(pet, me.SimDescription.SimDescriptionId), kPlvGreetHours); }
        static void PlvGreetedNow(Sim pet, Sim me) { sPlvGreeted[PlvKey(pet, me.SimDescription.SimDescriptionId)] = PlvNow(); }

        // Somebody of the played family, big enough to walk, comes home with something to do. Without an order she was only put there (a loaded game).
        static bool PlvArrives(Sim me, bool findDoor)
        {
            return findDoor && GameStates.IsLiveState && me.IsHuman && me.IsSelectable && me.SimDescription != null && !me.SimDescription.ToddlerOrBelow && me.LotHome != null
                && me.LotCurrent == me.LotHome && me.LotHome.Household != null && me.CurrentInteraction != null;
        }

        // At most two cats and dogs that are free and that the game's own draw picks, those that like her most. busy: how many slept, ate or the like.
        static List<Sim> PlvChoose(Sim me, out int busy)
        {
            List<Sim> chosen = new List<Sim>();
            busy = 0;
            foreach (Sim pet in me.LotHome.Household.Pets)
            {
                if (pet == null || pet.SimDescription == null || !pet.IsAtHome || (!pet.IsADogSpecies && !pet.IsCat)) continue;
                if (!PlvFree(pet)) { busy++; continue; }
                if (PlvGreetedLately(pet, me) || !Sim.PetGreetSim.Definition.ShouldRun(pet)) continue;
                float likes = PlvLikes(pet, me);
                if ((pet.RoomId == 0 || pet.IsOutside) && likes < 0f) continue;  // a fenced yard has a room number too
                int at = 0;
                while (at < chosen.Count && PlvLikes(chosen[at], me) >= likes) at++;
                chosen.Insert(at, pet);
                if (chosen.Count > kPlvGreeters) chosen.RemoveAt(kPlvGreeters);
            }
            return chosen;
        }

        static InteractionInstance PlvGreetingOf(Sim pet, Sim me)
        {
            foreach (InteractionInstance i in pet.InteractionQueue.InteractionList) if (i is Sim.PetGreetSim && i.Target == me) return i;
            return null;
        }

        // A queue takes an order without a route plan. That is asked when its turn comes, and an order that fails there is gone without a word. So a pet is noted only when the game's
        // greeting has begun (StandardEntry stands after the route plan), or at the joy of ours (PlvJoyHook). One whose order was dropped, or stopped on the way, is asked again. A greeting
        // the player took away is left at that.
        static void PlvSettle(PlvWait w)
        {
            for (int i = w.Sent.Count - 1; i >= 0; i--)
            {
                PlvGreeting g = w.Sent[i];
                bool gone = g.Pet == null || g.Pet.HasBeenDestroyed || g.Pet.InteractionQueue == null;
                if (!gone && !g.Begun && g.Order.StandardEntryCalled)
                {
                    g.Begun = true;
                    if (g.Ours) PatchCounters()[kPlvWelcome + 1]++; else PlvGreetedNow(g.Pet, w.Me);
                }
                if (!gone && (g.Ours || !g.Begun) && g.Pet.InteractionQueue.HasInteraction(g.Order)) continue;
                if (!gone && !g.Joy && (g.Ours || !g.Begun))
                {
                    if (g.Order.Cancelled && g.Order.CancelledReason == ExitReason.UserCanceled) { if (g.Begun) PlvGreetedNow(g.Pet, w.Me); }
                    else
                    {
                        if (g.Begun) PatchCounters()[kPlvWelcome + 7]++; else sPlvDrops++;
                        sPlvDrop = g.Pet.FirstName + (g.Ours ? ", our order" : ", the game's order") + (g.Begun ? ", begun but without joy" : "") + (g.Order.Cancelled ? ", cancelled: " + g.Order.CancelledReason : g.Begun ? ", not cancelled: she was elsewhere or it did not get to her" : ", not cancelled: its test or its route failed");
                        if (g.Ours) PlvCount(w.Tries, g.Pet);
                        w.Pets.Add(g.Pet);
                    }
                }
                w.Sent.RemoveAt(i);
            }
        }

        // Would PetGreetSim drop the joy as long as her present order runs? Its own question: is the order's target in a room? Without a front door the game gives no order anyway.
        static bool PlvDropped(Sim me)
        {
            GoHome home = me.CurrentInteraction as GoHome;
            return home != null && World.GetRoomId(home.GetTargetPosition()) == 0;
        }

        static void PlvSettleAll() { foreach (PlvWait w in sPlvWaits) PlvSettle(w); }

        // Before the game's own round: who may greet. False: not our case.
        static bool PlvBegin(Sim me, bool findDoor)
        {
            try
            {
                bool on = ShortcutOn("petwelcome");
                if (!PlvArrives(me, findDoor)) return false;
                PlvSettleAll();
                int busy;
                List<Sim> chosen = PlvChoose(me, out busy);
                bool dropped = PlvDropped(me);
                int[] c = PatchCounters();
                c[kPlvWelcome + 5]++;
                if (!on)
                {
                    foreach (Sim pet in chosen) if (pet.RoomId == 0 || dropped) c[kPlvWelcome]++;
                    c[kPlvWelcome] += busy;
                    return false;
                }
                c[kPlvWelcome + 4] += busy;
                sPlvChosen = chosen;
                sPlvHold = dropped;
                sPlvArriving = me;
                return true;
            }
            catch (Exception e) { PlvError("petwelcome", kPlvWelcome, e); return false; }
        }

        // After it: the chosen ones the game gave no order wait until she is indoors.
        static void PlvEnd(Sim me)
        {
            List<Sim> chosen = sPlvChosen;
            sPlvArriving = null;
            sPlvChosen = null;
            sPlvHold = false;
            try
            {
                PlvWait earlier = null, w = new PlvWait();
                foreach (PlvWait old in sPlvWaits) if (old.Me == me) earlier = old;
                if (earlier != null) sPlvWaits.Remove(earlier);
                w.Me = me;
                if (earlier != null) w.Sent.AddRange(earlier.Sent);
                foreach (Sim pet in chosen)
                {
                    InteractionInstance order = PlvGreetingOf(pet, me);
                    if (order == null) w.Pets.Add(pet); else PlvSent(w, pet, order, false);
                }
                w.HorseDone = true;
                foreach (Sim pet in me.LotHome.Household.Pets) if (pet != null && pet.IsHorse) w.HorseDone = false;
                if (w.Pets.Count == 0 && w.Sent.Count == 0 && w.HorseDone) return;
                sPlvWaits.Add(w);
                PlvArm();
            }
            catch (Exception e) { PlvError("petwelcome", kPlvWelcome, e); }
        }

        // One alarm for all of them, never saved.
        static void PlvArm()
        {
            if (sPlvLooking || sPlvWaits.Count == 0 || AlarmManager.Global == null) return;
            AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, PlvLook, "Ts3Fixes.PetWelcome", AlarmType.NeverPersisted, null);
            sPlvLooking = true;
        }

        static void PlvLook()
        {
            sPlvLooking = false;
            for (int i = sPlvWaits.Count - 1; i >= 0; i--)
            {
                bool over = true;
                try { over = !ShortcutOn("petwelcome") || PlvLookAt(sPlvWaits[i]); }
                catch (Exception e) { PlvError("petwelcome", kPlvWelcome, e); }
                if (over) sPlvWaits.RemoveAt(i);
            }
            PlvArm();
        }

        static int PlvCount(Dictionary<Sim, int> d, Sim pet)
        {
            int n;
            d.TryGetValue(pet, out n);
            return d[pet] = n + 1;
        }

        static void PlvGiveUp(PlvWait w, int i)
        {
            PatchCounters()[kPlvWelcome + 6]++;
            w.Pets.RemoveAt(i);
        }

        // True: nothing left to wait for. A greeting of ours that still runs is waited for, also past the limits: PlvJoyHook knows it only by this note.
        static bool PlvLookAt(PlvWait w)
        {
            Sim me = w.Me;
            if (me == null || me.HasBeenDestroyed || me.LotHome == null) return true;
            if (++w.Ever >= kPlvLooksEnd) return true;
            PlvSettle(w);
            bool home = me.LotCurrent == me.LotHome, inside = home && PlvInside(me), last;
            if (!home) { w.Pets.Clear(); w.HorseDone = true; }
            if (!w.HorseDone) w.HorseDone = PlvWhinny(me);
            if (inside) last = ++w.Inside >= kPlvLooksAll;
            else
            {
                if (!PlvOnHerWay(me)) w.Looks++;
                last = ++w.All >= kPlvLooksAll || w.Looks >= kPlvLooks;
            }
            for (int i = w.Pets.Count - 1; i >= 0; i--)
            {
                Sim pet = w.Pets[i];
                int tries;
                if (last || (w.Tries.TryGetValue(pet, out tries) && tries >= kPlvTries)) PlvGiveUp(w, i);
                else if (!inside) continue;
                else if (PlvSend(w, pet)) w.Pets.RemoveAt(i);
                else if (PlvCount(w.Busy, pet) >= kPlvBusy) PlvGiveUp(w, i);
            }
            return w.Pets.Count == 0 && w.Sent.Count == 0 && (inside || last || w.HorseDone);
        }

        // Still coming in from the edge of the lot: in the car, walking, or with the order that brought her home.
        static bool PlvOnHerWay(Sim me)
        {
            if (me.Parent is Vehicle || me.IsRouting) return true;
            InteractionInstance now = me.InteractionQueue.GetHeadInteraction();
            return now is GoHome || now is Terrain.GoHere;
        }

        // The questions PetGreetSim.ShouldCancelInteraction asks before the joy.
        static bool PlvInside(Sim me)
        {
            if (me.IsOutside || me.RoomId == 0 || me.Parent is Vehicle || me.HasExitReason(ExitReason.UserCanceled) || me.HasExitReason(ExitReason.RouteFailed)) return false;
            InteractionInstance now = me.InteractionQueue.GetHeadInteraction();
            return now == null || (now.GetTargetLot() == me.LotHome && World.GetRoomId(now.GetTargetPosition()) != 0);
        }

        // Just above free will, so that it does not wait behind the pet's own ideas; every order of the player goes first.
        static InteractionPriority PlvMild() { return new InteractionPriority(InteractionPriorityLevel.Autonomous, 1f); }

        // The greeting stands one step higher, still below the player. When somebody talks to a pet of their own accord, the game gives the pet's part NonCriticalNPCBehavior
        // (SocialInteraction.CreateSocialB) and keeps the score of the talk as its value. In the pet's queue that stops everything lower before it, and the walking along after the
        // joy is refused. No score reaches this value. The game's own greeting has (UserDirected, -1), but that level would make ours an order of the player for everything that
        // leaves such orders alone.
        static InteractionPriority PlvGreetFirst() { return new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior, float.MaxValue); }

        static InteractionInstance PlvGreetOrder(Sim pet, Sim me, bool own) { return new Sim.PetGreetSim.Definition(null).CreateInstance(me, pet, PlvGreetFirst(), own, true); }

        static void PlvSent(PlvWait w, Sim pet, InteractionInstance order, bool ours)
        {
            PlvGreeting g = new PlvGreeting();
            g.Pet = pet; g.Order = order; g.Ours = ours;
            w.Sent.Add(g);
        }

        // False: it has something else to do just now, or may not go to her; ask again at the next look. True: ordered (PlvSettle sees whether it begins), or nothing to ask.
        static bool PlvSend(PlvWait w, Sim pet)
        {
            Sim me = w.Me;
            if (pet == null || pet.HasBeenDestroyed || PlvGreetedLately(pet, me)) return true;
            if (!PlvFree(pet)) return false;
            InteractionInstance order = PlvGreetOrder(pet, me, true);
            if (!order.Test() || !pet.InteractionQueue.AddNextIfPossible(order)) return false;
            PlvSent(w, pet, order, true);
            return true;
        }

        // One horse or foal near her lifts its head. It does not walk. True: done, or none of them can any more.
        static bool PlvWhinny(Sim me)
        {
            if (me.Parent is Vehicle) return false;
            Sim best = null;
            foreach (Sim h in me.LotHome.Household.Pets)
                if (h != null && h.IsHorse && PlvFree(h) && h.GetDistanceToObject(me) <= kPlvHorseFar && PlvLikes(h, me) >= kPlvHorseLiking && !PlvGreetedLately(h, me)
                    && (best == null || PlvLikes(h, me) > PlvLikes(best, me))) best = h;
            if (best == null) return false;
            // The test refuses a horse that whinnied of its own accord a short while ago.
            InteractionInstance order = Sim.HorseWinny.Singleton.CreateInstance(best, best, PlvMild(), true, true);
            if (!order.Test() || !best.InteractionQueue.AddNextIfPossible(order)) return false;
            PlvGreetedNow(best, me);
            PatchCounters()[kPlvWelcome + 3]++;
            return true;
        }

        public class PlvGreetHook
        {
            public void GreetHook(bool findDoor, bool considerLtr)
            {
                Sim me = (Sim)(object)this;
                if (!PlvBegin(me, findDoor)) { GreetOrig(findDoor, considerLtr); return; }
                try { GreetOrig(findDoor, considerLtr); }
                finally { PlvEnd(me); }
            }
            public void GreetOrig(bool findDoor, bool considerLtr) { }  // Sim.RunPetGreetBehavior, or the hook of littledoggreet (which only acts for visitors)
        }

        public class PlvRollHook
        {
            // While somebody comes home the draw is done already: only the chosen ones get the game's order, and nobody when that order would end without joy.
            public static bool RollHook(Sim pet)
            {
                if (sPlvArriving != null && sPlvChosen != null) return !sPlvHold && sPlvChosen.Contains(pet);
                return RollOrig(pet);
            }
            public static bool RollOrig(Sim pet) { return false; }  // Sim.PetGreetSim.Definition.ShouldRun
        }

        static PlvGreeting PlvOurs(InteractionInstance order)
        {
            foreach (PlvWait w in sPlvWaits) foreach (PlvGreeting g in w.Sent) if (g.Ours && g.Order == order) return g;
            return null;
        }

        static bool PlvNear(Sim pet, Sim me) { return pet.LotCurrent == me.LotCurrent && pet.RoomId == me.RoomId && pet.GetDistanceToObject(me) <= kPlvNear; }

        public class PlvJoyHook
        {
            // True: no joy. Asked right before it. Only our greetings, which have no door to wait at: the pet has to be beside her.
            public bool JoyHook()
            {
                if (JoyOrig()) return true;
                try
                {
                    if (!ShortcutOn("petwelcome")) return false;
                    Sim.PetGreetSim order = (Sim.PetGreetSim)(object)this;
                    PlvGreeting g = PlvOurs(order);
                    if (g == null) return false;
                    if (!PlvNear(order.Actor, order.Target)) return true;
                    if (!g.Joy) sPlvJoy = (sPlvJoy == "" || sPlvJoy.Length > 200 ? "" : sPlvJoy + "; ") + order.Actor.FirstName + " " + order.Actor.GetDistanceToObject(order.Target).ToString("0.0") + " m from her, both in room " + order.Target.RoomId;
                    g.Joy = true;
                    PlvGreetedNow(order.Actor, order.Target);
                }
                catch (Exception e) { PlvError("petwelcome", kPlvWelcome, e); }
                return false;
            }
            public bool JoyOrig() { return false; }  // Sim.PetGreetSim.ShouldCancelInteraction
        }
    }
}
