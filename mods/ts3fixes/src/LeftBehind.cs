using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // docs/12355: what a short job leaves behind. All ON by default, read per call; the hooks always go in.
    // [verified, decompiled and IL] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   duelcar            [118141-118143] the rival's car goes after a phone challenge to a performance duel
    //   boatfishcount      [118144-118146] a boat counts down only an angler it counted up; [118147] counts below zero set right
    //   daycarechildreset  [118148-118150] a school child reset on the way to or from the daycare is sent on again
    //   singagramleft      [118151-118153] a singer ordered by phone is removed after the job; [118154] kept, [118155] older ones seen
    public static partial class Fixes
    {
        const int kLbhCar = 118141, kLbhBoat = 118144, kLbhBoatHealed = 118147, kLbhKid = 118148, kLbhSinger = 118151, kLbhKept = 118154, kLbhOld = 118155;
        const BindingFlags kLbhAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        const float kLbhEmptyMinutes = 60f;  // our number: how long a car is watched until nobody sits in it

        static readonly FieldInfo sLbhActor = typeof(InteractionQueue).GetField("mActor", kLbhAll), sLbhSeat = typeof(FishHere).GetField("mSittingInBoatPosture", kLbhAll),
            sLbhLine = typeof(FishHere).GetField("mFishingLineVfx", kLbhAll), sLbhAnglers = typeof(Boat).GetField("mNumSimsFishing", kLbhAll),
            sLbhRetry = typeof(DaycareTransportSituation).GetField("mRetryFailAlarmHandle", kLbhAll), sLbhTries = typeof(DaycareTransportSituation).GetField("mNumRetries", kLbhAll),
            sLbhChild = typeof(DaycareTransportSituation).GetField("mChildSimDescId", kLbhAll), sLbhGuests = typeof(HostedSituation).GetField("GuestDescriptions", kLbhAll),
            sLbhSinger = typeof(Sim).GetField("mSingAGramSim", kLbhAll);

        static bool LbhCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void LbhError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyLeftBehind()
        {
            if (sLbhActor == null) AppliedLog().Add("duelcar, singagramleft: InteractionQueue.mActor not found, not patched");
            else Patch(typeof(InteractionQueue), "CleanupInteraction", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(LbhQueueHook), "Hook", "Orig");
            if (sLbhSeat == null || sLbhLine == null || sLbhAnglers == null) AppliedLog().Add("boatfishcount: a field of FishHere or Boat not found, not patched");
            else
            {
                Patch(typeof(FishHere), "Cleanup", Type.EmptyTypes, typeof(LbhFishHook), "Hook", "Orig");
                Patch(typeof(Boat), "SimStartedFishing", new Type[] { typeof(Sim) }, typeof(LbhBoatHook), "Hook", "Orig");
            }
            if (sLbhRetry == null || sLbhTries == null || sLbhChild == null) AppliedLog().Add("daycarechildreset: a field of DaycareTransportSituation not found, not patched");
            else Patch(typeof(DaycareTransportSituation), "OnReset", new Type[] { typeof(Sim) }, typeof(LbhKidHook), "Hook", "Orig");
        }

        static bool LbhLeaving() { return GameStates.IsGameShuttingDown || GameStates.IsTravelling; }

        // ---- duelcar, singagramleft: the end of an order, run or thrown away. Nothing here waits or destroys: that is left to a task.

        public class LbhQueueHook
        {
            public void Hook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                Orig(i, stopImmediately, succeeded);
                if (i is DriveToLotInServiceCar || i is SignUpForSimFest)
                {
                    try { if (!LbhLeaving()) LbhDuel((InteractionQueue)(object)this, i); }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LbhError("duelcar", kLbhCar, e); }
                }
                else if (i is DriveAwayInServiceCar)
                {
                    try
                    {
                        Sim s = sLbhActor.GetValue(this) as Sim;
                        if (s != null && LbhSinger(s) && !s.HasBeenDestroyed && !LbhLeaving())
                        {
                            CarService car = ((DriveAwayInServiceCar.Definition)i.InteractionDefinition).Car;
                            Simulator.AddObject(new LoopTask(delegate { LbhSingerDone(s, car); }));
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception e) { LbhError("singagramleft", kLbhSinger, e); }
                }
            }
            public void Orig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }

        // EA's sign-up order takes the car away when it knows it, and nobody tells it. The drive before it ends first and does.
        static void LbhDuel(InteractionQueue q, InteractionInstance i)
        {
            SignUpForSimFest up = i as SignUpForSimFest;
            if (up != null)  // its Run empties the field; a car still in it: the order never ran
            {
                CarService left = up.mServiceCar;
                up.mServiceCar = null;
                if (left != null && ShortcutOn("duelcar")) LbhCarLater(left);
                return;
            }
            // EA's phone call orders the drive without a callback and not to the front door; a service (police, pizza) always asks to be told
            DriveToLotInServiceCar.Definition drive = (DriveToLotInServiceCar.Definition)i.InteractionDefinition;
            CarService car = drive.Car;
            if (car == null || car.HasBeenDestroyed || drive.RouteToFrontDoor || i.InteractionObjectPair is IopWithCallbacks) return;
            foreach (InteractionInstance o in q.InteractionList)
            {
                if (o != i && o is DriveToLotInServiceCar) return;  // the sign-up behind that one waits for its car
                up = o as SignUpForSimFest;
                if (up == null || up.mServiceCar != null) continue;
                if (!LbhCase("duelcar", kLbhCar)) return;
                if (LbhEmpty(car)) up.mServiceCar = car;
                else LbhCarLater(car);  // the drive failed and he still sits in it: EA's order would destroy it under him
                return;
            }
        }

        static bool LbhEmpty(CarService car)
        {
            foreach (Sim s in car.Occupants) if (s != null && !s.HasBeenDestroyed) return false;
            return true;
        }

        static void LbhCarLater(CarService car) { Simulator.AddObject(new LoopTask(delegate { LbhCarAway(car); })); }

        // Waits until nobody sits in it; if that does not happen the car stays.
        static void LbhCarAway(CarService car)
        {
            try
            {
                Simulator.Sleep(0u);
                DateAndTime from = SimClock.CurrentTime();
                while (!car.HasBeenDestroyed && !LbhEmpty(car))
                {
                    if (SimClock.ElapsedTime(TimeUnit.Minutes, from) > kLbhEmptyMinutes) { DiagLine("duelcar: somebody still sits in the car, it stays"); return; }
                    Simulator.Sleep((uint)SimClock.ConvertToTicks(1f, TimeUnit.Minutes));
                }
                if (!car.HasBeenDestroyed) car.Destroy();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LbhError("duelcar", kLbhCar, e); }
        }

        // ---- singagramleft

        static void LbhSingerDone(Sim s, CarService car)
        {
            try
            {
                Simulator.Sleep(0u);  // the end of his order, and a reset, are through
                if (LbhLeaving() || s.HasBeenDestroyed) return;
                SimDescription d = s.SimDescription;
                string part = LbhPart(d, s);
                if (part != null)
                {
                    PatchCounters()[kLbhKept]++;
                    DiagLine("singagramleft: a singer stays: " + part);
                    return;
                }
                if (!LbhCase("singagramleft", kLbhSinger)) return;
                int old = LbhOldSingers(s);
                if (old > 0) { PatchCounters()[kLbhOld] = old; DiagLine("singagramleft: " + old + " singers of earlier orders are in this save, left alone"); }
                if (s.InWorld)  // his order was thrown away, he still stands there
                {
                    s.FadeOut(true);
                    if (s.HasBeenDestroyed || LbhLeaving()) return;
                    if (LbhPart(d, s) != null) { s.FadeIn(); return; }
                }
                LbhRemove(s, d);
                if (car != null && !car.HasBeenDestroyed) LbhCarAway(car);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LbhError("singagramleft", kLbhSinger, e); }
        }

        // As EA removes the babysitter it made for one daycare trip. Nothing in here waits, so no save falls in between; and when
        // one step throws, the next ones still run: no record without a Sim and no Sim without a record stays in the save.
        static void LbhRemove(Sim s, SimDescription d)
        {
            try
            {
                if (Household.ActiveHousehold != null)  // EA takes its map tag away after the song, not when the order was thrown away
                    foreach (Sim a in Household.ActiveHousehold.Sims) if (a.MapTagManager != null && a.MapTagManager.HasTag(s)) a.MapTagManager.RemoveTag(s);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LbhError("singagramleft", kLbhSinger, e); }
            try { s.Destroy(); }
            catch (ResetException) { throw; }
            catch (Exception e) { LbhError("singagramleft", kLbhSinger, e); }
            try { d.Dispose(true, false, false, false, true); }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                LbhError("singagramleft", kLbhSinger, e);
                if (Household.NpcHousehold != null && Household.NpcHousehold.Contains(d)) Household.NpcHousehold.Remove(d);
            }
        }

        // What makes the singer more than a visitor for one song; null: nothing.
        internal static string LbhPart(SimDescription d, Sim s)
        {
            if (d == null || d.CreatedSim != s) return "his record names another Sim";
            if (d.Household == null || d.Household != Household.NpcHousehold) return "another household";
            if (s.IsSelectable || s == PlumbBob.SelectedActor || d.LotHome != null || d.VirtualLotHome != null) return "he is played or has a home";
            if (d.Service != null || d.AssignedRole != null || d.Occupation != null) return "he has work";
            if (d.CelebrityManager != null && d.CelebrityManager.Level > 0) return "he is a celebrity";
            if (d.Partner != null || d.IsPregnant || d.IsDead) return "partner, child on the way or death";
            Genealogy g = d.Genealogy;
            if (g != null && (g.Spouse != null || g.Parents.Count > 0 || g.Children.Count > 0 || g.ISiblings.Count > 0)) return "family";
            foreach (Relationship r in Relationship.GetRelationships(d)) if (LbhKnownWell(r.CurrentLTR)) return "relationship";
            if (s.Autonomy != null && s.Autonomy.SituationComponent != null && s.Autonomy.SituationComponent.Situations.Count > 0) return "he takes part in something";
            foreach (Situation x in Situation.sAllSituations)
            {
                List<SimDescription> guests = x is HostedSituation && sLbhGuests != null ? (List<SimDescription>)sLbhGuests.GetValue(x) : null;
                if (guests != null && guests.Contains(d)) return "invited";
            }
            if (s.InteractionQueue == null || s.InteractionQueue.Count > 0) return "he has something else to do";
            if (s.SocialComponent != null && s.SocialComponent.Conversation != null) return "he is talking";
            foreach (Sim a in LotManager.Actors)
            {
                if (a == null || a == s || a.HasBeenDestroyed) continue;
                if (a.InteractionQueue != null)
                    foreach (InteractionInstance o in a.InteractionQueue.InteractionList) if (o != null && o.Target == s) return "somebody has an order with him";
                if (a.OpportunityManager != null)
                    foreach (Opportunity o in a.OpportunityManager.List)
                        if (o != null && (o.TargetObject == s || o.SourceObject == s || o.TargetSimDescription == d)) return "an opportunity names him";
                if (a.DreamsAndPromisesManager != null)
                    foreach (ActiveNodeBase n in a.DreamsAndPromisesManager.ActiveNodes)
                        if (n != null && !object.ReferenceEquals(n.Subject, null) && (n.Subject.mSimDescriptionId == d.SimDescriptionId || n.Subject.mObjectId == s.ObjectId)) return "a wish names him";
            }
            return null;
        }

        static bool LbhSinger(Sim s) { return sLbhSinger != null && (bool)sLbhSinger.GetValue(s); }

        internal static bool LbhKnownWell(LongTermRelationshipTypes t)
        {
            return t != LongTermRelationshipTypes.Undefined && t != LongTermRelationshipTypes.Stranger;  // the song itself makes nobody an acquaintance
        }

        // Singers of earlier orders: in EA's service household, out of the world. Only counted.
        static int LbhOldSingers(Sim but)
        {
            int n = 0;
            if (Household.NpcHousehold == null) return 0;
            foreach (SimDescription d in Household.NpcHousehold.AllSimDescriptions)
                if (d != null && d.CreatedSim != null && d.CreatedSim != but && LbhSinger(d.CreatedSim) && !d.CreatedSim.InWorld) n++;
            return n;
        }

        // ---- boatfishcount

        // How many others in this boat have their line out.
        static int LbhAnglers(Boat b, Sim but)
        {
            int n = 0;
            foreach (Sim s in b.GetOccupants())
            {
                if (s == null || s == but || s.InteractionQueue == null) continue;
                FishHere f = s.InteractionQueue.GetCurrentInteraction() as FishHere;
                if (f != null && LbhCounted(f.StandardEntryCalled, sLbhLine.GetValue(f) != null)) n++;
            }
            return n;
        }

        // EA counts him up directly before it makes the line and calls StandardEntry; nothing in between can wait.
        internal static bool LbhCounted(bool entered, bool line) { return entered || line; }

        public class LbhFishHook
        {
            public void Hook()
            {
                try
                {
                    FishHere f = (FishHere)(object)this;
                    SittingInBoat seat = (SittingInBoat)sLbhSeat.GetValue(f);
                    Boat b = seat != null ? seat.Container as Boat : null;
                    if (b != null)
                    {
                        if (!LbhCounted(f.StandardEntryCalled, sLbhLine.GetValue(f) != null))
                        {
                            if (LbhCase("boatfishcount", kLbhBoat)) sLbhSeat.SetValue(f, null);  // EA counts down for whoever noted a seat
                        }
                        else if (b.NumSimsFishing < 1 && LbhCase("boatfishcount", kLbhBoat))
                            sLbhAnglers.SetValue(b, LbhAnglers(b, f.Actor) + 1);  // he fishes, so he counts: an old save, or the boat was reset
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LbhError("boatfishcount", kLbhBoat, e); }
                Orig();
            }
            public void Orig() { }
        }

        public class LbhBoatHook
        {
            public void Hook(Sim a)
            {
                try
                {
                    Boat b = (Boat)(object)this;
                    if (b.NumSimsFishing < 0 && LbhAnglers(b, a) == 0 && LbhCase("boatfishcount", kLbhBoat))
                    {
                        sLbhAnglers.SetValue(b, 0);
                        PatchCounters()[kLbhBoatHealed]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LbhError("boatfishcount", kLbhBoat, e); }
                Orig(a);
            }
            public void Orig(Sim a) { }
        }

        // ---- daycarechildreset

        // The reset has just used up a try whose alarm EA then takes away. Give it back, but not the last one: every row of tries ends.
        internal static int LbhTries(int tries, bool alarmSet) { return alarmSet && tries > 0 && tries < 3 ? tries - 1 : tries; }

        public class LbhKidHook
        {
            public void Hook(Sim s)
            {
                DaycareTransportSituation t = null;
                bool alarm = false;
                try
                {
                    t = (DaycareTransportSituation)(object)this;
                    if (!(t is DaycareChildArriveSituation) && !(t is DaycareChildLeaveSituation)) t = null;
                    else alarm = (AlarmHandle)sLbhRetry.GetValue(t) != AlarmHandle.kInvalidHandle;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { t = null; LbhError("daycarechildreset", kLbhKid, e); }
                Orig(s);
                if (t == null) return;
                try
                {
                    // without a valid child EA's method ends the situation, and the reset is walking the list it stands in
                    if (LbhLeaving() || t.SituationExited || !SimDescription.ValidateSim((ulong)sLbhChild.GetValue(t)) || !LbhCase("daycarechildreset", kLbhKid)) return;
                    sLbhTries.SetValue(t, LbhTries((int)sLbhTries.GetValue(t), alarm));
                    t.OnAttemptFailed();  // EA's own: again in 5 minutes, at most three times, then its own end
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LbhError("daycarechildreset", kLbhKid, e); }
            }
            public void Orig(Sim s) { }
        }
    }
}
