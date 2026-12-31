// docs/handoff/clouded-held-g-1228.md: when a pregnant NPC may be without a body, her hour count meanwhile, and her return (pure).
// EA's own hourly callback has to make the steps to 24 and 70, pets 24 and 72 (it tests "equal"), so the body must be there
// at 23 and 69, pets 23 and 71.
namespace Ts3Fixes
{
    public static class OtherSimsPregnantCore
    {
        public const int kShow = 23, kLabour = 69, kPetBirth = 71, kLead = 4; // last hour before each of EA's steps; sim-hours before it to be back

        // the hour her count may not pass without a body
        public static int Cap(int hour, bool pet) { return hour <= kShow ? kShow : pet ? kPetBirth : kLabour; }

        // EA's setter takes 0 to 71 only
        static bool Readable(int hour) { return hour >= 0 && hour <= 71; }

        static bool Near(int hour, bool pet, int lead) { return Cap(hour, pet) - hour <= lead; }

        // null = may leave. hour = Count's answer when the anchor stays, so that an hour the body missed is not lost here
        public static string Keeps(bool off, bool unknown, bool player, bool pet, bool returnable, bool frozen, int hour, int lead)
        {
            if (off) return "pregnant:off";
            if (unknown) return "pregnant:unknown";
            if (!Readable(hour)) return "pregnant:hour";
            if (player) return "pregnant:household";
            if (!returnable) return "pregnant:no return";
            if (frozen) return "pregnant:frozen";
            if (Near(hour, pet, lead)) return "pregnant:near";
            return null;
        }

        // the hour she would be at by the clock since the anchor; not capped
        public static long Want(long anchorTicks, int anchorHour, long now, long ticksPerHour)
        {
            return anchorHour + (now - anchorTicks) / ticksPerHour;
        }

        // asked once each time she loses her body; false = anchor anew at (now, hour).
        // EA's alarm starts from zero with each body, so a body costs up to one hour; more than that is a stop or another pregnancy
        public static bool AnchorStays(int hour, long want) { return want >= hour && want - hour <= 1; }

        // her new hour while she has no body; log = the count stands still for want of a body (true once per logged flag)
        public static int Count(bool player, bool pet, bool frozen, int hour, long want, ref bool logged, out bool log)
        {
            log = false;
            if (player || frozen || !Readable(hour) || want <= hour) return hour;
            int cap = Cap(hour, pet);
            if (want > cap) { log = !logged; logged = true; }
            if (hour >= cap) return hour;
            return want > cap ? cap : (int)want;
        }

        // the last hours before a deadline (and all after 69): she comes back now
        public static bool Late(bool player, bool pet, int hour, int lead) { return !player && Near(hour, pet, lead); }

        public static bool MayStart(bool late, bool unseen) { return late || unseen; }

        // asResident = the answer for any other resident
        public static bool LoadsHome(bool late, bool asResident) { return late || asResident; }

        // tries to store after a failure: hers never reach max at any hour, or she is dropped before the last hours come
        public static int Tries(bool player, int tries, int max)
        {
            return !player && tries >= max ? max - 1 : tries;
        }
    }
}
