// Package C, first half (docs/handoff/clouded-held-c-1228.md): when a service Sim may leave a far, unseen lot (pure; game side in CloudedOtherSimsHeld.cs).
namespace Ts3Fixes
{
    public static class HeldSimsCore
    {
        public const int kNone = 0, kPerformer = 1, kResort = 2, kReaper = 3, kSocial = 4, kPolice = 5, kBurglar = 6, kRepo = 7, kMummy = 8, kVehicle = 9;
        static readonly string[] sKinds = { "none", "performer", "resortstaff", "reaper", "socialworker", "police", "burglar", "repoman", "mummy", "vehicle" };
        public static string KindName(int k) { return k < 0 || k >= sKinds.Length ? sKinds[kNone] : sKinds[k]; }

        // holdList: comma separated kind names, whole names only
        public static bool HeldBack(int kind, string holdList)
        {
            return ("," + (holdList ?? "").Replace(" ", "").ToLowerInvariant() + ",").IndexOf("," + KindName(kind) + ",", System.StringComparison.Ordinal) >= 0;
        }

        // the same kind back on the same lot within a day: hold, so nobody is sent away in a loop
        public const double kBackMin = 1440;
        public static bool CameBack(double sinceMin) { return sinceMin >= 0 && sinceMin < kBackMin; }

        // state: class name of the situation's child state, null when there is none. Null answer = leave, else why it holds.
        // An unknown state holds.
        public static string Performer(string state)
        {
            if (state == "HangAroundBeforeLeaving`1") return null;
            if (state == "ShowSituation") return "show running";
            return "state " + (state ?? "none");
        }

        // fixReady: the worker record survives the page-out (CloudedResortStaff.cs); without it EA's Dispose drops the hired Sim's id (S:2619894).
        // activeOwns: also true with no active household, EA staffs every resort then (S:2618900)
        public static string Resort(bool fixReady, bool activeOwns, string state)
        {
            if (!fixReady) return "hired person would be lost";
            if (activeOwns) return "own resort";
            if (state == "Working" || state == "RouteToLot`2") return null;
            if (state == "LeaveLot`1") return "leaving by itself";
            return "state " + (state ?? "none");
        }

        public static string Reaper(string state, bool deathOnLot)
        {
            if (deathOnLot) return "death on the lot";
            if (state == "Socializing" || state == "UseVendingMachine") return null;
            return "state " + (state ?? "none");
        }

        public static string Social(bool childAbuse, bool activeLot, string state)
        {
            if (childAbuse) return "child abuse";
            if (activeLot) return "active household's lot";
            if (state == "WaitToRoute" || state == "RouteToLot") return null;   // later states make or move a child or a pet
            return "state " + (state ?? "none");
        }

        // a call with a teen in it: a caught teen, a curfew call, or the prank pick-up, which is no curfew call and shows only in the state
        public static bool PoliceTeen(int teens, bool curfew, string state)
        {
            return teens > 0 || curfew || state == "RoundUpTeens" || state == "BringTeensHome" || state == "LectureTeen";
        }

        // teenPlan: PtPlan's answer, used only for a call with a teen
        public static string Police(bool teen, string teenPlan, bool burglar, string state)
        {
            if (burglar) return "burglar";
            if (state == null) return "state none";
            if (state == "Leave") return "leaving by itself";
            return teen ? teenPlan : null;
        }

        // null = the drive is stuck, end it. household: any teen, or the Sim who called, is household or unknown.
        // inCar: EA's clean-up destroys the car and takes nobody out first (S:1166499), so a Sim in a slot holds
        public static string PtPlan(bool household, bool seen, bool inCar, double minutes, double limit)
        {
            if (household) return "household teen";
            if (seen) return "seen teen";
            if (inCar) return "teen in the car";
            return minutes >= limit ? null : "EA's drive runs";
        }
    }
}
