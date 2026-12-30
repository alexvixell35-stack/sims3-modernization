using System;

namespace Ts3Fixes
{
    // RC 12-19 lane B bug 1 (docs/handoff/rc1219-golive-hold.md Pass 2): Play on a picked family whose home lot is born (clouded at
    // load) or whose residents are held far / queued. EA's PlayExisting needs a Sim object per member to activate; without one the
    // flow sits in ChosenState ("active none"). Pure decisions, offline-tested (tools/selftest/playpick).
    public static class CloudedPlayPickCore
    {
        public const int kNone = 0, kWake = 1, kMake = 2;

        // One resident of the picked lot, after the lot was paged in. hasSim: nothing to do. farHeld: a far record or a stub take
        // holds it (Ft4Wake rebuilds it). Else eligible (UnloadDesimCore.Reinstate == kRsYes with the picked household taken as played:
        // not away, not dead, not odd, lot paged in) -> make it. Not eligible and no Sim: nothing we may make.
        public static int Action(bool hasSim, bool farHeld, bool eligible)
        {
            if (hasSim) return kNone;
            if (farHeld) return kWake;
            return eligible ? kMake : kNone;
        }

        // After a wake: still no Sim and eligible -> make it (record gone, Ft4Wake queued it as later).
        public static bool MakeAfterWake(bool hasSim, bool eligible) { return !hasSim && eligible; }

        // Sims we owed (eligible, no Sim) and still have none for. Away / dead / odd residents are not owed.
        public static bool Owed(bool hasSim, bool eligible) { return !hasSim && eligible; }

        // The page-in may defer (flush settle, nested load): the pick waits and retries until the lot is in, ceiling 20 s,
        // then the player is asked (family switch, Rodney 2026-12-27). Yes with the lot still out is left>0 in the queue line.
        public const long kCeilingMs = 20000, kStepMs = 20;
        public static bool WaitMore(bool born, long elapsedMs) { return born && elapsedMs < kCeilingMs; }

        // Switch click: a caller that cannot sleep on a clouded home is moved into its own task, once; a second one while that waits is dropped
        public const int kClickRun = 0, kClickDefer = 1, kClickDrop = 2;
        public static int Click(bool clouded, bool canSleep, bool pending) { return !clouded || canSleep ? kClickRun : pending ? kClickDrop : kClickDefer; }

        // the held family-switch notice: live mode never coming back must not leave the task polling for ever
        public const long kNoticeCeilingMs = 600000;
        public static bool NoticeWait(bool live, bool quitting, long elapsedMs) { return !live && !quitting && elapsedMs < kNoticeCeilingMs; }

        // a save that started while the switch waited is waited out, then the switch goes on
        public static bool SaveWait(bool saving, bool quitting, long elapsedMs) { return saving && !quitting && elapsedMs < kNoticeCeilingMs; }
        public const string kSaveWaiting = "Waiting for the save to finish.";
        public static string SaveStuck(string name)
        {
            return "The save did not finish. The switch to the family of " + name + " goes on; save again when you can.";
        }
        public static string AskFailed(string name) { return name + " could not be loaded and the question could not be shown, so the switch goes on. The house may be empty until it loads."; }
        public static string EdgePlaced(string name) { return "The family of " + name + " could not be placed at the house, so one of them was placed elsewhere."; }

        // Family switch onto a home that did not load (docs/handoff/family-switch-1227.md): ask only when the lot is still out.
        // A quitting world gets no dialog and no switch.
        public const int kGo = 0, kStay = 1, kDrop = 2;
        public static bool Ask(bool stillOut, bool quitting) { return stillOut && !quitting; }
        public static int After(bool stillOut, bool yes, bool quitting) { return quitting ? kDrop : !stillOut || yes ? kGo : kStay; }
        // the picker greyed its arrows on Play: on No they come back
        public static bool RestoreNav(bool picker, int after) { return picker && after == kStay; }
        public static string Question(string name)
        {
            return name + " could not be loaded, so the family would arrive on an empty lot. Loading the house keeps being retried. Saves made before it has loaded may have it empty. Switch anyway?";
        }
        public static string Failed(string name)
        {
            return "Something went wrong while bringing in the family of " + name + ". The switch goes on; check the family and the house.";
        }
        public static string SwitchLine(ulong lot, bool picker, int after)
        {
            return "cloudedborn: family switch lot=0x" + lot.ToString("X16") + " picker=" + (picker ? 1 : 0) + " result=" + (after == kGo ? "switch" : after == kStay ? "stay" : "drop");
        }

        // the question was put (or the wait threw): only kGo plays
        public static bool MayPlay(bool asked, int after) { return !asked || after == kGo; }
        // Yes with the lot still out: rebuild as if it were in
        public static bool HomeOut(bool inIndex, bool asIfIn) { return inIndex && !asIfIn; }
        // EA needs one active Sim whether or not the lot is in: only a member who can be it counts
        public static bool EaCanBe(bool hasSim, bool neverSelectable) { return hasSim && !neverSelectable; }
        // first pass: who is free (eligible, no baby). Last resort: anyone alive, away or in a role too.
        public static bool MayPlace(bool lastResort, bool hasSim, bool neverSelectable, bool gone, bool eligible, int rank)
        {
            return !hasSim && !neverSelectable && !gone && (lastResort || (eligible && rank >= 0));
        }
        public static string LastResortPlaced(string name) { return "Nobody in the family of " + name + " was free to take over, so one of them was brought back. Check on that Sim."; }
        // a throw of ours before EA's step goes on, unless the player said No or the world is quitting
        public static bool GoAfterThrow(bool saidNo, int after) { return !saidNo && after == kGo; }
        // who is put down first: teen or older human, child, then whatever else can be the active Sim; -1 (baby) last resort only [inferred]
        public static int Rank(bool baby, bool human, bool teenUp, bool child) { return baby ? -1 : human && teenUp ? 0 : human && child ? 1 : 2; }
        public static string Dropped(string name) { return "A Sim of the family of " + name + " was slow to leave and was removed so the switch could go ahead. Check on that Sim."; }
        public static string NoBody(string name)
        {
            return "Nobody in the family of " + name + " could be brought in, so the switch was not made. Try again later.";
        }

        // Runs at all: switch, native live, a known lot.
        public static bool On(bool sw, bool cloudedBorn, bool live, bool lot) { return sw && cloudedBorn && live && lot; }

        // queue regex line; left > 0 = FAIL
        public static string Line(ulong lot, bool born, bool paged, int made, int left)
        {
            return "cloudedborn: play pick lot=0x" + lot.ToString("X16") + " born=" + (born ? 1 : 0) + " paged=" + (paged ? 1 : 0) + " made=" + made + " left=" + left;
        }
    }
}
