using System;

namespace Ts3Fixes
{
    // docs/370 sec. 68 kCloudedRabbitHoleLive (default off, needs kCloudedRabbitHoleHold): rabbit-hole lots stay clouded in live mode.
    // Pure rules (offline self-test tools/selftest/rhlive). Game code: CloudedRabbitHoleLive.cs.
    public static class CloudedRhLiveCore
    {
        // row flags word (docs/370 sec. 55): 0-8 native / keeps / proxy / kinds, 9-22 the role window (only on kPxRoleGiver rows),
        // 23 CL_PAGED, 24-31 venue type. The career map therefore lives only on rows WITHOUT kPxRoleGiver, in the window's bits:
        // bit 9 = the row carries the map, bits 10..22 = one bit per career hash. A role-giver row carries no map and hosts every
        // career (fail closed: the lot pages in as before the map). A false hit only pages a lot in early.
        public const uint kPxRhMap = 512;
        public const uint kMapMask = 0x007FFC00u;   // bits 10..22
        const uint kMapBits = 13;

        public static uint CareerBit(ulong careerGuid)
        {
            uint h = unchecked((uint)(careerGuid ^ (careerGuid >> 32)) * 2654435761u);
            return 1u << (int)(10 + (h >> 8) % kMapBits);
        }

        public static bool HasMap(uint flags) { return (flags & CloudedReaderProxyCore.kPxRoleGiver) == 0 && (flags & kPxRhMap) != 0; }

        // may this row's lot host the career (job or school) with this guid?
        public static bool MayHost(uint flags, ulong careerGuid)
        {
            if (!HasMap(flags)) return true;
            return (flags & CareerBit(careerGuid)) != 0;
        }

        // scope of the Sim holding a job: household, selected Sim or unknown scope = household (equal to vanilla)
        public const int kUnseen = 0, kInstantiated = 1, kHousehold = 2;
        // player = IsPlayerDesc (household, selected or unknown scope); created = the description has a live Sim
        public static int Scope(bool player, bool created) { return player ? kHousehold : created ? kInstantiated : kUnseen; }
        public const double kCommuteLeadMinutes = 180;   // carpool leaves work start - 1 h - travel [verified]; 3 h covers travel + page-in

        // does this held occupation need its rabbit-hole lot in now?
        //   household (and selected / unknown): always (its career panel, map tag, alarms read the bound location every frame);
        //   instantiated NPC (may be seen, may route there): always;
        //   unseen NPC: from work start - commute lead to work end on a work day (schedule unknown = due: fail closed).
        public static bool Due(int scope, bool scheduleKnown, bool workDay, double nowHour, double startHour, double dayLengthHours)
        {
            if (scope != kUnseen) return true;
            if (!scheduleKnown) return true;
            double leadStart = startHour - kCommuteLeadMinutes / 60.0;
            // not a work day: only yesterday's shift running past midnight is due; a lead crossing midnight may be tomorrow's: fail closed
            bool overnightTail = startHour + dayLengthHours > 24 && nowHour < (startHour + dayLengthHours) % 24.0;
            if (!workDay && leadStart >= 0 && !overnightTail) return false;
            return CloudedReaderProxyCore.Due(nowHour, startHour, (startHour + dayLengthHours) % 24.0, kCommuteLeadMinutes);
        }

        // re-cloud of a loaded rabbit-hole lot: never while a household-scope job / school is bound there or a Sim is inside one of
        // its rabbit holes (the Sim keeps the lot until it comes out); unknown facts refuse. null = may re-cloud (NPC jobs detach first).
        public static string RecloudRefusal(int householdBound, int simsInside, bool known)
        {
            if (!known) return "rabbit hole facts unknown";
            if (householdBound > 0) return "household job or school bound";
            if (simsInside > 0) return "Sim inside a rabbit hole";
            return null;
        }
    }
}
