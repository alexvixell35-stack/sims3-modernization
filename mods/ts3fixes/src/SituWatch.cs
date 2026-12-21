using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Situation states with no way out (docs/964). EA bug fixes, all default off (wwagonexit, burglarreact, copbreakleave,
    // timetravelleave). Rule: SituWatchCore.Decide.
    // [verified, decompiled] Each state below pushes a situation interaction whose failure callback is null or empty and
    // sets no alarm, so only the success callback moves it on. InteractionQueue calls the failure callback when the push
    // fails its test, is cancelled, or its Sim is reset (RemoveInteraction stopImmediately -> CallCallbackOnFailure), and
    // the state then stays current for good (tools/static/situ-stuck-scan.py finds the shape; docs/964 §2 lists them):
    //  - wwagonexit: WelcomeWagonSituation+Prepare. OnRouteFailure is empty. If every wagoner's WelcomeWagonVisitLot fails
    //    (route failure, LotCurrent != Target, reset) Prepare never exits and the 2-3 neighbours keep
    //    Autonomy.AllowedToRunMetaAutonomy = false (saved with them): they never go out on their own again until the next
    //    move-in's Create exits the old situation. Fix: EA's Situation.Exit (CleanUp gives meta autonomy back).
    //  - burglarreact: BurglarSituation+ReactToAlarm (FreakOutAboutAlarm on the alarm, failure null) and +ReactToPet
    //    (ReactToGuardPet on the pet, failure null; the burglar's autonomy is off for the whole visit). A failed reaction
    //    (alarm sold or deleted, pet gone or reset, burglar reset) leaves the burglar standing in the house. Fix: alarm ->
    //    EA's SetToLeave (what FreakOutFinished does, LeaveUnsuccessful if defeated); pet -> EA's Stealing state (Init's own
    //    "did not freak out" branch), never a random outcome.
    //  - copbreakleave: PoliceBreakTeenPartySituation+TalkToTeen and PoliceBreakJuiceKeggerPartySituation+TalkToStudent
    //    push RouteToTeen/StudentAndComplain with no callbacks at all (EA's BreakUpPartyFinished exists but is never wired).
    //    Its Run returns false when nobody is found (party over, teen not home, empty lot) and the cop stands on the lot for
    //    good. Fix: EA's own BreakUpPartyFinished (RideOffIntoTheSunset). The scold/chat continuations carry their own
    //    callbacks and count as pending.
    //  - timetravelleave: TimeTravelerSituation+TriggerLeave pushes TimeTravelerLeave with a null failure callback (and pushes
    //    nothing when Lot is null). A cancelled or reset leave leaves the time traveler on the lot with meta autonomy off and
    //    motives frozen. Fix: EA's own TeleportAway (the fallback TimeTravelerLeave.Run uses when the portal route fails).
    //    WaitToRoute has the same null failure but its unsummoned branch is moved on by the player's portal, so it is left alone.
    // The watch: a NeverPersisted alarm owned by the root situation (EA's CleanUp removes it on Exit) every
    // kSituWatchMinutes; armed after the hooked Init and, at world load, for every saved situation in one of these states.
    // Only NPC service Sims and NPC neighbours are acted on; no household Sim is moved, so there is no hh variant. A player
    // order is never touched (the watch only reads queues). In code (2026-12-10, review of #917): before every acting call
    // SwKeyPlayer checks the live key Sims; a household, selected or unknown-scope one (IsPlayerSim) stops the watch, [6392].
    // Decision: the repair is EA's own next step, but Exit / TeleportAway / ride-off move or release the Sim itself, so a
    // controlled Sim keeps vanilla.
    // Saved welcome wagons (docs/964 §2.1): the shipped Sunset Valley world holds three Prepare states whose mFrontDoor is a
    // destroyed door (ErrorTrap "Destroyed Object Found: Door"). [verified, IL] nothing in this game build reads or writes
    // Prepare.mFrontDoor except CreateWelcomeWagonInteractionInstance, which has no caller, so the dead door is not what keeps
    // them in Prepare: it is a leftover of the build that saved them. What keeps them there is the missing exit, and, when
    // their wagoners were gone by the load (PostLoad drops null ones), EA's empty-Wagon Exit in OnParticipantDeleted never
    // runs. The watch applies that same EA rule: a Prepare with no wagoner left is exited at once.
    // Counters [6380] wagons exited, [6381] burglar alarm left, [6382] burglar pet back to stealing, [6383] cop left (teen),
    // [6384] cop left (kegger), [6385] watches armed, [6386] armed at world load, [6387] idle ticks, [6388] errors,
    // [6389] time traveler teleported away, [6390] of the wagons exited, ones with no wagoner left (EA's empty-Wagon rule),
    // [6391] of the wagons exited, ones holding a destroyed mFrontDoor (diagnostic).
    //  - medicalstuck (row 7, docs/2564, ON by default: a stuck-NPC cleanup through EA's own exit): MedicalEmergencySituation
    //    +StartPanic.Init cancels the victim's queue and force-pushes StartPanic.MedicalEmergency with no callbacks and no alarm.
    //    mRunning (and with it the 1-minute GetSickAgainAlarm re-push) is set only inside MedicalEmergency.Run (Start()), and
    //    GetSickAgainAlarm's own re-push sets mRunning = false before the new push runs. When that push is cancelled or the
    //    victim is reset first (the alarm is DeleteOnReset), nothing moves the situation on: the victim keeps the role and
    //    the panic broadcaster, and the static sEmergencyInProgress (cleared only in CleanUp) blocks every later medical
    //    emergency until the world reloads. Watch: victim NPC, mRunning false and no MedicalEmergency queued or running for
    //    kNeedTicks ticks -> EA's Exit (CleanUp). mRunning true counts as pending (the doctor can still treat: EA's social
    //    test needs Running). The Init hook goes in from ApplyTuned only when medicalstuck is on at load. [13540] exited.
    //    The watch also runs with the switch turned off at runtime (its checks only read); at the act step it counts [14400]
    //    would (stuck, left to EA) and ends. Errors: situwatch's shared 6388.
    public static partial class Fixes
    {
        internal const float kSituWatchMinutes = 3f;
        static readonly Type sSwWwPrepare = typeof(WelcomeWagonSituation).GetNestedType("Prepare", BindingFlags.NonPublic);
        static readonly Type sSwTeenTalk = typeof(PoliceBreakTeenPartySituation).GetNestedType("TalkToTeen", BindingFlags.NonPublic);
        static readonly FieldInfo sSwWwDoor = sSwWwPrepare == null ? null : sSwWwPrepare.GetField("mFrontDoor", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly Type sSwKegTalk = typeof(PoliceBreakJuiceKeggerPartySituation).GetNestedType("TalkToStudent", BindingFlags.NonPublic);
        static readonly Type sSwMedPanic = typeof(MedicalEmergencySituation).GetNestedType("StartPanic", BindingFlags.NonPublic);
        static InteractionDefinition sSwMedDef;  // StartPanic.MedicalEmergency.Singleton
        static int sSwMinute = -1, sSwLogged;

        static void ApplySituWatch()
        {
            if (sPxInteractions == null) { AppliedLog().Add("situwatch: Situation.mInteractions not found, not patched"); return; }
            if (sSwWwPrepare != null) Patch(sSwWwPrepare, "Init", typeof(SwWwHook), "InitHook", "InitOrig");
            else AppliedLog().Add("situwatch: WelcomeWagonSituation+Prepare not found, wwagonexit not patched");
            Patch(typeof(BurglarSituation.ReactToAlarm), "Init", typeof(SwBurAlarmHook), "InitHook", "InitOrig");
            Patch(typeof(BurglarSituation.ReactToPet), "Init", typeof(SwBurPetHook), "InitHook", "InitOrig");
            if (sSwTeenTalk != null) Patch(sSwTeenTalk, "Init", typeof(SwCopTeenHook), "InitHook", "InitOrig");
            else AppliedLog().Add("situwatch: PoliceBreakTeenPartySituation+TalkToTeen not found, not patched");
            if (sSwKegTalk != null) Patch(sSwKegTalk, "Init", typeof(SwCopKegHook), "InitHook", "InitOrig");
            else AppliedLog().Add("situwatch: PoliceBreakJuiceKeggerPartySituation+TalkToStudent not found, not patched");
            Patch(typeof(TimeTravelerSituation.TriggerLeave), "Init", typeof(SwTtLeaveHook), "InitHook", "InitOrig");
        }

        // medicalstuck (docs/2564): tuning-gated, from ApplyTuned
        static void ApplyMedicalStuck()
        {
            if (!ShortcutOn("medicalstuck")) return;
            Type me = sSwMedPanic == null ? null : sSwMedPanic.GetNestedType("MedicalEmergency", BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo f = me == null ? null : me.GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
            sSwMedDef = f == null ? null : f.GetValue(null) as InteractionDefinition;
            if (sSwMedDef == null) { AppliedLog().Add("situwatch: MedicalEmergencySituation+StartPanic / MedicalEmergency not found, medicalstuck not patched"); return; }
            Patch(sSwMedPanic, "Init", typeof(SwMedHook), "InitHook", "InitOrig");
        }

        // Pure (also used by the check): is the medical emergency stuck? A queued or running MedicalEmergency, or mRunning, is pending.
        internal static int SwMedPending(bool running, bool emergencyQueued)
        {
            return (running ? 1 : 0) + (emergencyQueued ? 1 : 0);
        }

        static void SwLog(string s)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sSwMinute) { sSwMinute = minute; sSwLogged = 0; }
            if (sSwLogged++ < 10) DiagLine("situwatch: " + s);
        }

        // which watch a state needs: 1 wagon, 2 burglar alarm, 3 burglar pet, 4 cop teen, 5 cop kegger, 6 time traveler leave;
        // 0 none or switch off
        static int SwKind(Situation state)
        {
            if (state == null) return 0;
            Type t = state.GetType();
            if (t == sSwWwPrepare && sSwWwPrepare != null) return ShortcutOn("wwagonexit") ? 1 : 0;
            if (t == typeof(BurglarSituation.ReactToAlarm)) return ShortcutOn("burglarreact") ? 2 : 0;
            if (t == typeof(BurglarSituation.ReactToPet)) return ShortcutOn("burglarreact") ? 3 : 0;
            if (t == sSwTeenTalk && sSwTeenTalk != null) return ShortcutOn("copbreakleave") ? 4 : 0;
            if (t == sSwKegTalk && sSwKegTalk != null) return ShortcutOn("copbreakleave") ? 5 : 0;
            if (t == typeof(TimeTravelerSituation.TriggerLeave)) return ShortcutOn("timetravelleave") ? 6 : 0;
            if (t == sSwMedPanic && sSwMedPanic != null) return sSwMedDef != null ? 7 : 0;  // watched off too (read-only); SwTick reads the switch before acting
            return 0;
        }

        static bool SwSimGone(Sim s) { return s == null || s.HasBeenDestroyed || s.InteractionQueue == null; }

        // the key Sims of the state: every wagoner, the burglar, the cop
        static bool SwActorsGone(int kind, Situation parent)
        {
            switch (kind)
            {
                case 1:
                    List<Sim> w = ((WelcomeWagonSituation)parent).Wagon;
                    if (w == null || w.Count == 0) return true;
                    foreach (Sim s in w) if (!SwSimGone(s)) return false;
                    return true;
                case 2: case 3: return SwSimGone(((BurglarSituation)parent).Worker);
                case 4: return SwSimGone(((PoliceBreakTeenPartySituation)parent).Cop);
                case 5: return SwSimGone(((PoliceBreakJuiceKeggerPartySituation)parent).Cop);
                case 6: return SwSimGone(((TimeTravelerSituation)parent).Worker);
                case 7: return SwSimGone(((MedicalEmergencySituation)parent).Victim);
            }
            return true;
        }

        // a live key Sim of the state that is household, selected or of unknown scope: the watch never acts on it
        static bool SwKeyPlayer(int kind, Situation parent)
        {
            switch (kind)
            {
                case 1:
                    List<Sim> w = ((WelcomeWagonSituation)parent).Wagon;
                    if (w != null) foreach (Sim s in w) if (!SwSimGone(s) && IsPlayerSim(s)) return true;
                    return false;
                case 2: case 3: { Sim s = ((BurglarSituation)parent).Worker; return !SwSimGone(s) && IsPlayerSim(s); }
                case 4: { Sim s = ((PoliceBreakTeenPartySituation)parent).Cop; return !SwSimGone(s) && IsPlayerSim(s); }
                case 5: { Sim s = ((PoliceBreakJuiceKeggerPartySituation)parent).Cop; return !SwSimGone(s) && IsPlayerSim(s); }
                case 6: { Sim s = ((TimeTravelerSituation)parent).Worker; return !SwSimGone(s) && IsPlayerSim(s); }
                case 7: { Sim s = ((MedicalEmergencySituation)parent).Victim; return !SwSimGone(s) && IsPlayerSim(s); }
            }
            return true;
        }

        // the cop's scold/chat continuation (SocialInteractionA pushed by RouteTo*AndComplain with both callbacks set)
        static int SwSocialPending(Sim cop)
        {
            if (SwSimGone(cop)) return 0;
            int n = 0;
            foreach (InteractionInstance ii in cop.InteractionQueue.InteractionList)
                if (ii is SocialInteractionA) n++;
            return n;
        }

        static void SwArm(Situation parent, Situation state, int idle)
        {
            if (parent == null) return;
            AlarmManager.Global.AddAlarm(kSituWatchMinutes, TimeUnit.Minutes, delegate { SwTick(parent, state, idle); },
                "Ts3Fixes situwatch", AlarmType.NeverPersisted, parent);
        }

        static void SwStart(Situation parent, Situation state)
        {
            if (parent == null || state == null || parent.Child != state || SwKind(state) == 0) return;
            PatchCounters()[6385]++;
            SwArm(parent, state, 0);
        }

        static void SwTick(Situation parent, Situation state, int idle)
        {
            int[] c = PatchCounters();
            try
            {
                int kind = SwKind(state);
                if (kind == 0) return; // switch turned off: the watch ends
                bool gone = SwActorsGone(kind, parent);
                int pending = gone ? 0 : kind == 7 ? 0 : PxPending(state);
                if (kind == 7 && !gone)
                {
                    MedicalEmergencySituation med = (MedicalEmergencySituation)parent;
                    pending = SwMedPending(med.Running, med.Victim.InteractionQueue.HasInteractionOfType(sSwMedDef));
                }
                if (kind == 4) pending += SwSocialPending(((PoliceBreakTeenPartySituation)parent).Cop);
                if (kind == 5) pending += SwSocialPending(((PoliceBreakJuiceKeggerPartySituation)parent).Cop);
                int d = SituWatchCore.Decide(parent.SituationExited, parent.Child == state, gone, kind == 1, pending, idle);
                if (d == SituWatchCore.kWait) { SwArm(parent, state, 0); return; }
                if (d == SituWatchCore.kIdle) { c[6387]++; SwArm(parent, state, idle + 1); return; }
                int acted = SituWatchCore.Guard(d, d == SituWatchCore.kAct && SwKeyPlayer(kind, parent));  // household rule: the watch ends, vanilla
                if (acted != d) c[6392]++;
                if (acted != SituWatchCore.kAct) return;
                switch (kind)
                {
                    case 1:
                        c[6380]++;
                        if (gone) c[6390]++;
                        GameObject door = sSwWwDoor == null ? null : sSwWwDoor.GetValue(state) as GameObject;
                        bool deadDoor = door != null && door.HasBeenDestroyed;
                        if (deadDoor) c[6391]++;
                        List<Sim> wagon = ((WelcomeWagonSituation)parent).Wagon;
                        if (wagon != null) wagon.RemoveAll(delegate (Sim w) { return SwSimGone(w); }); // as EA's OnParticipantDeleted; CleanUp touches each wagoner
                        SwLog("welcome wagon stuck in Prepare (" + (gone ? "no wagoner left" : "no visit queued") + (deadDoor ? ", destroyed front door" : "")
                            + "), " + (wagon == null ? 0 : wagon.Count) + " wagoner(s) given meta autonomy back, exited");
                        parent.Exit();
                        break;
                    case 2:
                        c[6381]++;
                        SwLog("burglar alarm reaction never ran, burglar leaves (EA SetToLeave)");
                        ((BurglarSituation)parent).SetToLeave();
                        break;
                    case 3:
                        c[6382]++;
                        SwLog("burglar pet reaction never ran, back to Stealing");
                        parent.SetState(new BurglarSituation.Stealing((BurglarSituation)parent));
                        break;
                    case 4:
                    case 5:
                        c[kind == 4 ? 6383 : 6384]++;
                        MethodInfo m = state.GetType().GetMethod("BreakUpPartyFinished", BindingFlags.NonPublic | BindingFlags.Instance);
                        Sim cop = kind == 4 ? ((PoliceBreakTeenPartySituation)parent).Cop : ((PoliceBreakJuiceKeggerPartySituation)parent).Cop;
                        SwLog("cop found nobody to lecture (" + (kind == 4 ? "teen party" : "juice kegger") + "), rides off (EA BreakUpPartyFinished)");
                        if (m != null) m.Invoke(state, new object[] { cop, 0f });
                        else { c[6388]++; parent.Exit(); }
                        break;
                    case 7:
                        if (!ShortcutOn("medicalstuck")) { c[14400]++; SwLog("medical emergency stuck in StartPanic, switch off: left to EA (would)"); break; }
                        c[13540]++;
                        SwLog("medical emergency never started or was dropped (victim reset or push cancelled), exited (EA Exit)");
                        parent.Exit();
                        break;
                    case 6:
                        c[6389]++;
                        SwLog("time traveler leave never ran, teleports away (EA TeleportAway)");
                        TimeTravelerSituation tt = (TimeTravelerSituation)parent;
                        tt.TeleportAway(tt.Worker, tt);
                        break;
                }
            }
            catch (Exception ex) { c[6388]++; SwLog("error " + ex.GetType().Name); }
        }

        // World load: saved situations already in one of these states get a watch (the hooked Init does not run again).
        internal static void SituWatchWorldLoad()
        {
            int armed = 0;
            try
            {
                foreach (Situation s in new List<Situation>(Situation.sAllSituations))
                {
                    if (s == null || s.SituationExited) continue;
                    Situation child = s.Child;
                    if (SwKind(child) == 0) continue;
                    SwStart(s, child);
                    armed++;
                }
            }
            catch (Exception) { PatchCounters()[6388]++; }
            PatchCounters()[6386] += armed;
            if (armed > 0) SwLog("world load: " + armed + " saved situation state(s) watched");
        }

        public class SwWwHook
        {
            public void InitHook(WelcomeWagonSituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(WelcomeWagonSituation parent) { } // receives WelcomeWagonSituation+Prepare.Init's original body
        }

        public class SwBurAlarmHook
        {
            public void InitHook(BurglarSituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(BurglarSituation parent) { } // receives BurglarSituation+ReactToAlarm.Init's original body
        }

        public class SwBurPetHook
        {
            public void InitHook(BurglarSituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(BurglarSituation parent) { } // receives BurglarSituation+ReactToPet.Init's original body
        }

        public class SwCopTeenHook
        {
            public void InitHook(PoliceBreakTeenPartySituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(PoliceBreakTeenPartySituation parent) { } // receives PoliceBreakTeenPartySituation+TalkToTeen.Init's original body
        }

        public class SwCopKegHook
        {
            public void InitHook(PoliceBreakJuiceKeggerPartySituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(PoliceBreakJuiceKeggerPartySituation parent) { } // receives PoliceBreakJuiceKeggerPartySituation+TalkToStudent.Init's original body
        }

        public class SwMedHook
        {
            public void InitHook(MedicalEmergencySituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(MedicalEmergencySituation parent) { } // receives MedicalEmergencySituation+StartPanic.Init's original body
        }

        public class SwTtLeaveHook
        {
            public void InitHook(TimeTravelerSituation parent)
            {
                InitOrig(parent);
                try { object st = this; SwStart(parent, (Situation)st); } catch (Exception) { PatchCounters()[6388]++; }
            }
            public void InitOrig(TimeTravelerSituation parent) { } // receives TimeTravelerSituation+TriggerLeave.Init's original body
        }
    }
}
