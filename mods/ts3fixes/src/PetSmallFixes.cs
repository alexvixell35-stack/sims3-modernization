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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.MinorPets;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Small Pets fixes (docs/8900). Ten switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   petbedghost      [76000-76002] thinking about a snuggle no longer books the pet bed; beds booked that way in a save are freed
    //   lookatsback      [76003-76005] look-ats an action switched off come back when the Sim has nothing running any more
    //   arkbuilder       [76006-76008] every Sim of the household hears of a new animal (Ark Builder lifetime wish)
    //   minorpetwait     [76009-76011] taking a small pet out of its tank can be cancelled
    //   stallgateportal  [76012-76014] a failed way out of a box stall leaves no way through the closed stall
    //   stallleader      [76015-76017] a horse led into a stall no longer pushes its own leader away
    //   raceplaceshown   [76018-76020] the place shown during a horse race counts only the legs that were run
    //   junglegymfull    [76021-76023] a full cat jungle gym is greyed out, as its tooltip says
    //   jumpfootprint    [76024-76026] a horse jump stays walkable after a kick, or an order to kick that was cancelled
    //   exhibitionlate   [76027-76029] who comes too late to a dog trick exhibition does not watch for ever
    public static partial class Fixes
    {
        const int kPsfBed = 76000, kPsfLook = 76003, kPsfArk = 76006, kPsfWait = 76009, kPsfGate = 76012, kPsfLeader = 76015, kPsfRace = 76018, kPsfGym = 76021, kPsfJump = 76024, kPsfLate = 76027;
        const BindingFlags kPsfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PsfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PsfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PsfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PsfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void PsfVoidFn();
        static readonly FieldInfo sPsfBedX = typeof(PetBed).GetField("mActorX", kPsfAll), sPsfBedY = typeof(PetBed).GetField("mActorY", kPsfAll),
            sPsfRunning = typeof(InteractionQueue).GetField("mRunningInteractions", kPsfAll), sPsfSmc = typeof(MinorPet).GetField("mBehaviorSMCState", kPsfAll),
            sPsfQueue = typeof(BoxStall).GetField("mGateQueue", kPsfAll), sPsfLegs = typeof(EquestrianCenter.EnterEquestrianCompetition).GetField("mCompetitionLegsCounter", kPsfAll),
            sPsfCourse = typeof(HorseJump).GetField("mIsPartOfJumpCourse", kPsfAll), sPsfJumped = typeof(HorseJump).GetField("mIsBeingJumped", kPsfAll);
        static readonly MethodInfo sPsfPrint = typeof(HorseJump).GetMethod("UpdateFootprint", kPsfAll);
        static readonly Type sPsfCapture = typeof(MinorPet).GetNestedType("Capture", kPsfAll), sPsfBefriend = typeof(Bird).GetNestedType("Befriend", kPsfAll),
            sPsfPortals = typeof(BoxStall).GetNestedType("BoxStallPortalComponent", kPsfAll), sPsfSlave = typeof(BoxStall).GetNestedType("PutRiddenOrLedHorseInSlave", kPsfAll),
            sPsfEnter = typeof(BoxStall).GetNestedType("Enter", kPsfAll), sPsfPlayIn = typeof(CatJungleGym).GetNestedType("PlayIn", kPsfAll), sPsfKick = typeof(HorseJump).GetNestedType("KickDown", kPsfAll),
            sPsfWatch = typeof(Sim).GetNestedType("WatchExhibition", kPsfAll), sPsfPlayInDef = sPsfPlayIn == null ? null : sPsfPlayIn.GetNestedType("Definition", kPsfAll),
            sPsfWatchDef = sPsfWatch == null ? null : sPsfWatch.GetNestedType("Definition", kPsfAll);
        static readonly FieldInfo sPsfPutIn = sPsfEnter == null ? null : sPsfEnter.GetField("SimPuttingHorseIn", kPsfAll), sPsfShow = sPsfWatch == null ? null : sPsfWatch.GetField("mExhibitionInteraction", kPsfAll),
            sPsfOver = sPsfWatch == null ? null : sPsfWatch.GetField("mTrickExhibitionFinished", kPsfAll);
        static readonly MethodInfo sPsfClose = sPsfPortals == null ? null : sPsfPortals.GetMethod("RemovePortals", kPsfAll);

        // From Apply, not ApplyTuned: at app startup EA builds its delegates for the scoring functions, and Patch refuses a method that is
        // compiled by then (seen in game). The hook is always in and reads its switch per call.
        static void ApplyPetBedScore()
        {
            Patch(typeof(PetBed), "PetBedSnuggleScoringFunction", new Type[] { typeof(Sim), typeof(InteractionObjectPair) }, typeof(PsfBedHook), "ScoreHook", "ScoreOrig");
        }

        static void ApplyPetSmallFixes()
        {
            if (ShortcutOn("petbedghost") && PsfHave("petbedghost", sPsfBedX, "PetBed.mActorX") && PsfHave("petbedghost", sPsfBedY, "PetBed.mActorY"))
            {
                World.OnWorldLoadFinishedEventHandler -= PsfWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += PsfWorldLoaded;
            }
            if (ShortcutOn("lookatsback") && PsfHave("lookatsback", sPsfRunning, "InteractionQueue.mRunningInteractions"))
                Patch(typeof(InteractionQueue), "CleanupInteraction", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(PsfLookHook), "EndHook", "EndOrig");
            if (ShortcutOn("arkbuilder") && PsfHave("arkbuilder", sPsfCapture, "MinorPet.Capture") && PsfHave("arkbuilder", sPsfBefriend, "Bird.Befriend"))
            {
                Patch(sPsfCapture, "Run", Type.EmptyTypes, typeof(PsfCaptureHook), "RunHook", "RunOrig");
                Patch(sPsfBefriend, "Run", Type.EmptyTypes, typeof(PsfBefriendHook), "RunHook", "RunOrig");
                Patch(typeof(InsectJig.CatchInsect), "Run", Type.EmptyTypes, typeof(PsfInsectHook), "RunHook", "RunOrig");
                Patch(typeof(EquestrianCenter.BuyHorse), "InRabbitHole", Type.EmptyTypes, typeof(PsfBuyHook), "InHook", "InOrig");
                Patch(typeof(PetPregnancy), "CreateNewborns", new Type[] { typeof(float), typeof(bool), typeof(bool) }, typeof(PsfBirthHook), "BirthHook", "BirthOrig");
            }
            if (ShortcutOn("minorpetwait") && PsfHave("minorpetwait", sPsfSmc, "MinorPet.mBehaviorSMCState"))
                Patch(typeof(MinorPet.Carry), "RunCommon", new Type[] { typeof(bool) }, typeof(PsfCarryHook), "CarryHook", "CarryOrig");
            if (ShortcutOn("stallgateportal") && PsfHave("stallgateportal", sPsfPortals, "BoxStall.BoxStallPortalComponent") && PsfHave("stallgateportal", sPsfClose, "BoxStallPortalComponent.RemovePortals") && PsfHave("stallgateportal", sPsfQueue, "BoxStall.mGateQueue"))
            {
                Patch(sPsfPortals, "AddPortals", Type.EmptyTypes, typeof(PsfOpenHook), "OpenHook", "OpenOrig");
                Patch(typeof(BoxStall), "RouteOut", new Type[] { typeof(Sim), typeof(InteractionInstance) }, typeof(PsfOutHook), "OutHook", "OutOrig");
            }
            if (ShortcutOn("stallleader") && PsfHave("stallleader", sPsfSlave, "BoxStall.PutRiddenOrLedHorseInSlave") && PsfHave("stallleader", sPsfPutIn, "BoxStall.Enter.SimPuttingHorseIn"))
                Patch(sPsfSlave, "Run", Type.EmptyTypes, typeof(PsfLeaderHook), "RunHook", "RunOrig");
            if (ShortcutOn("raceplaceshown") && PsfHave("raceplaceshown", sPsfLegs, "EnterEquestrianCompetition.mCompetitionLegsCounter"))
                Patch(typeof(EquestrianCenter.EnterEquestrianCompetition), "GetCurrentPosition", new Type[] { typeof(CompetitionType), typeof(CompetitionLevel) }, typeof(PsfRaceHook), "PlaceHook", "PlaceOrig");
            if (ShortcutOn("junglegymfull") && PsfHave("junglegymfull", sPsfPlayInDef, "CatJungleGym.PlayIn.Definition"))
                Patch(sPsfPlayInDef, "Test", new Type[] { typeof(Sim), typeof(CatJungleGym), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PsfGymHook), "TestHook", "TestOrig");
            if (ShortcutOn("jumpfootprint") && PsfHave("jumpfootprint", sPsfKick, "HorseJump.KickDown") && PsfHave("jumpfootprint", sPsfPrint, "HorseJump.UpdateFootprint") && PsfHave("jumpfootprint", sPsfCourse, "HorseJump.mIsPartOfJumpCourse") && PsfHave("jumpfootprint", sPsfJumped, "HorseJump.mIsBeingJumped"))
                Patch(sPsfKick, "Cleanup", Type.EmptyTypes, typeof(PsfKickHook), "CleanupHook", "CleanupOrig");
            if (ShortcutOn("exhibitionlate") && PsfHave("exhibitionlate", sPsfWatchDef, "Sim.WatchExhibition.Definition") && PsfHave("exhibitionlate", sPsfShow, "WatchExhibition.mExhibitionInteraction") && PsfHave("exhibitionlate", sPsfOver, "WatchExhibition.mTrickExhibitionFinished"))
                Patch(sPsfWatch, "WatchLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PsfLateHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this name in a pet bed certainly left over? Nobody is entered before he lies in the bed.
        internal static bool PsfGhost(bool gone, bool liesHere, bool usesBed) { return gone || !liesHere && !usesBed; }

        // May look-ats come back? Off, nothing running, and no short circuit that keeps them off on purpose.
        internal static bool PsfRestore(bool enabled, int running, bool shortedOut) { return !enabled && running == 0 && !shortedOut; }

        // Legs that were run: EA raises the counter before it asks, and it starts at 1.
        internal static int PsfLegsRun(int counter) { return counter > 1 ? counter - 1 : counter; }

        // ---- petbedghost -------------------------------------------------------------------------------------------------

        public class PsfBedHook
        {
            // a hooked method shows its hook's attributes: without this EA does not find the score (Autonomy.FindAllScoringFunctions)
            [Sims3.Gameplay.Autonomy.ScoringFunction]
            public static float ScoreHook(Sim actor, InteractionObjectPair pair)
            {
                PetBed bed = pair.Target as PetBed;
                if (bed == null || bed.IsActor(actor) || !PsfTry("petbedghost", kPsfBed)) return ScoreOrig(actor, pair);
                // EA's rule, asked without entering the pet that only thinks about it
                Sim other = bed.GetOtherActor(actor, false);
                PatchCounters()[kPsfBed + 1]++;
                if (other != null && (Genealogy.IsChild(actor.SimDescription.Genealogy, other.Genealogy) || Genealogy.IsChild(other.Genealogy, actor.Genealogy)))
                    return PetBed.kSnuggleInuseScoringMultiplier * PetBed.kSnuggleParentChildScoringMultiplier;
                return PetBed.kSnuggleInuseScoringMultiplier;
            }
            public static float ScoreOrig(Sim actor, InteractionObjectPair pair) { return 0f; }
        }

        static void PsfWorldLoaded(object sender, EventArgs e)
        {
            if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, PsfFreeBeds, "Ts3Fixes.petbedghost", Sims3.Gameplay.Utilities.AlarmType.NeverPersisted, null);
        }

        // Once per load (also from the forced repro): beds that EA booked for a pet that never got in.
        public static void PsfFreeBeds()
        {
            try
            {
                foreach (PetBed bed in Sims3.Gameplay.Queries.GetObjects<PetBed>())
                {
                    if (bed == null || bed.HasBeenDestroyed) continue;
                    foreach (Sim s in new Sim[] { sPsfBedX.GetValue(bed) as Sim, sPsfBedY.GetValue(bed) as Sim })
                    {
                        if (s == null) continue;
                        PetBed.PetBedPosture lies = s.HasBeenDestroyed ? null : s.Posture as PetBed.PetBedPosture;
                        if (!PsfGhost(s.HasBeenDestroyed, lies != null && lies.Container == bed, !s.HasBeenDestroyed && bed.IsActorUsingMe(s)) || !PsfTry("petbedghost", kPsfBed)) continue;
                        bed.ClearActor(s);
                        PsfDone(!bed.IsActor(s), kPsfBed);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfBed + 2]++; }
        }

        // ---- lookatsback -------------------------------------------------------------------------------------------------

        // The end of every action, after its whole Cleanup. EA switches look-ats off only inside actions (and for a shorted out
        // SimBot), so a Sim with nothing running must have them on.
        static void PsfLookEnd(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (s == null || s.HasBeenDestroyed || s.LookAtManager == null || s.LookAtManager.IsEnabled || s.InteractionQueue == null) return;
                Stack<InteractionInstance> run = sPsfRunning.GetValue(s.InteractionQueue) as Stack<InteractionInstance>;
                if (run == null || !PsfRestore(false, run.Count, s.BuffManager != null && s.BuffManager.HasElement(BuffNames.ShortOut)) || !PsfTry("lookatsback", kPsfLook)) return;
                s.LookAtManager.EnableLookAts();
                PsfDone(s.LookAtManager.IsEnabled, kPsfLook);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfLook + 2]++; }
        }

        public class PsfLookHook
        {
            public void EndHook(InteractionInstance i, bool stopImmediately, bool succeeded)
            {
                EndOrig(i, stopImmediately, succeeded);
                PsfLookEnd(i);
            }
            public void EndOrig(InteractionInstance i, bool stopImmediately, bool succeeded) { }
        }

        // ---- arkbuilder --------------------------------------------------------------------------------------------------

        // The same receivers as after an adoption (PetAdoption.PetAdoptionEndEventHandle); told: who has the event already.
        static void PsfNewAnimal(Household h, IGameObject animal, Sim told)
        {
            try
            {
                if (h == null || h.IsSpecialHousehold) return;
                List<Sim> all = h.Sims;
                all.RemoveAll(delegate(Sim s) { return s == null || s == told || s.HasBeenDestroyed || !s.IsHuman || !s.SimDescription.ChildOrAbove; });
                if (all.Count == 0 || !PsfTry("arkbuilder", kPsfArk)) return;
                foreach (Sim s in all) EventTracker.SendEvent(EventTypeId.kArkBuilder, s, animal);
                PsfDone(true, kPsfArk);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfArk + 2]++; }
        }

        public class PsfCaptureHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (r && a != null) PsfNewAnimal(a.Household, null, a);  // EA sends the catcher's once per Sim of the household
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class PsfInsectHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (r && a != null) PsfNewAnimal(a.Household, null, a);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class PsfBefriendHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (r && a != null) PsfNewAnimal(a.Household, null, null);  // nobody has the event here
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class PsfBuyHook
        {
            public bool InHook()
            {
                bool r = InOrig();
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                if (r && a != null) PsfNewAnimal(a.Household, null, null);
                return r;
            }
            public bool InOrig() { return false; }
        }

        public class PsfBirthHook
        {
            public List<Sim> BirthHook(float bonusMoodPoints, bool interactive, bool homeBirth)
            {
                List<Sim> r = BirthOrig(bonusMoodPoints, interactive, homeBirth);
                Sim mom = ((Pregnancy)(object)this).Mom;
                if (r != null && r.Count > 0 && mom != null) PsfNewAnimal(mom.Household, r[0], null);
                return r;
            }
            public List<Sim> BirthOrig(float bonusMoodPoints, bool interactive, bool homeBirth) { return null; }
        }

        // ---- minorpetwait ------------------------------------------------------------------------------------------------

        // Asks the pet's own task to stop, as EA does right after, but leaves on the terms of EA's RunBird: an exit reason, or a
        // pet that is gone. Nothing is entered at this point, so there is nothing to undo.
        static bool PsfPetStops(Sim a, MinorPet pet)
        {
            sPsfSmc.SetValue(pet, Enum.Parse(sPsfSmc.FieldType, "StopRequested"));
            object stopped = Enum.Parse(sPsfSmc.FieldType, "Stopped");
            a.LoopIdle();
            while (!sPsfSmc.GetValue(pet).Equals(stopped))
            {
                if (pet.HasBeenDestroyed || a.HasExitReason())
                {
                    if (!pet.HasBeenDestroyed) pet.SetBehaviorSMCStateActive();
                    PatchCounters()[kPsfWait + 1]++;
                    return false;
                }
                Simulator.Sleep(1u);
                Simulator.Wake(pet.ObjectId, false);
            }
            return true;
        }

        public class PsfCarryHook
        {
            public bool CarryHook(bool fromInventory)
            {
                Sim a = ((InteractionInstance)(object)this).InstanceActor;
                MinorPet pet = ((InteractionInstance)(object)this).Target as MinorPet;
                if (!fromInventory && a != null && pet != null && !(pet is IBird))
                {
                    if (ShortcutOn("minorpetwait")) { if (!PsfPetStops(a, pet)) return false; }
                    else if (pet.HasBeenDestroyed || a.HasExitReason()) PatchCounters()[kPsfWait]++;
                }
                return CarryOrig(fromInventory);
            }
            public bool CarryOrig(bool fromInventory) { return false; }
        }

        // ---- stallgateportal ---------------------------------------------------------------------------------------------

        static readonly Dictionary<ObjectGuid, bool> sPsfOpen = new Dictionary<ObjectGuid, bool>();  // stalls whose gate was opened since the last way out began

        public class PsfOpenHook
        {
            public void OpenHook()
            {
                OpenOrig();
                GameObject stall = ((ObjectComponent)(object)this).Owner;
                if (stall != null) sPsfOpen[stall.ObjectId] = true;
            }
            public void OpenOrig() { }
        }

        public class PsfOutHook
        {
            public bool OutHook(Sim actor, InteractionInstance ii)
            {
                BoxStall stall = (BoxStall)(object)this;
                sPsfOpen.Remove(stall.ObjectId);
                bool r = OutOrig(actor, ii);
                PsfGateLeft(stall, r);
                return r;
            }
            public bool OutOrig(Sim actor, InteractionInstance ii) { return false; }
        }

        static void PsfGateLeft(BoxStall stall, bool outside)
        {
            try
            {
                bool opened = sPsfOpen.Remove(stall.ObjectId);
                SimQueue q = sPsfQueue.GetValue(stall) as SimQueue;
                // somebody else at the gate opens and closes it for himself
                if (outside || !opened || stall.HasBeenDestroyed || q != null && q.HasMembers() || stall.PortalComponent == null || !PsfTry("stallgateportal", kPsfGate)) return;
                sPsfClose.Invoke(stall.PortalComponent, null);
                PsfDone(true, kPsfGate);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfGate + 2]++; }
        }

        // ---- stallleader -------------------------------------------------------------------------------------------------

        public class PsfLeaderHook
        {
            public bool RunHook()
            {
                Sim horse = ((InteractionInstance)(object)this).InstanceActor;
                Sim leader = horse == null || horse.Posture == null ? null : horse.Posture.Container as Sim;
                bool r = RunOrig();
                PsfNameLeader(horse, leader);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // The way in that EA has queued right behind names the horse as the one who puts it in; it has not begun yet.
        static void PsfNameLeader(Sim horse, Sim leader)
        {
            try
            {
                if (horse == null || leader == null || leader == horse || horse.HasBeenDestroyed || horse.InteractionQueue == null) return;
                foreach (InteractionInstance i in horse.InteractionQueue.InteractionList)
                {
                    if (i == null || i.GetType() != sPsfEnter || sPsfPutIn.GetValue(i) != horse.SimDescription) continue;
                    if (!PsfTry("stallleader", kPsfLeader)) return;
                    sPsfPutIn.SetValue(i, leader.SimDescription);
                    PsfDone(sPsfPutIn.GetValue(i) == leader.SimDescription, kPsfLeader);
                    return;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfLeader + 2]++; }
        }

        // ---- raceplaceshown ----------------------------------------------------------------------------------------------

        public class PsfRaceHook
        {
            public int PlaceHook(CompetitionType type, CompetitionLevel level)
            {
                int was = (int)sPsfLegs.GetValue(this), legs = PsfLegsRun(was);
                if (type != CompetitionType.Racing || legs == was || !PsfTry("raceplaceshown", kPsfRace)) return PlaceOrig(type, level);
                try
                {
                    sPsfLegs.SetValue(this, legs);
                    PatchCounters()[kPsfRace + 1]++;
                    return PlaceOrig(type, level);
                }
                finally { sPsfLegs.SetValue(this, was); }
            }
            public int PlaceOrig(CompetitionType type, CompetitionLevel level) { return 0; }
        }

        // ---- junglegymfull -----------------------------------------------------------------------------------------------

        public class PsfGymHook
        {
            public bool TestHook(Sim a, CatJungleGym target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool had = tip != null, r = TestOrig(a, target, isAutonomous, ref tip);
                if (!r || had || tip == null || !PsfTry("junglegymfull", kPsfGym)) return r;
                PatchCounters()[kPsfGym + 1]++;
                return false;  // EA's test has just said that there is not enough room
            }
            public bool TestOrig(Sim a, CatJungleGym target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- jumpfootprint -----------------------------------------------------------------------------------------------

        public class PsfKickHook
        {
            public void CleanupHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                HorseJump j = i.Target as HorseJump;
                bool ridden = PsfRidden(j, i.InstanceActor);
                CleanupOrig();
                if (!ridden) PsfPrintBack(j);
            }
            public void CleanupOrig() { }
        }

        // A jump that hangs together with the one a horse goes over is closed and in use too, but has neither of EA's two marks. The end
        // of that jumping opens all of them, so an order to kick that is cancelled meanwhile leaves it closed. "Kick Down" itself opens
        // the jump as it begins: then it is not closed here.
        static bool PsfRidden(HorseJump j, Sim kicker)
        {
            try
            {
                if (j == null || j.HasBeenDestroyed || !j.IsFootprintEnabled(ResourceUtils.HashString32("horsesJumpObstacle_ftp_pathingShape"))) return false;
                foreach (Sim s in j.ActorsUsingMe) if (s != null && s != kicker) return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfJump + 2]++; }
            return false;
        }

        static void PsfPrintBack(HorseJump j)
        {
            try
            {
                if (j == null || j.HasBeenDestroyed || (bool)sPsfCourse.GetValue(j) || (bool)sPsfJumped.GetValue(j) || !PsfTry("jumpfootprint", kPsfJump)) return;
                sPsfPrint.Invoke(j, null);  // EA's own rule: closed only while somebody jumps
                PsfDone(!j.IsFootprintEnabled(ResourceUtils.HashString32("horsesJumpObstacle_ftp_pathingShape")), kPsfJump);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPsfJump + 2]++; }
        }

        // ---- exhibitionlate ----------------------------------------------------------------------------------------------

        // EA takes "Watch" away from the performer and then calls "finished" once, for who watches at that moment.
        static bool PsfShowOver(Sim performer, InteractionInstance show)
        {
            if (performer == null || performer.HasBeenDestroyed || show == null || performer.InteractionQueue == null || performer.InteractionQueue.GetCurrentInteraction() != show) return true;
            foreach (InteractionObjectPair p in performer.Interactions) if (p.InteractionDefinition != null && p.InteractionDefinition.GetType() == sPsfWatchDef) return false;
            return true;
        }

        public class PsfLateHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                try
                {
                    if (!(bool)sPsfOver.GetValue(this) && PsfShowOver(((InteractionInstance)(object)this).Target as Sim, sPsfShow.GetValue(this) as InteractionInstance) && PsfTry("exhibitionlate", kPsfLate))
                    {
                        sPsfOver.SetValue(this, true);  // EA's loop ends on it
                        PsfDone((bool)sPsfOver.GetValue(this), kPsfLate);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPsfLate + 2]++; }
                LoopOrig(smc, loopData);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { }
        }
    }
}
