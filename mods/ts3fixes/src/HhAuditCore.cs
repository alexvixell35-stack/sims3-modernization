using System;

namespace Ts3Fixes
{
    // Game-independent decisions of the sites where the household exemption was found unneeded (docs/289, 2026-11-18):
    // EA bug fixes and hang guards that household, selected and unknown-scope Sims take too. Checked offline by
    // tools/selftest/hhaudit. No scope input on a function = the same answer for every Sim.
    // mutant: ["woohootywait cap short","kWwCap = 400;","kWwCap = 4;"]
    // mutant: ["woohootywait never ends for a gone Sim","on && (actorGone || simGone)","false"]
    // mutant: ["woohootywait waits on a free texter","if (!actorBusy) return 0;","if (false) return 0;"]
    // mutant: ["woohootywait caps while off","on && polls >= kWwCap","polls >= kWwCap"]
    // mutant: ["serviceshowalarm ignores the virtual home"," && !virtualHome;",";"]
    // mutant: ["serviceshowalarm ignores the household","&& serviceHousehold ",""]
    // mutant: ["serviceshowalarm shows a destroyed worker"," && !destroyed;",";"]
    // mutant: ["serviceshowalarm without a pending alarm","on && pending && ","on && "]
    // mutant: ["exitcbsweep keeps a killed action's callback","if (killType != 0) return true;","if (false) return true;"]
    // mutant: ["exitcbsweep treats household as townie","return !current && !player;","return !current;"]
    // mutant: ["exitcbsweep drops a live route's callback","return !current && !player;","return !player;"]
    // mutant: ["hiddenroomspawn moves a good spot","return on && spotBad;","return on;"]
    // mutant: ["residentspawnslot without a home","on && hasHome && ","on && "]
    // mutant: ["residentspawnslot on the same lot"," && !sameLot;",";"]
    // mutant: ["deadholder drops a live Sim","return on && simGone;","return on;"]
    // mutant: ["quitsimreset takes travel states","state >= 5 && state <= 7","state >= 5 && state <= 11"]
    // mutant: ["quitsimreset drops LeaveInWorld","state >= 5 && state <= 7","state >= 6 && state <= 7"]
    // mutant: ["quitsimreset skips during a save",": !on() ? \"off\" : saving();",": !on() ? \"off\" : null;"]
    // mutant: ["quitsimreset ignores the save flag","if (saveFlag) return","if (false) return"]
    // mutant: ["quitsimreset ignores pending tasks","if (tasks > 0)","if (false)"]
    // mutant: ["quitsimreset ignores the Passport forced name","!string.IsNullOrEmpty(forced) ||",""]
    // mutant: ["quitsimreset ignores the live forced name","|| !string.IsNullOrEmpty(liveForced)",""]
    // mutant: ["quitsimreset ignores a Passport upload","if (upload) return","if (false) return"]
    // mutant: ["quitsimreset logs live play","return state >= 5 && state <= 13;","return state >= 4 && state <= 13;"]
    // mutant: ["quitsimreset skips on a throw","\"error:\" + e.GetType().Name; return false;","\"error:\" + e.GetType().Name; return true;"]
    public static class HhAuditCore
    {
        // woohootywait (PhoneLogic.cs, docs/573 §4): polls of 5 ticks (EA's own sleep) before the WooHooty wait gives up.
        // A hard ceiling on a wait EA never ends, for every Sim.
        public const int kWwCap = 400;

        // One poll of the wait for the texter to be free: 1 = keep waiting, 0 = free (go on as EA), 2 = give up.
        public static int WwPoll(bool on, int polls, bool actorGone, bool simGone, bool actorBusy)
        {
            if (on && (actorGone || simGone)) return 2;
            if (!actorBusy) return 0;
            return on && polls >= kWwCap ? 2 : 1;
        }

        // serviceshowalarm (Batch582Logic.cs, docs/582): show the worker before CleanUp removes its show alarm?
        // (EA's destroy test inverted: destroy, alive, service household, no virtual home.) A worker left hidden is hidden
        // for good, whoever it is, so there is no scope input.
        public static bool SsShowAtCleanUp(bool on, bool pending, bool destroy, bool alive, bool serviceHousehold, bool virtualHome)
        {
            bool destroyed = destroy && alive && serviceHousehold && !virtualHome;
            return on && pending && alive && !destroyed;
        }

        // exitcbsweep (ExitCbSweep.cs): remove this route-adaptor callback from the Sim's OnExitReasonsAdded?
        // current = the adaptor is still its route action's ScriptAdaptor; killType = the action's RouteKillType.
        // A live route's own callback always stays. A killed action's callback is the one EA's Kill forgot (it can eat the
        // replan reason of the live route): removed for every Sim. A replaced adaptor on a live action may carry another
        // reason mask, so removing it is not proven equal to vanilla: townies only.
        public static bool XcbRemove(bool current, int killType, bool player)
        {
            if (killType != 0) return true;
            return !current && !player;
        }

        // hiddenroomspawn (HiddenRoomSpawn.cs, docs/289): act on a placement? No scope input: household, selected and unknown-scope
        // Sims too, because it only acts when EA's spot is a hidden or closed room (vanilla traps the Sim there for good).
        public static bool HrActs(bool on, bool spotBad) { return on && spotBad; }

        // quitsimreset (HiddenRoomSpawn.cs, docs/12389): skip the placement search? Only while the world is discarded with no
        // save left to run: LeaveInWorld 5, InWorldToQuit 6, ReloadWorld 7. Travel, moving and Edit Another Town are 9 to 13
        // and save after resetting Sims. Never while a save runs or is requeued behind a dialog (`saving`): it would store the
        // unplaced Sims. No scope input. An unreadable state (-1) or anything thrown keeps EA's search.
        public delegate int QsrRead();
        public delegate bool QsrSwitch();
        public delegate string QsrWhyNot();
        public static bool QsrSkip(QsrRead read, QsrSwitch on, QsrWhyNot saving, out int state, out string why)
        {
            state = -1;
            why = null;
            try
            {
                state = read();
                why = !(state >= 5 && state <= 7) ? "state" : !on() ? "off" : saving();
                return why == null;
            }
            catch (Exception e) { why = "error:" + e.GetType().Name; return false; }
        }

        // What still wants to save (no spaces: it goes into the log line); null = nothing.
        public static string QsrBlock(bool saveFlag, uint tasks, string forced, string liveForced, bool upload)
        {
            if (saveFlag) return "saveflag";
            if (tasks > 0) return "tasks:" + tasks;
            if (!string.IsNullOrEmpty(forced) || !string.IsNullOrEmpty(liveForced)) return "forcedname";
            if (upload) return "upload";
            return null;
        }

        // Log only around a world quit or move (5 to 13): live play (4) must not print a line a second.
        public static bool QsrLogs(int state) { return state >= 5 && state <= 13; }

        // residentspawnslot (ResidentSpawnSlot.cs, docs/289): test the resident's own door slot against its VirtualLotHome? No scope input.
        public static bool RsUseHome(bool on, bool hasHome, bool sameLot) { return on && hasHome && !sameLot; }

        // deadrefconvo (DeadRefs.cs) and ghostreactdeadsim (DeadSimHolders.cs), docs/289: drop a gone Sim from a live holder's list.
        // Saved data, household too (Rodney 2026-11-18); a live Sim is never dropped.
        public static bool DeadHolderDrop(bool on, bool simGone) { return on && simGone; }
    }
}
