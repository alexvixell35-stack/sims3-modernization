using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.HobbiesSkills.Science;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // An event cancels its own and the Sim's autonomous actions; what the player queued stays and runs afterwards (docs/9000).
    // Fifteen switches, all ON by default. No tuning value changes, NPCs are unchanged. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    // The rule is in one place:
    //   OrdIs      an order of the player: EA's own flag UserDirected (menu clicks and what follows from them)
    //   OrdIn/Out  "this EA method runs for that event": a frame, per task because some of the methods wait
    //   OrdCancel  InteractionQueue.CancelAllInteractions inside a frame leaves the waiting orders alone
    //   OrdPlace   InteractionQueue.AddInteraction puts an event in front of the waiting orders, where EA's
    //              RemoveLowerPriorityInteractions would throw them out
    //   OrdPark    the velvet ropes: orders for the place inside are put aside until the Sim is in (ropesresume), orders for
    //              elsewhere stay in the queue (venueorders)
    //   OrdWaits   a show runs whatever is next in the performer's queue; it does not see the orders that wait behind it
    // Every other caller of CancelAllInteractions (death, arrest, abduction, travel, age-up, fire, resets, NPC roles) has no
    // frame and clears the queue as before.
    public static partial class Fixes
    {
        const int kOrdFirst = 77000, kOrdProtest = 77003, kOrdVenue = 77006, kOrdGuest = 77009, kOrdShow = 77012, kOrdBand = 77015, kOrdThief = 77018, kOrdMishap = 77021, kOrdPet = 77024, kOrdJet = 77027, kOrdFilm = 77030, kOrdEmerg = 77033, kOrdStation = 77036, kOrdPhone = 77039, kOrdRopes = 77042;
        const int kOrdNFirst = 0, kOrdNProtest = 1, kOrdNVenue = 2, kOrdNGuest = 3, kOrdNShow = 4, kOrdNBand = 5, kOrdNThief = 6, kOrdNMishap = 7, kOrdNPet = 8, kOrdNJet = 9, kOrdNFilm = 10, kOrdNEmerg = 11, kOrdNStation = 12, kOrdNPhone = 13;
        static readonly string[] sOrdNames = { "ordersfirst", "protestorders", "venueorders", "guestorders", "showorders", "bandorders", "thieforders", "mishaporders", "petcallorders", "jetpackorders", "filmorders", "emergencyorders", "experimentstation", "capturephone" };

        // What the event does with the Sim:
        const int kOrdModeEnded = 0;  // nothing any more: an order that runs now and is not part of the event goes on too
        const int kOrdModeFirst = 1;  // the Sim is needed at once: the running action stops as in EA, the event's action comes first
        const int kOrdModeLeave = 2;  // the running action stops as in EA, no action comes first; with a lot: only orders for elsewhere stay

        const BindingFlags kOrdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). OrdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool OrdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void OrdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool OrdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        public static Sim sOrdTest;  // forced repro: this NPC counts as a Sim of the player

        delegate bool OrdInsertFn(InteractionInstance entry, int index);
        static readonly MethodInfo sOrdInsert = typeof(InteractionQueue).GetMethod("InsertInteraction", kOrdAll, null, new Type[] { typeof(InteractionInstance), typeof(int) }, null);

        static Type OrdNested(Type outer, string name) { return outer.GetNestedType(name, kOrdAll); }

        static void ApplyQueueOrders()
        {
            bool any = false;
            for (int i = 0; i <= kOrdNEmerg; i++) any |= ShortcutOn(sOrdNames[i]);
            any |= ShortcutOn("ropesresume");
            if (any && OrdHave("ordersfirst", sOrdInsert, "InteractionQueue.InsertInteraction"))
            {
                Patch(typeof(InteractionQueue), "AddInteraction", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(OrdQueueHook), "AddHook", "AddOrig");  // for ordersfirst
                Patch(typeof(InteractionQueue), "CancelAllInteractions", Type.EmptyTypes, typeof(OrdQueueHook), "AllHook", "AllOrig");  // for protestorders
            }
            if (any)
            {
                World.OnWorldQuitEventHandler -= OrdQuitClear;
                World.OnWorldQuitEventHandler += OrdQuitClear;
            }
            if (ShortcutOn("protestorders"))
            {
                Patch(typeof(ImprovedProtestSituation.BaseProtest), "Dispose", Type.EmptyTypes, typeof(OrdProDispose), "Hook", "Orig");
                Patch(typeof(ImprovedProtestSituation), "CleanUp", Type.EmptyTypes, typeof(OrdProClean), "Hook", "Orig");
                Patch(typeof(ImprovedProtestSituation), "PulseOneShot", Type.EmptyTypes, typeof(OrdProPulse), "Hook", "Orig");
                Patch(typeof(ImprovedProtestSituation), "StartProtestCallback", Type.EmptyTypes, typeof(OrdProStart), "Hook", "Orig");
                Patch(typeof(ImprovedProtestSituation.ProtestOutcomeVictory), "Init", new Type[] { typeof(ImprovedProtestSituation) }, typeof(OrdProWin), "Hook", "Orig");
                Patch(typeof(ImprovedProtestSituation.ProtestOutcomeBrokenUpByPolice.PoliceGoToProtesttLocation), "ReactToPoliceman", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(OrdProPolice), "Hook", "Orig");
            }
            if (ShortcutOn("venueorders"))
            {
                Patch(typeof(VenueFlowUtility), "Close", new Type[] { typeof(Lot), typeof(bool), typeof(string) }, typeof(OrdVenClose), "Hook", "Orig");
                Patch(typeof(Bartending.BartendingVenueHelper), "Close", new Type[] { typeof(Lot), typeof(bool), typeof(string) }, typeof(OrdVenBar), "Hook", "Orig");
            }
            if (ShortcutOn("venueorders") || ShortcutOn("ropesresume"))
                Patch(typeof(VelvetRopes.EmergencyExit), "Run", Type.EmptyTypes, typeof(OrdVenRopes), "Hook", "Orig");  // for venueorders
            if (ShortcutOn("ropesresume") && OrdHave("ropesresume", sOrdPortal1, "VelvetRopes1x1PortalComponent") && OrdHave("ropesresume", sOrdPortal2, "VelvetRopes2x1PortalComponent"))
            {
                Patch(sOrdPortal1, "OnApproachingPortalObject", new Type[] { typeof(Sim) }, typeof(OrdRope1Hook), "StopHook", "StopOrig");
                Patch(sOrdPortal2, "OnApproachingPortalObject", new Type[] { typeof(Sim) }, typeof(OrdRope2Hook), "StopHook", "StopOrig");
                Patch(typeof(VelvetRopes.GoThroughRopes), "Run", Type.EmptyTypes, typeof(OrdRopeInHook), "InHook", "InOrig");
            }
            if (ShortcutOn("guestorders"))
            {
                Patch(OrdNested(typeof(VisitSituation), "GuestLeftAlone"), "AddInteractionToGoOutside", Type.EmptyTypes, typeof(OrdGstAlone), "Hook", "Orig");
                Patch(typeof(ResortManager), "ForceSimToLeaveInaccessibleRoom", new Type[] { typeof(Sim) }, typeof(OrdGstRoom), "Hook", "Orig");
                Patch(typeof(ShooNeighborPet), "PostShoo", Type.EmptyTypes, typeof(OrdGstPet), "Hook", "Orig");
            }
            if (ShortcutOn("showorders") && OrdHave("showorders", sOrdInsert, "InteractionQueue.InsertInteraction") && OrdHave("showorders", sOrdShow, "ShowStage.PerformTheShow"))
            {
                // the four that keep the orders out of the show go in first: without them the orders must not be kept
                bool safe = Patch(typeof(InteractionQueue), "GetNextInteraction", Type.EmptyTypes, typeof(OrdShwNext), "NextHook", "NextOrig")
                    && Patch(sOrdShow, "QueueAutonomousStageInteraction", Type.EmptyTypes, typeof(OrdShwAuto), "AutoHook", "AutoOrig")
                    && Patch(typeof(SingerCareer.PerformSong), "AnimationFinishedCallback", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(OrdShwSong), "SongHook", "SongOrig")
                    && Patch(typeof(InteractionQueue), "OnReset", Type.EmptyTypes, typeof(OrdShwReset), "ResetHook", "ResetOrig");
                if (safe) Patch(typeof(ShowStage.SetupStage), "StartTheShow", Type.EmptyTypes, typeof(OrdShwStart), "Hook", "Orig");
            }
            if (ShortcutOn("bandorders"))
            {
                Patch(typeof(BandInstrumentSituation.JoinJammingSession), "PushJamInteraction", new Type[] { typeof(Sim) }, typeof(OrdBndJam), "Hook", "Orig");
                Patch(typeof(RabbitHole.TurnInAtRabbitHole), "PushFollowersToRabbitHole", Type.EmptyTypes, typeof(OrdBndGig), "Hook", "Orig");
                Patch(typeof(SocialCallback), "OnScoutTributeFriendlyCompleted", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(OrdBndBot), "Hook", "Orig");
            }
            if (ShortcutOn("thieforders"))
            {
                Patch(OrdNested(typeof(Dryer), "StealCleanLaundry"), "Run", Type.EmptyTypes, typeof(OrdThfDryer), "Hook", "Orig");
                Patch(OrdNested(typeof(WashingMachine), "TossClothesOnFloor"), "Run", Type.EmptyTypes, typeof(OrdThfWasher), "Hook", "Orig");
            }
            if (ShortcutOn("mishaporders"))
            {
                Patch(typeof(GroupScienceStation), "OnEpicFailure", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(OrdMisScience), "Hook", "Orig");
                Patch(typeof(InventingSkill.Detonate_Setup), "PushReactionOnNearbySims", Type.EmptyTypes, typeof(OrdMisBlast), "Hook", "Orig");
                Patch(typeof(Sim), "PushGetStruckByLightning", Type.EmptyTypes, typeof(OrdMisBolt), "Hook", "Orig");
                Patch(typeof(OccultFrankenstein), "PushFrankensteinShortOut", new Type[] { typeof(Sim) }, typeof(OrdMisShort), "Hook", "Orig");
                Patch(typeof(BuffDazed), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(OrdMisDazed), "Hook", "Orig");
                Patch(typeof(BuffBatteriesDepleted), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(OrdMisPower), "Hook", "Orig");
                Patch(typeof(BuffBatteriesDepleted.ForcedPowerDown), "Run", Type.EmptyTypes, typeof(OrdMisWake), "RunHook", "RunOrig");
                Patch(typeof(BuffHerbNausea.BuffInstanceHerbNausea), "AlarmCallback", Type.EmptyTypes, typeof(OrdMisSick), "Hook", "Orig");
                Patch(typeof(GhostHunter.GhostHunterJob), "OnReactToFight", new Type[] { typeof(Sim), typeof(ReactionBroadcaster) }, typeof(OrdMisFight), "Hook", "Orig");
                Patch(typeof(TimePortal), "MakeNearbySimsReact", new Type[] { typeof(List<Sim>) }, typeof(OrdMisPortal), "Hook", "Orig");
                Patch(typeof(OccultWerewolf), "OnRemoval", new Type[] { typeof(SimDescription) }, typeof(OrdMisWolf), "Hook", "Orig");
            }
            if (ShortcutOn("petcallorders"))
            {
                Patch(typeof(PetBowl.FeedPet), "Run", Type.EmptyTypes, typeof(OrdPetFeed), "Hook", "Orig");
                Patch(typeof(ShooFromFood), "PostShoo", Type.EmptyTypes, typeof(OrdPetShoo), "Hook", "Orig");
            }
            if (ShortcutOn("jetpackorders"))
                Patch(typeof(Jetpack.FlyToLot), "Run", Type.EmptyTypes, typeof(OrdJetFly), "Hook", "Orig");
            if (ShortcutOn("filmorders"))
                Patch(typeof(Film.ShootBRoll), "LoopUpdate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(OrdFlmShot), "Hook", "Orig");
            if (ShortcutOn("emergencyorders"))
                Patch(typeof(FirefighterEmergencySituation), "CleanUp", Type.EmptyTypes, typeof(OrdEmgClean), "Hook", "Orig");
            if (ShortcutOn("experimentstation"))
                Patch(typeof(InteractionInstance), "CallCallbackOnStart", new Type[] { typeof(Sim) }, typeof(OrdStartHook), "StartHook", "StartOrig");
            if (ShortcutOn("capturephone"))
            {
                Patch(typeof(Phone), "GetStateMachine", new Type[] { typeof(Sim), typeof(Phone.SmcEntryType), typeof(IGameObject).MakeByRefType() }, typeof(OrdHandsetHook), "HandsetHook", "HandsetOrig");
                Patch(typeof(Phone.CaptureTheMoment), "Run", Type.EmptyTypes, typeof(OrdCaptureHook), "RunHook", "RunOrig");
            }
        }

        // ---- the rule: pure part (also used by the check) ------------------------------------------------------------------

        // May the order stay in the queue? running = its action has begun (or belongs to the one that has).
        internal static bool OrdKeep(int mode, bool order, bool partOfEvent, bool running)
        {
            return order && !partOfEvent && (!running || mode == kOrdModeEnded);
        }

        // Is this an urgent action before which EA must clear the queue? Fire, birth, aging, death and travel come with these levels.
        internal static bool OrdMustClear(int level)
        {
            return level == (int)InteractionPriorityLevel.Fire || level == (int)InteractionPriorityLevel.Pregnancy || level == (int)InteractionPriorityLevel.Aging
                || level == (int)InteractionPriorityLevel.MaxDeath || level == (int)InteractionPriorityLevel.ESRB;
        }

        // ---- the rule: on the queue ----------------------------------------------------------------------------------------

        // One EA method that runs for an event. kept: the Sims whose orders stayed in the queue. The hook itself holds only the number:
        // a save cannot write an object of ours in a waiting frame. After a load there is no record: EA's own way.
        public sealed class OrdFrame
        {
            public long Hold;  // SaveHold
            public ObjectGuid Task;
            public int Part, Mode;
            public Lot Lot;
            public Type Own;
            public List<Sim> Kept;
            public VelvetRopes Ropes;  // the way back out through these ropes
        }

        static readonly List<OrdFrame> sOrdFrames = new List<OrdFrame>();

        public static long OrdIn(int part, int mode, Lot lot, Type own) { return OrdAdd(part, mode, lot, own).Hold; }

        public static long OrdInRopes(InteractionInstance way)
        {
            OrdFrame f = OrdAdd(kOrdNVenue, kOrdModeEnded, way.InstanceActor.LotCurrent, null);
            f.Ropes = way.Target as VelvetRopes;
            return f.Hold;
        }

        static OrdFrame OrdAdd(int part, int mode, Lot lot, Type own)
        {
            OrdFrame f = new OrdFrame();
            f.Task = Simulator.CurrentTask; f.Part = part; f.Mode = mode; f.Lot = lot; f.Own = own;
            if (sOrdFrames.Count > 64) sOrdFrames.Clear();  // tasks that were destroyed while they waited
            f.Hold = SaveHold.Put(f);
            sOrdFrames.Add(f);
            return f;
        }

        public static void OrdOut(long hold)
        {
            for (int i = sOrdFrames.Count - 1; i >= 0; i--) if (sOrdFrames[i].Hold == hold) sOrdFrames.RemoveAt(i);
            SaveHold.Drop(hold);
        }

        static OrdFrame OrdNow()
        {
            if (sOrdFrames.Count == 0) return null;
            ObjectGuid task = Simulator.CurrentTask;
            for (int i = sOrdFrames.Count - 1; i >= 0; i--) if (sOrdFrames[i].Task == task) return sOrdFrames[i];
            return null;
        }

        static bool OrdPlayer(Sim s) { return s != null && !s.HasBeenDestroyed && (s.IsSelectable || s == sOrdTest); }

        static bool OrdIs(InteractionInstance i) { return i != null && !i.Cancelled && i.GetInteractionParameters().UserDirected; }

        static Type OrdOuter(object o)
        {
            Type t = o.GetType();
            while (t.DeclaringType != null) t = t.DeclaringType;
            return t;
        }

        // Is this order part of what ends, or tied to the place the Sim has to leave?
        static bool OrdPart(OrdFrame f, InteractionInstance i, Sim s)
        {
            if (f.Own != null && OrdOuter(i) == f.Own) return true;
            if (f.Lot == null) return false;
            if (f.Mode == kOrdModeEnded && i.Target != null)
            {
                if (i.Target == s) return false;
                if (i.Target.InInventory && i.Target.ItemComp != null && i.Target.ItemComp.InventoryParent != null && i.Target.ItemComp.InventoryParent.Owner == s) return false;  // in his pocket: works anywhere
            }
            return i.GetTargetLot() == f.Lot;
        }

        static readonly FieldInfo sOrdLocked = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kOrdAll);

        // Has the first entry begun (walking there counts)? EA's IsRunning(entry, true) is no answer: it says yes to any first entry.
        static bool OrdBegun(InteractionQueue q) { return (bool)sOrdLocked.GetValue(q); }

        static int OrdFind(List<InteractionInstance> l, List<ulong> ids)
        {
            int n = 0;
            foreach (InteractionInstance i in l) if (i != null && !i.Cancelled && ids.Contains(i.Id)) n++;
            return n;
        }

        // True: done here, with the player's orders left in the queue. False: EA's loop clears everything.
        static bool OrdCancel(InteractionQueue q)
        {
            OrdFrame f = OrdNow();
            List<InteractionInstance> l = f != null ? q.InteractionList as List<InteractionInstance> : null;
            if (l == null || l.Count == 0 || l[0] == null) return false;
            Sim s = l[0].InstanceActor;
            if (!OrdPlayer(s)) return false;
            if (f.Ropes != null) foreach (InteractionInstance i in l) if (OrdIs(i) && OrdPart(f, i, s)) OrdPark(f.Ropes, s, i);
            bool runs = OrdBegun(q);
            ulong group = l[0].GroupId;
            bool headStays = runs && OrdKeep(f.Mode, OrdIs(l[0]), OrdPart(f, l[0], s), true);
            List<ulong> keep = new List<ulong>();
            for (int i = 0; i < l.Count; i++)
                if (runs && (i == 0 || l[i].GroupId == group) ? headStays : OrdKeep(f.Mode, OrdIs(l[i]), OrdPart(f, l[i], s), false)) keep.Add(l[i].Id);
            int would = kOrdFirst + 3 * f.Part;
            if (keep.Count == 0 || !OrdTry(sOrdNames[f.Part], would)) return false;
            for (int i = l.Count - 1; i >= 0; i--) if (i < l.Count && !keep.Contains(l[i].Id)) q.CancelNthInteraction(i);
            if (f.Kept == null) f.Kept = new List<Sim>();
            f.Kept.Add(s);
            OrdDone(OrdFind(l, keep) > 0, would);
            return true;
        }

        static readonly Type sOrdFollow = OrdNested(typeof(Sim), "FollowParent");

        // EA sends a child home, or to a grown-up, because of the curfew (Sim.EnforceChildCurfew). The orders have to go as in EA: each
        // one that stayed would lead him out again once he is home, and EA would turn him back every time.
        static bool OrdCurfew(InteractionInstance e, Sim s, InteractionPriorityLevel level)
        {
            return level == InteractionPriorityLevel.High && !e.CancellableByPlayer && !e.Autonomous && (e is GoHome || e.GetType() == sOrdFollow)
                && s.IsHuman && s.SimDescription.Child && SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, Sim.ChildStartCurfewHour, Sim.ChildEndCurfewHour);
        }

        // Where an action that EA adds at the end goes instead; -1 = where EA puts it. saved = the first order that EA would throw out.
        static int OrdPlace(InteractionQueue q, InteractionInstance e, bool next, out InteractionInstance saved, out bool first)
        {
            saved = null; first = false;
            Sim s = e != null ? e.InstanceActor : null;
            if (s == null || !(s.IsSelectable || s == sOrdTest) || q.Count == 0) return -1;
            List<InteractionInstance> l = q.InteractionList as List<InteractionInstance>;
            if (l == null || OrdIs(e)) return -1;
            OrdFrame f = OrdNow();
            first = f != null && f.Mode == kOrdModeFirst && f.Kept != null && f.Kept.Contains(s);
            InteractionPriority p = e.GetPriority();
            if (!first && (next || p.Level <= InteractionPriorityLevel.UserDirected || OrdMustClear((int)p.Level) && !(e.GetType() == sOrdContraction)
                || OrdCurfew(e, s, p.Level) || e is Sim.ClothesSpin)) return -1;  // ClothesSpin: the guest's meal follows later at the end of the queue
            if (!first) { Type o = OrdOuter(e); if (o == typeof(SimArrestSituation) || o == typeof(CaughtSituation) || o == typeof(PoliceSituation)) return -1; }
            int at = -1;
            InteractionPriority top = p;
            for (int i = OrdBegun(q) ? 1 : 0; i < l.Count; i++)
            {
                InteractionInstance x = l[i];
                if (!OrdIs(x) || x.MustRun || x.GroupId == e.GroupId) continue;
                if (first) { if (x.GetPriority().CompareTo(top) > 0) top = x.GetPriority(); }
                else if (p.CompareTo(x.GetPriority()) <= 0 || e.PartOfGoHereSituation && x.PartOfGoHereSituation) continue;
                if (at < 0) { at = i; saved = x; }
            }
            if (first && at >= 0 && top.CompareTo(p) > 0) e.SetPriority(top);  // EA cleared the queue for it: it may not lose to the orders now
            return first && next ? -1 : at;
        }

        static void OrdFailed() { OrdFrame f = OrdNow(); PatchCounters()[kOrdFirst + 3 * (f != null ? f.Part : 0) + 2]++; }

        static readonly Type sOrdContraction = OrdNested(typeof(Pregnancy), "ReactToContraction");

        public class OrdQueueHook
        {
            public bool AddHook(InteractionInstance entry, bool ForceNext)
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                InteractionInstance saved = null;
                int at = -1;
                bool on = false, scoped = false;
                try
                {
                    if (sOrdParked.Count > 0) OrdForget(entry);
                    if (!ForceNext && (at = OrdShowPlace(q, entry)) >= 0) on = scoped = true;  // an act of the show, or its end
                    else
                    at = OrdPlace(q, entry, ForceNext, out saved, out scoped);
                    on = at >= 0 && (scoped || ShortcutOn("ordersfirst"));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOrdFirst + 2]++; }
                if (at < 0) return AddOrig(entry, ForceNext);
                bool r = on ? ((OrdInsertFn)Bind(typeof(OrdInsertFn), q, sOrdInsert))(entry, at) : AddOrig(entry, ForceNext);
                if (r && !scoped)  // the frame's own switch counts the orders it kept
                {
                    bool there = q.HasInteraction(saved) && !saved.Cancelled;
                    if (on) OrdDone(there, kOrdFirst);
                    else if (!there) PatchCounters()[kOrdFirst]++;
                }
                return r;
            }
            public bool AddOrig(InteractionInstance entry, bool ForceNext) { return false; }

            public void AllHook()
            {
                bool done = false;
                try { done = OrdCancel((InteractionQueue)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { OrdFailed(); }
                if (!done) AllOrig();
            }
            public void AllOrig() { }
        }

        // ---- a show and the orders behind it (showorders) --------------------------------------------------------------------
        // ShowStage.PerformTheShow.PerformLoop runs the next entry of the queue as a part of the show, without a Test; a song ends
        // when any entry follows it; the performer acts on his own only when nothing else is in the queue; the end of the gig is
        // added at the end, with a priority that throws out every order. EA empties the queue for that reason. The orders stay in
        // EA's own list, at its end (visible, cancellable, saved with the game), and only the show does not see them.

        static readonly Type sOrdShow = OrdNested(typeof(ShowStage), "PerformTheShow");

        // An order that has to wait for the end of the show. Acts, stage controls and "finish the show" are IUsableDuringShow, EA's own
        // mark for what may be used during a show. What EA pushes itself (a birthday, for example) is no order: it runs as before.
        static bool OrdWaits(InteractionInstance i) { return OrdIs(i) && !(i.InteractionDefinition is IUsableDuringShow); }

        // The queue of a Sim whose show is on, else null. One look at the list, so it holds after a load too.
        static List<InteractionInstance> OrdShowQueue(InteractionQueue q)
        {
            List<InteractionInstance> l = q != null ? q.InteractionList as List<InteractionInstance> : null;
            return l != null && l.Count > 1 && l[0] != null && l[0].GetType() == sOrdShow && ShortcutOn("showorders") ? l : null;
        }

        // Takes the waiting orders behind entry `after` out of the list, in their order.
        static List<InteractionInstance> OrdTake(List<InteractionInstance> l, int after)
        {
            List<InteractionInstance> t = null;
            for (int i = after + 1; i < l.Count; )
            {
                if (!OrdWaits(l[i])) { i++; continue; }
                if (t == null) t = new List<InteractionInstance>();
                t.Add(l[i]);
                l.RemoveAt(i);
            }
            return t;
        }

        // An act or the end of the show goes in front of the waiting orders; -1 = EA's way.
        static int OrdShowPlace(InteractionQueue q, InteractionInstance e)
        {
            if (e == null || !(e.InteractionDefinition is IUsableDuringShow)) return -1;
            List<InteractionInstance> l = OrdShowQueue(q);
            List<InteractionInstance> t = l != null ? OrdTake(l, 0) : null;
            if (t == null) return -1;
            l.AddRange(t);
            return l.Count - t.Count;
        }

        public class OrdShwNext
        {
            public InteractionInstance NextHook()
            {
                InteractionInstance r = NextOrig();
                if (r == null || !OrdWaits(r)) return r;
                List<InteractionInstance> l = OrdShowQueue((InteractionQueue)(object)this);
                if (l == null) return r;
                for (int i = 2; i < l.Count; i++) if (l[i] != null && !OrdWaits(l[i])) return l[i];
                return null;  // to the show the queue is empty
            }
            public InteractionInstance NextOrig() { return null; }
        }

        // EA lets the performer act on his own only when the show is the only entry. No yield in here.
        public class OrdShwAuto
        {
            public void AutoHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                List<InteractionInstance> l = null, t = null;
                try
                {
                    ShowStage s = i.Target as ShowStage;
                    if (s != null && i.InstanceActor != null && s.PerformingSim == i.InstanceActor) l = OrdShowQueue(i.InstanceActor.InteractionQueue);
                    if (l != null) t = OrdTake(l, 0);
                }
                catch (Exception) { PatchCounters()[kOrdShow + 2]++; }
                try { AutoOrig(); }
                finally { if (t != null) { l.AddRange(t); i.InstanceActor.InteractionQueue.FireQueueChanged(); } }
            }
            public void AutoOrig() { }
        }

        // A song looks at the entry behind it when a part of it is over, and ends when there is one. The orders stand in front of
        // the song while EA looks. EA goes on to sing the next part from here, so this waits; a reset or a save in that time finds
        // all orders in the list.
        public class OrdShwSong
        {
            public void SongHook(StateMachineClient smc, IEvent evt)
            {
                List<InteractionInstance> l = null;
                try
                {
                    InteractionInstance song = (InteractionInstance)(object)this;
                    l = OrdShowQueue(song.InstanceActor.InteractionQueue);
                    int at = l != null ? l.IndexOf(song) : -1;
                    List<InteractionInstance> t = at > 0 ? OrdTake(l, at) : null;
                    if (t == null) l = null;
                    else l.InsertRange(at, t);
                }
                catch (Exception) { PatchCounters()[kOrdShow + 2]++; }
                try { SongOrig(smc, evt); }
                finally
                {
                    if (l != null && l.Count > 1 && l[0] != null && l[0].GetType() == sOrdShow)
                    {
                        List<InteractionInstance> t = OrdTake(l, 0);
                        if (t != null) l.AddRange(t);
                    }
                }
            }
            public void SongOrig(StateMachineClient smc, IEvent evt) { }
        }

        // The performer is reset during the show (stuck, or the show stopped with an error): what is running goes, the orders behind
        // it never began and stay. A reset outside a show clears the queue as before.
        public class OrdShwReset
        {
            public void ResetHook()
            {
                InteractionQueue q = (InteractionQueue)(object)this;
                List<InteractionInstance> l = null, t = null;
                Sim s = null;
                try
                {
                    l = q.InteractionList as List<InteractionInstance>;
                    if (l != null && l.Count > 1 && l[0] != null && (l[0].GetType() == sOrdShow || l[0] is ShowStage.PerformTheShowAsDJ) && ShortcutOn("showorders"))
                    {
                        s = l[0].InstanceActor;
                        if (OrdPlayer(s) && !s.IsDying()) t = OrdTake(l, 0);
                    }
                }
                catch (Exception) { PatchCounters()[kOrdShow + 2]++; }
                try { ResetOrig(); }
                finally { if (t != null) { l.AddRange(t); q.FireQueueChanged(); } }
            }
            public void ResetOrig() { }
        }

        // ---- the events ----------------------------------------------------------------------------------------------------

        public class OrdProDispose
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNProtest, kOrdModeEnded, null, typeof(ImprovedProtestSituation));
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdProClean
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNProtest, kOrdModeEnded, null, typeof(ImprovedProtestSituation));
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdProPulse
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNProtest, kOrdModeEnded, null, typeof(ImprovedProtestSituation));
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdProStart
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNProtest, kOrdModeFirst, null, typeof(ImprovedProtestSituation));
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdProWin
        {
            public void Hook(ImprovedProtestSituation parent)
            {
                long f = OrdIn(kOrdNProtest, kOrdModeFirst, null, typeof(ImprovedProtestSituation));
                try { Orig(parent); }
                finally { OrdOut(f); }
            }
            public void Orig(ImprovedProtestSituation parent) { }
        }

        public class OrdProPolice
        {
            public void Hook(Sim s, ReactionBroadcaster broadcaster)
            {
                long f = OrdIn(kOrdNProtest, kOrdModeFirst, null, typeof(ImprovedProtestSituation));
                try { Orig(s, broadcaster); }
                finally { OrdOut(f); }
            }
            public void Orig(Sim s, ReactionBroadcaster broadcaster) { }
        }

        public class OrdVenClose
        {
            public bool Hook(Lot lot, bool hasShownTns, string tnsMessage)
            {
                long f = OrdIn(kOrdNVenue, kOrdModeEnded, lot, null);
                try { return Orig(lot, hasShownTns, tnsMessage); }
                finally { OrdOut(f); }
            }
            public bool Orig(Lot lot, bool hasShownTns, string tnsMessage) { return false; }
        }

        public class OrdVenBar
        {
            public bool Hook(Lot lot, bool hasShownTns, string tnsMessage)
            {
                long f = OrdIn(kOrdNVenue, kOrdModeEnded, lot, null);
                try { return Orig(lot, hasShownTns, tnsMessage); }
                finally { OrdOut(f); }
            }
            public bool Orig(Lot lot, bool hasShownTns, string tnsMessage) { return false; }
        }

        public class OrdVenRopes
        {
            public bool Hook()
            {
                long f = OrdInRopes((InteractionInstance)(object)this);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        // ---- the velvet ropes (ropesresume) --------------------------------------------------------------------------------
        // The ropes stop a Sim who is not on the list and cancel the order that led him there; the way back out cancels the rest.
        // Left in the queue, these orders would only lead to the ropes again. So they are put aside, for this Sim and this venue,
        // and given again as soon as he is inside: after a bribe, a pass, sneaking in, or when somebody of his group got in (then
        // the group may enter). A new order of the player, or EA's own two hours without one (Lot.kTimeToWaitForInstructions),
        // forgets them. Not kept in a save.

        public sealed class OrdParked { public Sim Sim; public VelvetRopes Ropes; public DateAndTime Since; public List<InteractionInstance> Orders = new List<InteractionInstance>(); }
        static readonly List<OrdParked> sOrdParked = new List<OrdParked>();

        static readonly Type sOrdPortal1 = OrdNested(typeof(VelvetRopes1x1), "VelvetRopes1x1PortalComponent"), sOrdPortal2 = OrdNested(typeof(VelvetRopes2x1), "VelvetRopes2x1PortalComponent");

        static void OrdQuitClear(object sender, EventArgs e) { sOrdParked.Clear(); sOrdFrames.Clear(); }

        // Asking, bribing, sneaking in, going through: these belong to the way in.
        static bool OrdDoor(InteractionInstance i)
        {
            if (OrdOuter(i) == typeof(VelvetRopes)) return true;
            Sim t = i.Target as Sim;
            return t != null && t.SimDescription != null && t.SimDescription.HasActiveRole && t.SimDescription.AssignedRole.Type == Sims3.Gameplay.Roles.Role.RoleType.Bouncer;
        }

        static OrdParked OrdParkedOf(Sim s)
        {
            foreach (OrdParked p in sOrdParked) if (p.Sim == s) return p;
            return null;
        }

        // i: an order that is about to be cancelled. The cancelled one cannot run again, so a new one of the same kind is kept.
        public static void OrdPark(VelvetRopes ropes, Sim s, InteractionInstance i)
        {
            if (!OrdPlayer(s) || OrdDoor(i)) return;
            OrdParked p = OrdParkedOf(s);
            if (p != null && p.Ropes != ropes) { sOrdParked.Remove(p); p = null; }
            if (p == null) { p = new OrdParked(); p.Sim = s; p.Ropes = ropes; sOrdParked.Add(p); }
            foreach (InteractionInstance had in p.Orders) if (had.InteractionDefinition == i.InteractionDefinition && had.Target == i.Target) return;
            InteractionInstance again = i.Clone();
            if (i.SelectedObjects != null) again.SelectedObjects = i.SelectedObjects;
            p.Since = SimClock.CurrentTime();
            p.Orders.Add(again);
        }

        // The player wants something else now.
        static void OrdForget(InteractionInstance entry)
        {
            if (!OrdIs(entry) || OrdDoor(entry)) return;
            OrdParked p = OrdParkedOf(entry.InstanceActor);
            if (p != null) sOrdParked.Remove(p);
        }

        static void OrdResume(Sim s, VelvetRopes ropes)
        {
            OrdParked p = OrdParkedOf(s);
            if (p == null || p.Ropes != ropes) return;
            sOrdParked.Remove(p);
            if (s.HasBeenDestroyed || s.LotCurrent != ropes.LotCurrent || SimClock.ElapsedTime(TimeUnit.Hours, p.Since) > Lot.kTimeToWaitForInstructions) return;
            int n = 0, there = 0;
            foreach (InteractionInstance i in p.Orders)
            {
                if (!i.Test()) continue;  // "visit this lot" is done: he is here
                if (n++ == 0 && !OrdTry("ropesresume", kOrdRopes)) return;
                if (s.InteractionQueue.Add(i) && s.InteractionQueue.HasInteraction(i)) there++;
            }
            if (n > 0) OrdDone(there == n, kOrdRopes);
        }

        // s is inside. Members of his group who were stopped too may follow him now (CanSimEnter asks for one member who may enter).
        public static void OrdRopesIn(VelvetRopes ropes, Sim s)
        {
            if (sOrdParked.Count == 0) return;
            OrdResume(s, ropes);
            GroupingSituation g = s.GetSituationOfType<GroupingSituation>();
            if (g != null) foreach (Sim m in new List<Sim>(g.Participants)) if (m != s && ropes.CanSimEnter(m.SimDescription, false)) OrdResume(m, ropes);
        }

        // before: what the Sim was doing when he came to the ropes, null when it was no order of the player.
        static InteractionInstance OrdComing(Sim s)
        {
            InteractionInstance i = s != null && s.InteractionQueue != null ? s.InteractionQueue.GetHeadInteraction() : null;
            return OrdPlayer(s) && OrdIs(i) ? i : null;
        }

        static void OrdStopped(object portal, Sim s, InteractionInstance before)
        {
            try
            {
                VelvetRopes r = ((Sims3.Gameplay.ObjectComponents.PortalComponent)portal).Owner as VelvetRopes;
                if (r != null && before.Cancelled) OrdPark(r, s, before);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kOrdRopes + 2]++; }
        }

        public class OrdRope1Hook
        {
            public bool StopHook(Sim sim)
            {
                InteractionInstance before = OrdComing(sim);
                bool r = StopOrig(sim);
                if (!r && before != null) OrdStopped(this, sim, before);
                return r;
            }
            public bool StopOrig(Sim sim) { return false; }
        }

        public class OrdRope2Hook
        {
            public bool StopHook(Sim sim)
            {
                InteractionInstance before = OrdComing(sim);
                bool r = StopOrig(sim);
                if (!r && before != null) OrdStopped(this, sim, before);
                return r;
            }
            public bool StopOrig(Sim sim) { return false; }
        }

        public class OrdRopeInHook
        {
            public bool InHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Sim s = i.InstanceActor;
                VelvetRopes ropes = i.Target as VelvetRopes;
                bool r = InOrig();  // walks
                try { if (sOrdParked.Count > 0 && s != null && ropes != null && !s.HasBeenDestroyed && ropes.IsSimExiting(s)) OrdRopesIn(ropes, s); }  // "exiting" is EA's word for: in the room behind the ropes
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOrdRopes + 2]++; }
                return r;
            }
            public bool InOrig() { return false; }
        }

        public class OrdGstAlone
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNGuest, kOrdModeLeave, ((Situation)(object)this).Lot, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdGstRoom
        {
            public void Hook(Sim sim)
            {
                long f = OrdIn(kOrdNGuest, kOrdModeFirst, null, null);
                try { Orig(sim); }
                finally { OrdOut(f); }
            }
            public void Orig(Sim sim) { }
        }

        public class OrdGstPet
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNGuest, kOrdModeLeave, ((InteractionInstance)(object)this).InstanceActor.LotHome, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdShwStart
        {
            public bool Hook()
            {
                long f = OrdIn(kOrdNShow, kOrdModeFirst, null, null);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        public class OrdBndJam
        {
            public bool Hook(Sim invitee)
            {
                long f = OrdIn(kOrdNBand, kOrdModeFirst, null, null);
                try { return Orig(invitee); }
                finally { OrdOut(f); }
            }
            public bool Orig(Sim invitee) { return false; }
        }

        public class OrdBndGig
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNBand, kOrdModeFirst, null, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdBndBot
        {
            public static void Hook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                long f = OrdIn(kOrdNBand, kOrdModeFirst, null, null);
                try { Orig(actor, target, interaction, topic, i); }
                finally { OrdOut(f); }
            }
            public static void Orig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class OrdThfDryer
        {
            public bool Hook()
            {
                long f = OrdIn(kOrdNThief, kOrdModeFirst, null, null);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        public class OrdThfWasher
        {
            public bool Hook()
            {
                long f = OrdIn(kOrdNThief, kOrdModeFirst, null, null);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        public class OrdMisScience
        {
            public void Hook(StateMachineClient sender, IEvent evt)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(sender, evt); }
                finally { OrdOut(f); }
            }
            public void Orig(StateMachineClient sender, IEvent evt) { }
        }

        public class OrdMisBlast
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdMisBolt
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdMisShort
        {
            public static void Hook(Sim frankenstein)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(frankenstein); }
                finally { OrdOut(f); }
            }
            public static void Orig(Sim frankenstein) { }
        }

        public class OrdMisDazed
        {
            public void Hook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(bm, bi, travelReaddition); }
                finally { OrdOut(f); }
            }
            public void Orig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        public class OrdMisPower
        {
            public void Hook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(bm, bi, travelReaddition); }
                finally { OrdOut(f); }
            }
            public void Orig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        // A Plumbot who gets up after his battery was empty. EA's queue is empty then and he looks for power; with kept orders he
        // would work on and fall down again. So while EA's own moodlet says that the battery is low, charging comes first.
        internal static bool OrdPower(bool low, int orders, bool oneCharges) { return low && orders > 0 && !oneCharges; }

        static void OrdChargeFirst(Sim s)
        {
            List<InteractionInstance> l = OrdPlayer(s) && s.InteractionQueue != null ? s.InteractionQueue.InteractionList as List<InteractionInstance> : null;
            if (l == null) return;
            InteractionInstance order = null;
            int orders = 0;
            bool charges = false;
            for (int i = 1; i < l.Count; i++)
            {
                if (!OrdIs(l[i])) continue;
                if (orders++ == 0) order = l[i];
                charges |= l[i].SatisfiesCommodity(CommodityKind.BatteryPower);
            }
            if (!OrdPower(s.BuffManager.HasElement(BuffNames.BatteriesRunningLow) || s.BuffManager.HasElement(BuffNames.BatteriesDepleted), orders, charges)) return;
            InteractionInstance best = null;
            float near = float.MaxValue;
            foreach (BotChargingStation b in s.LotCurrent == null || s.LotCurrent.IsWorldLot ? new BotChargingStation[0] : s.LotCurrent.GetObjects<BotChargingStation>())
            {
                float d = b.InUse ? float.MaxValue : b.GetDistanceToObject(s);
                if (d >= near) continue;
                InteractionInstance i = BotChargingStation.Recharge.Singleton.CreateInstance(b, s, order.GetPriority(), true, true);
                if (i == null || !i.Test()) continue;  // EA's test: another bot's station is not for him
                best = i; near = d;
            }
            if (best == null)  // no free station here: what EA's own search finds
            {
                best = s.Autonomy.FindBestActionForCommodityOnLot(CommodityKind.BatteryPower, s.LotCurrent, AutonomySearchType.BuffAutoSolve);
                if (best == null || best.Target is BotChargingStation && best.Target.InUse) return;
                best.SetPriority(order.GetPriority());
            }
            OrdDone(s.InteractionQueue.AddNext(best) && s.InteractionQueue.HasInteraction(order), kOrdMishap);
        }

        public class OrdMisWake
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try { OrdChargeFirst(((InteractionInstance)(object)this).InstanceActor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOrdMishap + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class OrdMisSick
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdMisFight
        {
            public static void Hook(Sim actor, ReactionBroadcaster broadcaster)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(actor, broadcaster); }
                finally { OrdOut(f); }
            }
            public static void Orig(Sim actor, ReactionBroadcaster broadcaster) { }
        }

        public class OrdMisPortal
        {
            public void Hook(List<Sim> simsThatShouldNotReact)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeFirst, null, null);
                try { Orig(simsThatShouldNotReact); }
                finally { OrdOut(f); }
            }
            public void Orig(List<Sim> simsThatShouldNotReact) { }
        }

        public class OrdMisWolf
        {
            public void Hook(SimDescription simDes)
            {
                long f = OrdIn(kOrdNMishap, kOrdModeLeave, null, null);
                try { Orig(simDes); }
                finally { OrdOut(f); }
            }
            public void Orig(SimDescription simDes) { }
        }

        public class OrdPetFeed
        {
            public bool Hook()
            {
                long f = OrdIn(kOrdNPet, kOrdModeFirst, null, null);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        public class OrdPetShoo
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNPet, kOrdModeFirst, null, null);
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        public class OrdJetFly
        {
            public bool Hook()
            {
                long f = OrdIn(kOrdNJet, kOrdModeLeave, null, null);
                try { return Orig(); }
                finally { OrdOut(f); }
            }
            public bool Orig() { return false; }
        }

        public class OrdFlmShot
        {
            public void Hook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                long f = OrdIn(kOrdNFilm, kOrdModeFirst, null, null);
                try { Orig(smc, data); }
                finally { OrdOut(f); }
            }
            public void Orig(StateMachineClient smc, InteractionInstance.LoopData data) { }
        }

        public class OrdEmgClean
        {
            public void Hook()
            {
                long f = OrdIn(kOrdNEmerg, kOrdModeEnded, null, typeof(FirefighterEmergencySituation));
                try { Orig(); }
                finally { OrdOut(f); }
            }
            public void Orig() { }
        }

        // ---- experimentstation ---------------------------------------------------------------------------------------------

        // The first station that works and is free; if all are busy, the first that works; -1: none.
        internal static int OrdPick(bool[] broken, bool[] busy)
        {
            int works = -1;
            for (int i = 0; i < broken.Length; i++) { if (broken[i]) continue; if (!busy[i]) return i; if (works < 0) works = i; }
            return works;
        }

        // EA asks for the stations that work and then takes the first of all stations. null: EA's choice is right, or none works.
        static IResearchStation OrdStation(Sim s)
        {
            if (s == null || s.LotCurrent == null) return null;
            IResearchStation[] all = Sims3.Gameplay.Queries.GetObjects<IResearchStation>(s.LotCurrent);
            bool[] broken = new bool[all.Length], busy = new bool[all.Length];
            for (int n = 0; n < all.Length; n++) { broken[n] = all[n].Repairable != null && all[n].Repairable.Broken; busy[n] = all[n].InUse; }
            int pick = OrdPick(broken, busy);
            return pick > 0 && OrdTry("experimentstation", kOrdStation) ? all[pick] : null;
        }

        // RunFromInventory sits in a generic class, which cannot be swapped; the station is set just before the action begins.
        static void OrdSetStation<T>(GameObject.ScienceExperiment<T> e, Sim s) where T : GameObject
        {
            if (e.ResearchStation != null) return;  // started at a station: that one
            IResearchStation r = OrdStation(s);
            if (r == null) return;
            e.ResearchStation = r;
            OrdDone(e.ResearchStation == r, kOrdStation);
        }

        public class OrdStartHook
        {
            public void StartHook(Sim actor)
            {
                try
                {
                    object i = this;
                    Terrarium.RadiationExperiment a = i as Terrarium.RadiationExperiment;
                    Herb.HerbalMedicineExperiment b = i as Herb.HerbalMedicineExperiment;
                    HorticultureExperiment c = i as HorticultureExperiment;
                    GeneSplicingExperiment d = i as GeneSplicingExperiment;
                    if (a != null) OrdSetStation<Terrarium>(a, actor);
                    else if (b != null) OrdSetStation<Herb>(b, actor);
                    else if (c != null) OrdSetStation<Ingredient>(c, actor);
                    else if (d != null) OrdSetStation<GameObject>(d, actor);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOrdStation + 2]++; }
                StartOrig(actor);
            }
            public void StartOrig(Sim actor) { }
        }

        // ---- capturephone --------------------------------------------------------------------------------------------------

        static readonly Dictionary<Sim, IGameObject> sOrdHandset = new Dictionary<Sim, IGameObject>();  // who is taking a picture, and the phone made for it

        public class OrdHandsetHook
        {
            public StateMachineClient HandsetHook(Sim s, Phone.SmcEntryType entryType, out IGameObject handset)
            {
                StateMachineClient r = HandsetOrig(s, entryType, out handset);
                if (s != null && sOrdHandset.Count > 0 && sOrdHandset.ContainsKey(s)) sOrdHandset[s] = handset;
                return r;
            }
            public StateMachineClient HandsetOrig(Sim s, Phone.SmcEntryType entryType, out IGameObject handset) { handset = null; return null; }
        }

        static void OrdDropHandset(Sim s)
        {
            try
            {
                IGameObject h;
                if (!sOrdHandset.TryGetValue(s, out h) || h == null || h.HasBeenDestroyed || !OrdTry("capturephone", kOrdPhone)) return;
                h.UnParent();
                h.Destroy();
                OrdDone(h.HasBeenDestroyed, kOrdPhone);
            }
            catch (Exception) { PatchCounters()[kOrdPhone + 2]++; }
        }

        public class OrdCaptureHook
        {
            public bool RunHook()
            {
                Sim s = ((InteractionInstance)(object)this).InstanceActor;
                bool ended = false;
                sOrdHandset[s] = null;
                try
                {
                    bool r = RunOrig();
                    ended = true;
                    return r;
                }
                finally
                {
                    if (!ended) OrdDropHandset(s);
                    sOrdHandset.Remove(s);
                }
            }
            public bool RunOrig() { return false; }
        }
    }
}
