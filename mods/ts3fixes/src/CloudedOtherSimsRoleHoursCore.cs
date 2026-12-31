// Clouded lots, role Sims in role hours (package RH): pure rules, game side in CloudedOtherSimsRoleHours.cs.
namespace Ts3Fixes
{
    public static class OtherSimsRoleHoursCore
    {
        // shortcut: constants, not tunables; move them to Instantiator when a game run asks for another value
        public const double kTransitMin = 90, kRestMin = 240;
        public const string kHours = "rolehours", kTourist = "tourist", kBartender = "bartender", kTravel = "roletravel";

        public static string Name(bool tourist, bool travel, bool bartender)
        {
            return tourist ? kTourist : travel ? kTravel : bartender ? kBartender : kHours;
        }

        // the shared hold list (OtherSimsCore.HeldBy): an entry holds. The shipped list holds "staff.rolehours" and "tourist";
        // roleType is EA's own name: "staff.Bartender" holds bartenders in and outside their hours
        public static bool Open(bool tourist, string roleType, string holdList)
        {
            if (tourist) return OtherSimsCore.HeldBy(OtherSimsCore.kTourist, null, holdList) == null;
            return OtherSimsCore.HeldBy(OtherSimsCore.kStaff, kHours, holdList) == null && OtherSimsCore.HeldBy(OtherSimsCore.kStaff, roleType, holdList) == null;
        }

        // null = the Sim may leave, else why it holds. sinceLeave below 0: it never left
        public static string Role(bool startSafe, bool specialMerchant, bool animal, bool travel, bool active, bool starting, bool good,
                                  bool hasGiver, bool giverInWorld, bool giverHere, double minutesHere, double sinceLeave, bool items, bool busy)
        {
            if (!startSafe) return "no safe start";
            if (specialMerchant) return "special merchant";
            if (animal) return "animal";
            if (travel) return "leaves with the trip";
            if (!active) return "role not active";
            if (starting) return "role starting";
            if (!good) return "not good";
            if (hasGiver && !giverInWorld) return "giver not in world";
            if (hasGiver && !giverHere && minutesHere < kTransitMin) return "role transit";
            if (sinceLeave >= 0 && sinceLeave < kRestMin) return "role rest";
            if (items) return "items";
            if (busy) return "busy";
            return null;
        }

        public static string Tourist(bool hasHome, bool items, bool busy)
        {
            return hasHome ? "has a home here" : items ? "items" : busy ? "busy" : null;
        }

        // the manager pass may treat a role without a body as starting; IsSimGood and the giver stay EA's own tests
        public static bool Keep(bool on, bool startSafe, bool open, bool hasBody, bool active, bool household, bool excluded)
        {
            return on && startSafe && open && !hasBody && !active && !household && !excluded;
        }

        // the post's lot is clouded: its giver stays live (every IRoleGiver of a community lot is a pin or a kept object), nobody can
        // see the post, so no body is made until the lot is back. saving or the switch off: EA's own start, lot out or not
        public static bool PostWaits(bool lotOut, bool backNow) { return lotOut && !backNow; }

        // a post is filled at once (one the Sim left on its own lot: rests, or until that lot was out and is back); a role without a post rests first. sinceLeave below 0: no note (after a load)
        public static bool RestartDue(bool inHours, bool good, bool giverOk, bool hasGiver, double sinceLeave)
        {
            return inHours && good && giverOk && (hasGiver || sinceLeave < 0 || sinceLeave >= kRestMin);
        }

        // before a save (package RS): a role without a body needs EA's pending start in the file, or a load without the mod removes it.
        // hasShot: the role's start field is set; shotLive: that task still exists. A dead one would block EA's start for good
        public const int kSaveAsk = 0, kSavePending = 1, kSaveRearm = 2;
        public static int SaveStart(bool hasShot, bool shotLive)
        {
            if (!hasShot) return kSaveAsk;
            return shotLive ? kSavePending : kSaveRearm;
        }

        // after EA's end of the role: fade, wait for the end, or give the role back
        public const int kWait = 0, kFade = 1, kBack = 2;
        public static int AfterEnd(bool active, bool good, bool household, bool unseen, bool slot)
        {
            if (active) return kWait;
            return good && !household && unseen && !slot ? kFade : kBack;
        }
    }
}
