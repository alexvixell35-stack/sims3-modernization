using System;

namespace Ts3Fixes
{
    // Game-independent rules of BadSpotStep.cs (badspotstep / badspotstephh, docs/2003), checked offline by
    // tools/selftest/badspotstep.
    //
    // doorstopstep (docs/704 §9) steps a Sim out of a doorway its cut walk left it in. Many more interactions pick a spot
    // that holds a portal: a ring spot round a puddle, a fire or a Sim (radial routes), the partner's own spot for a
    // standing social, the spot a cell phone call or an empty idle starts on. A Sim standing there closes the door (or the
    // stair end) to every plan (docs/686 §7a). Soak ranking (docs/2003 §1): lane holders by interaction MopPuddle 99,
    // no interaction 90, SocialInteractionB 80, SocialInteractionA 52, ReactionInteraction 14, ComeAndSee 11, phone 8.
    // One shared spot test (BadSpot: on a door's lane footprint, doorstopstep's InPortal, or by a stair end on its floor)
    // and four sites, each named in the tuning list kBadSpotStepSites:
    //   radial  a radial-range route whose plan ends on a bad spot walks instead to the nearest free ring spot that is not
    //           (same centre and radius, facing kept): no extra walk, only another end point;
    //   social  a standing social's partner on a bad spot steps off before the game places the pair (SetupTwoPersonSocial);
    //   phone   a cell phone call or answer on a bad spot steps off first (PhoneCell.RouteToPhone, doorstopstep's swap);
    //   idle    a Sim idling with no interaction on a bad spot steps off (Sim.LoopIdle, at most once a sim-minute).
    public static class BadSpotStepCore
    {
        public const int kSiteRadial = 0, kSiteSocial = 1, kSitePhone = 2, kSiteIdle = 3;
        public static readonly string[] kSiteNames = { "radial", "social", "phone", "idle" };

        public const float kStairEnd = 0.75f;    // within this (flat) of a stair lane end, on its floor: by the stair end
        public const float kIdleEveryMin = 1f;   // an idle Sim with no interaction is looked at no more than once a sim-minute
        public const float kCooldownMin = 5f;    // one step per Sim per this many sim-min (doorstopstep's)
        public const float kMinRing = 0.5f;      // a ring smaller than this (a splash in a puddle: 0.3 m) is left alone
        public const float kMaxShift = 4f;       // a new ring spot no further than this from the game's own end

        public const int kNone = 0, kDoor = 1, kStair = 2;
        public static readonly string[] kKindNames = { "none", "door", "stair end" };

        public const int kAct = 0, kActOrder = 1, kExempt = 2, kPlayerSpot = 3, kRouting = 4, kPrivacy = 5, kPosture = 6, kCooldown = 7;
        public static readonly string[] kNames = { "act", "act (the player's order runs after it)", "household (badspotstephh off)",
            "a spot the player chose", "walking", "in a privacy situation", "not standing", "stepped a moment ago" };

        // The tuning's site list: names separated by spaces or commas; empty or null = every site. Bit i = site i.
        public static int SitesMask(string list)
        {
            if (list == null || list.Trim().Length == 0) return (1 << kSiteNames.Length) - 1;
            int m = 0;
            foreach (string w in list.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                for (int i = 0; i < kSiteNames.Length; i++)
                    if (string.Equals(w.Trim(), kSiteNames[i], StringComparison.OrdinalIgnoreCase)) m |= 1 << i;
            return m;
        }

        public static bool Has(int mask, int site) { return site >= 0 && site < kSiteNames.Length && (mask & (1 << site)) != 0; }

        // p stands by a stair lane end e: on e's floor and within kStairEnd of it (flat).
        public static bool StairEndBad(float px, float py, float pz, float ex, float ey, float ez)
        {
            if (Math.Abs(py - ey) > DoorStopStepCore.kLevelDy) return false;
            float dx = px - ex, dz = pz - ez;
            return dx * dx + dz * dz <= kStairEnd * kStairEnd;
        }

        // What a site does for a Sim on a bad spot.
        //   playerSpot: the spot itself is the player's (Go Here and other terrain orders): never moved.
        //   radial acts before the walk, so walking, posture, privacy and cooldown do not apply to it.
        public static int Decide(int site, bool playerSpot, bool household, bool hhOn, bool routing, bool privacy, bool standing,
            float sinceStepMin, bool playerOrder)
        {
            if (playerSpot) return kPlayerSpot;
            if (household && !hhOn) return kExempt;
            if (site != kSiteRadial)
            {
                if (routing) return kRouting;
                if (privacy) return kPrivacy;
                if (!standing) return kPosture;
                if (sinceStepMin >= 0f && sinceStepMin < kCooldownMin) return kCooldown;
            }
            return playerOrder ? kActOrder : kAct;
        }

        public static bool Acts(int d) { return d == kAct || d == kActOrder; }

        // A step that found no free spot, or whose walk ended on the bad spot again, is not looked at again while the Sim stands
        // within kStillAt of that spot, for kNoSpotHoldMin (soak 12-12: an NPC by an outer door, 4 plans every sim-minute, never a
        // spot; forced run 12-12: a walk in place every 5 sim-min).
        public const float kNoSpotHoldMin = 30f;
        // A step's planned end at least this far from where the Sim stands (a shorter plan is a walk in place).
        public const float kMinStep = 0.3f;
        public static bool NoSpotHold(float sinceMin, float movedM)
        {
            return sinceMin >= 0f && sinceMin < kNoSpotHoldMin && movedM >= 0f && movedM <= DoorStopStepCore.kStillAt;
        }

        // The idle site looks again only after kIdleEveryMin (negative = never looked).
        public static bool IdleDue(float sinceLookMin) { return !(sinceLookMin >= 0f) || sinceLookMin >= kIdleEveryMin; }

        // The ring a radial destination asks for: a radius only (max < 0) is that ring; a range is its middle, or 0.6 of its
        // outer edge from 0. Negative: too small to move (kMinRing).
        public static float RingRadius(float min, float max)
        {
            float r = max < 0f ? min : min <= 0f ? max * 0.6f : (min + max) * 0.5f;
            return r >= kMinRing ? r : -1f;
        }

        // Ring spots round the centre c, from the direction of the game's own end g outward: +-30, +-60 ... 180 degrees.
        // i = 0 .. kRingCount - 1.
        public const int kRingCount = 11;
        public static bool RingCandidate(int i, float cx, float cz, float r, float gx, float gz, out float x, out float z)
        {
            x = cx; z = cz;
            if (i < 0 || i >= kRingCount || !(r > 0f)) return false;
            float a0 = (float)Math.Atan2(gz - cz, gx - cx);
            if (Math.Abs(gx - cx) < 1e-4f && Math.Abs(gz - cz) < 1e-4f) a0 = 0f;
            int k = i / 2 + 1;                       // 1, 1, 2, 2, ... 6
            float step = (float)(Math.PI / 6.0) * k; // 30 degrees each
            float a = (i % 2 == 0 ? a0 + step : a0 - step);
            x = cx + r * (float)Math.Cos(a);
            z = cz + r * (float)Math.Sin(a);
            return true;
        }

        // A ring spot is taken when it is on a lot the walk may use, inside the destination's cone (a TV's or a window's
        // front), not a bad spot itself, no other Sim within kFree, no crib near, routable, and no further than kMaxShift
        // from the game's own end.
        public static bool RingOk(bool sameLot, bool inCone, bool bad, bool simNear, bool crib, bool routable, float shift)
        {
            return sameLot && inCone && !bad && !simNear && !crib && routable && shift >= 0f && shift <= kMaxShift;
        }

        // A cone angle past a full circle is not in radians (Windows' view cone is 45): its meaning is unknown, the game's end stays.
        public static bool ConeKnown(float angle) { return angle > 0f && angle <= 2f * (float)Math.PI + 1e-3f; }

        // Is the spot x,z inside the cone round the centre c (axis ax,az, full opening angle in radians; 2 pi or more, or
        // no axis: everywhere)?
        public static bool InCone(float cx, float cz, float x, float z, float ax, float az, float angle)
        {
            if (!(angle < 2f * (float)Math.PI - 1e-3f)) return true;
            float al = (float)Math.Sqrt(ax * ax + az * az), dx = x - cx, dz = z - cz, dl = (float)Math.Sqrt(dx * dx + dz * dz);
            if (al < 1e-4f) return true;
            if (dl < 1e-4f) return false;
            float cos = (ax * dx + az * dz) / (al * dl);
            return cos >= (float)Math.Cos(angle * 0.5f) - 1e-4f;
        }

        // The re-planned walk is kept only when it succeeded and does not end on a bad spot; otherwise the game's own
        // destination is put back and planned again.
        public static bool ReplanOk(bool succeeded, bool endBad) { return succeeded && !endBad; }
    }
}
