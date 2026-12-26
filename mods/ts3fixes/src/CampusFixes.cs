using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Academics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.ActorSystems;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Campus life: mascot, kegger police, bike racks, group study (docs/8504). Five switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   welcomekitkeep   [72120-72122] a welcome kit that fits nowhere goes to the family inventory instead of being destroyed
    //   kegcopjoin       [72123-72125] a policeman who joins the kegger is off duty: his visit ends and his car goes
    //   nopolicestation  [72126-72128] a town without a police station sends no half-made police visit
    //   bikerackgone     [72129-72131] a rack does not keep a place for a bike that is gone or lives elsewhere
    //   groupstudyitem   [72132-72134] a Sim in a study group without a smartphone studies with what he has
    public static partial class Fixes
    {
        const int kCmpKit = 72120, kCmpCop = 72123, kCmpNoStation = 72126, kCmpRack = 72129, kCmpStudy = 72132;
        const BindingFlags kCmpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CmpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CmpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CmpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CmpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sCmpKegCop = typeof(PoliceBreakJuiceKeggerPartySituation).GetNestedType("CreateCopAndRoute", kCmpAll), sCmpTeenCop = typeof(PoliceBreakTeenPartySituation).GetNestedType("CreateCopAndRoute", kCmpAll),
            sCmpArrestCop = typeof(SimArrestSituation).GetNestedType("CreateCopAndRoute", kCmpAll), sCmpTalk = typeof(PoliceBreakJuiceKeggerPartySituation).GetNestedType("TalkToStudent", kCmpAll),
            sCmpComplain = typeof(PoliceBreakJuiceKeggerPartySituation).GetNestedType("RouteToStudentAndComplain", kCmpAll);
        static readonly FieldInfo sCmpPlaces = typeof(BikeRack).GetField("mReservedBikes", kCmpAll);
        public static bool sCmpNoStations, sCmpNoSpot;  // forced repros: a town without a police station; a yard without room

        static void ApplyCampusFixes()
        {
            if (ShortcutOn("welcomekitkeep"))
                Patch(typeof(MascotIntroSituation.PlaceWelcomeKit), "Run", Type.EmptyTypes, typeof(CmpKitHook), "RunHook", "RunOrig");
            if (ShortcutOn("kegcopjoin") && CmpHave("kegcopjoin", sCmpComplain, "PoliceBreakJuiceKeggerPartySituation+RouteToStudentAndComplain") && CmpHave("kegcopjoin", sCmpTalk, "PoliceBreakJuiceKeggerPartySituation+TalkToStudent"))
            {
                Patch(sCmpComplain, "OnScoldCompletion", new Type[] { typeof(Sim), typeof(float) }, typeof(CmpCopHook), "ScoldHook", "ScoldOrig");
                Patch(sCmpComplain, "OnWarningCompletion", new Type[] { typeof(Sim), typeof(float) }, typeof(CmpCopHook), "WarnHook", "WarnOrig");
            }
            if (ShortcutOn("nopolicestation") && CmpHave("nopolicestation", sCmpKegCop, "PoliceBreakJuiceKeggerPartySituation+CreateCopAndRoute") && CmpHave("nopolicestation", sCmpTeenCop, "PoliceBreakTeenPartySituation+CreateCopAndRoute")
                && CmpHave("nopolicestation", sCmpArrestCop, "SimArrestSituation+CreateCopAndRoute"))
            {
                // simler90's core mod drops the station test in these two on purpose: police come to such a town, and stay so
                if (CmpOther()) AppliedLog().Add("nopolicestation: simler90 core present, only the arrest is changed");
                else
                {
                    Patch(sCmpKegCop, "Init", new Type[] { typeof(PoliceBreakJuiceKeggerPartySituation) }, typeof(CmpKegInit), "InitHook", "InitOrig");
                    Patch(sCmpTeenCop, "Init", new Type[] { typeof(PoliceBreakTeenPartySituation) }, typeof(CmpTeenInit), "InitHook", "InitOrig");
                }
                Patch(sCmpArrestCop, "Init", new Type[] { typeof(SimArrestSituation) }, typeof(CmpArrestInit), "InitHook", "InitOrig");
            }
            if (ShortcutOn("bikerackgone") && CmpHave("bikerackgone", sCmpPlaces, "BikeRack.mReservedBikes"))
                Patch(typeof(BikeRack), "FindSpace", new Type[] { typeof(int).MakeByRefType() }, typeof(CmpRackHook), "SpaceHook", "SpaceOrig");
            if (ShortcutOn("groupstudyitem"))
                Patch(typeof(StudyWith), "PushAppropreateStudyInteraction", new Type[] { typeof(Sim) }, typeof(CmpStudyHook), "PushHook", "PushOrig");
        }

        static bool CmpOther()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetType("simler90Extras.StoryProgressionStuff", false) != null) return true;
            return false;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the rack keep this place for nothing? A bike of this lot that is only out keeps its place.
        internal static bool CmpFree(bool reserved, bool destroyed, bool hasHome, bool homeHere) { return reserved && (destroyed || hasHome && !homeHere); }

        // Has the policeman joined? The visit has not moved on to the drive back and has not ended.
        internal static bool CmpJoined(bool stillTalking, bool ended) { return stillTalking && !ended; }

        // ---- welcomekitkeep ----------------------------------------------------------------------------------------------

        public class CmpKitHook
        {
            public bool RunHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    MascotIntroSituation s = i.InstanceActor != null ? i.InstanceActor.GetSituationOfType<MascotIntroSituation>() : null;
                    IGameObject kit = s != null ? GameObject.GetObject(s.WelcomeKitGuid) : null;
                    if (kit != null && ShortcutOn("welcomekitkeep"))
                    {
                        bool put = !sCmpNoSpot && PutDown.DisallowCarryButSameRoomSingleton.CreateInstance(kit, i.InstanceActor, i.GetPriority(), i.Autonomous, i.CancellableByPlayer).RunInteraction();
                        if (!put)
                        {
                            // EA destroys the kit here; the failure step of the visit then looks for it to put it into the family inventory
                            CmpDone(!kit.HasBeenDestroyed, kCmpKit);
                            return false;
                        }
                        IWelcomeKit w = kit as IWelcomeKit;
                        if (w != null) w.StartWelcomeKitFX();
                        Tutorialette.TriggerLesson(Lessons.EnrollmentToUniversity, null);
                        MascotIntroSituation.sIntroSituationCompleted = true;
                        return true;
                    }
                    if (kit != null)
                    {
                        bool r = !sCmpNoSpot && RunOrig();
                        if (sCmpNoSpot) kit.Destroy();  // forced repro, off side: EA's line for a put-down that failed
                        if (!r) PatchCounters()[kCmpKit]++;  // EA has called Destroy; it takes effect after this tick
                        return r;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpKit + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- kegcopjoin --------------------------------------------------------------------------------------------------

        static void CmpEndVisit(object interaction)
        {
            try
            {
                Sim cop = ((InteractionInstance)interaction).InstanceActor;
                PoliceBreakJuiceKeggerPartySituation s = cop != null && !cop.HasBeenDestroyed ? cop.GetSituationOfType<PoliceBreakJuiceKeggerPartySituation>() : null;
                if (s == null || !CmpJoined(sCmpTalk.IsInstanceOfType(s.Child), s.SituationExited) || !CmpTry("kegcopjoin", kCmpCop)) return;
                if (s.CopCar != null && s.CopCar.HasBeenDestroyed) s.CopCar = null;  // EA has taken it away already
                JuiceKeggerParty party = Party.GetPartyForSim(((InteractionInstance)interaction).Target as Sim) as JuiceKeggerParty;
                s.Exit();  // and the car
                // EA takes nobody's role, so the ended visit would stay on both Sims and be found first at the next kegger
                cop.RemoveRole(s);
                Sim host = ((InteractionInstance)interaction).Target as Sim;
                if (host != null) host.RemoveRole(s);
                CmpDone(s.SituationExited, kCmpCop);
                CmpSendHome(cop, party);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCmpCop + 2]++; }
        }

        // EA's end of a kegger sends nobody home who belongs to a service, so he would stay for good: once an hour, is the party over?
        static void CmpSendHome(Sim cop, JuiceKeggerParty party)
        {
            Lot lot = cop.LotCurrent;
            AlarmHandle h = AlarmHandle.kInvalidHandle;
            h = cop.AddAlarmRepeating(1f, TimeUnit.Hours, delegate
            {
                bool here = !cop.HasBeenDestroyed && cop.LotCurrent == lot;
                if (here && party != null && !party.SituationExited) return;
                if (here) Sim.MakeSimGoHome(cop, false);
                cop.RemoveAlarm(h);
            }, "ts3fixes: kegger over, policeman goes home", AlarmType.NeverPersisted);
        }

        public class CmpCopHook
        {
            public void ScoldHook(Sim s, float f) { ScoldOrig(s, f); CmpEndVisit(this); }
            public void ScoldOrig(Sim s, float f) { }
            public void WarnHook(Sim s, float f) { WarnOrig(s, f); CmpEndVisit(this); }
            public void WarnOrig(Sim s, float f) { }
        }

        // ---- nopolicestation ---------------------------------------------------------------------------------------------

        // True: no station, and the visit is over, as EA's first lines say.
        static bool CmpNoStation(object child)
        {
            try
            {
                if (!sCmpNoStations && Sims3.Gameplay.Queries.GetObjects<IPoliceStation>().Length > 0 || !CmpTry("nopolicestation", kCmpNoStation)) return false;
                Situation s = (Situation)child;
                s.Exit();
                CmpDone(s.SituationExited, kCmpNoStation);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCmpNoStation + 2]++; }
            return false;
        }

        public class CmpKegInit
        {
            public void InitHook(PoliceBreakJuiceKeggerPartySituation parent) { if (!CmpNoStation(this)) InitOrig(parent); }
            public void InitOrig(PoliceBreakJuiceKeggerPartySituation parent) { }
        }

        public class CmpTeenInit
        {
            public void InitHook(PoliceBreakTeenPartySituation parent) { if (!CmpNoStation(this)) InitOrig(parent); }
            public void InitOrig(PoliceBreakTeenPartySituation parent) { }
        }

        public class CmpArrestInit
        {
            public void InitHook(SimArrestSituation parent) { if (!CmpNoStation(this)) InitOrig(parent); }
            public void InitOrig(SimArrestSituation parent) { }
        }

        // ---- bikerackgone ------------------------------------------------------------------------------------------------

        public class CmpRackHook
        {
            public bool SpaceHook(out int slotIndex)
            {
                try
                {
                    BikeRack r = (BikeRack)(object)this;
                    Bicycle[] places = (Bicycle[])sCmpPlaces.GetValue(this);
                    for (int i = 0; places != null && i < places.Length; i++)
                    {
                        Bicycle b = places[i];
                        if (!CmpFree((object)b != null, b != null && b.HasBeenDestroyed, b != null && b.LotHome != null, b != null && b.LotHome == r.LotCurrent) || !CmpTry("bikerackgone", kCmpRack)) continue;
                        places[i] = null;  // EA still asks whether something stands there
                        CmpDone(places[i] == null, kCmpRack);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpRack + 2]++; }
                return SpaceOrig(out slotIndex);
            }
            public bool SpaceOrig(out int slotIndex) { slotIndex = -1; return false; }
        }

        // ---- groupstudyitem ----------------------------------------------------------------------------------------------

        public class CmpStudyHook
        {
            public bool PushHook(Sim target)
            {
                bool r = PushOrig(target);
                try
                {
                    if (r || target == null || target.Inventory == null || target.OccupationAsAcademicCareer == null || target.Inventory.Find<IPhoneSmart>() != null) return r;
                    InteractionInstance i = (InteractionInstance)(object)this;
                    // the dice passed over an item he has, and the phone they fell back to is missing
                    ICanStudyFromObject item = target.Inventory.Find<IAcademicTextBook>() as ICanStudyFromObject;
                    if (item == null && ((StudyWith)(object)this).ObjectToSitAt != null) item = target.Inventory.FindUsableLaptop() as ICanStudyFromObject;
                    if (item == null || !CmpTry("groupstudyitem", kCmpStudy)) return r;
                    InteractionInstance study = item.CreateStudyInteractionInstance(target, i.GetPriority(), i.Autonomous, i.CancellableByPlayer);
                    r = study != null && target.InteractionQueue.PushAsContinuation(study, true);
                    CmpDone(r, kCmpStudy);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmpStudy + 2]++; }
                return r;
            }
            public bool PushOrig(Sim target) { return false; }
        }
    }
}
