using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent part of FglFamily.cs (docs/931): the memo rules of fglnmemo and the room rule of fglnadjroom for
    // GlobalFunctions.FindGoodLocationNearby. Self-check: tools/selftest/fglfamily.
    public static class FglFamilyCore
    {
        // FindGoodLocationStrategies bits [verified, ilspycmd]
        // #911 review: the strategies of fglnsaneany's fallback: Anywhere, and EA's Outdoors filter when the caller asked for it
        public static int AnywhereFallback(int s) { return kAnywhere | (s & kOutdoors); }

        public const int kSamePosition = 1, kSameRoom = 2, kAdjacent = 4, kIndoors = 8, kSameLot = 0x10, kAnywhere = 0x20, kOutdoors = 0x40;
        // Door.GetAdjoiningRoom's "not a side of this door" answer [verified, RoomConnectionObject.GetAdjoiningRoom]
        public const int kNoRoom = 36863;

        // Memo answers
        public const int kMiss = 0, kFail = 1, kSpot = 2;

        // A call is memo-able when it runs a search past the probes at the position: the same-room and every later stage
        // are native searches whose answer depends on the start tile, never on the start's exact point or facing.
        public static bool Memoable(int searches) { return (searches & ~kSamePosition & 0x7F) != 0; }

        // The memo's answer for a stored entry. found = it stored a spot; age in ticks (negative = another clock: miss);
        // epochSame = no build/buy enter since it was stored, lotSame = the lot did not move.
        public static int Answer(bool have, bool found, long age, long failTtl, long spotTtl, bool epochSame, bool lotSame)
        {
            return Answer(have, found, age, failTtl, spotTtl, epochSame, lotSame, true);
        }

        // nearSame (fglnmemodrop): the objects near the start (Sims left out) are the ones the failure was stored with, at the same tiles.
        // A failure is only kept while nothing near the start moved; a stored spot is re-tested by the caller anyway.
        public static int Answer(bool have, bool found, long age, long failTtl, long spotTtl, bool epochSame, bool lotSame, bool nearSame)
        {
            if (!have || age < 0 || !epochSame || !lotSame) return kMiss;
            if (found) return age < spotTtl ? kSpot : kMiss;
            return age < failTtl && nearSame ? kFail : kMiss;
        }

        // One object's share of the near-objects stamp: its id and its tile (quarter metres) and level. The stamp is the
        // sum over the objects, so their order does not matter; any add, removal or move changes it (barring a collision).
        public static ulong NearPart(ulong id, float x, float z, int level)
        {
            ulong h = id * 0x9E3779B97F4A7C15UL;
            h ^= (ulong)(uint)(int)System.Math.Floor(x * 4f) * 0x100000001B3UL;
            h ^= (ulong)(uint)(int)System.Math.Floor(z * 4f) * 0xC2B2AE3D27D4EB4FUL;
            h ^= (ulong)(uint)level * 0x165667B19E3779F9UL;
            return h;
        }

        // FindGoodLocationBooleans.PreferEmptyTiles [verified, ilspycmd]
        public const int kPreferEmptyTiles = 4;

        // fglnsaneskip: fglnsaneany's lot search (caller's constraints minus PreferEmptyTiles / StayInRoom, RequiredRoomID -1, no check or
        // the outdoor check) can find a spot EA's same-lot stage did not only when the caller asked for PreferEmptyTiles: without
        // it the constraints are the same-lot stage's (EA clears StayInRoom before it, RequiredRoomID -1, no check) or tighter,
        // and that stage already searched from the same start in this call and failed. A failed search walks every lot tile
        // (docs/931 §2), so the answer would be the same failure.
        public static bool SaneUseful(int searches, int bools)
        {
            return (searches & kSameLot) == 0 || (bools & kPreferEmptyTiles) != 0;
        }

        // fglnadjroom: EA's adjoining-rooms stage reads the PLACED OBJECT's room (GameObject.RoomId; -1 for an object never
        // placed, e.g. every jig made out of world) instead of the room at the start. Our stage runs only when EA's would run
        // (adjoining rooms asked, on a lot, start in a light-blocking room) and the two rooms differ.
        public static bool AdjFix(int searches, bool onLot, int startLightRoom, int objRoom, int startRoom)
        {
            return (searches & kAdjacent) != 0 && onLot && startLightRoom > 0 && startRoom > 0 && objRoom != startRoom;
        }

        // The rooms the stage searches, in door order: EA's loop with the start's room in place of the object's. seen holds
        // the rooms already searched (starts with the start's room); returns true when this door's other room is searched.
        public static bool AdjTake(int adjoining, List<int> seen)
        {
            if (adjoining == kNoRoom || adjoining <= 0 || seen.Contains(adjoining)) return false;
            return true;
        }
        // fglropfloor: GlobalFunctions.PlaceObjectOnLot with an outdoor-only RandomObjectPlacementParams and no ValidFloors.
        // Lot.GetRandomPosition then draws the level from 0-4; outdoors is room 0 on every level, so most starts are in the
        // air above the yard (the terrain-type test reads the ground, the height is set after). EA's own outdoor callers
        // that pass ValidFloors pass { 0 } (Rodents, InsectSwarms, MagicGnome, Telescope, Lot). Fix only that shape.
        public static bool RopFloorFix(bool insideValid, bool outsideValid, int floors)
        {
            return outsideValid && !insideValid && floors <= 0;
        }

        // fglsocialmid: which step of SocialInteraction.SetupTwoPersonSocial's jig search this FindGoodLocationNearby call is.
        // 1 = step 1 (from the starter's feet: SamePosition | SameRoom, TemporaryPlacement), partner outdoors;
        // 2 = step 2 outdoors (SameLot from the lot's mailbox). 0 = anything else.
        public const int kStepNone = 0, kStepStarter = 1, kStepMailbox = 2;
        public const int kTemporaryPlacement = 0x40, kRoutable = 0x10;
        public static int SocialStep(int searches, int bools, bool jig2, bool partnerOutside, bool atStarter, bool atMailbox)
        {
            if (!jig2 || !partnerOutside || (bools & kTemporaryPlacement) == 0 || (bools & kRoutable) == 0) return kStepNone;
            if (searches == (kSamePosition | kSameRoom) && atStarter) return kStepStarter;
            if (searches == kSameLot && atMailbox) return kStepMailbox;
            return kStepNone;
        }

        // EA keeps a step-0/1 spot only within kSocialJigPlacementLimit (6 m, flat) of the partner.
        public static bool WithinFlat(float ax, float az, float bx, float bz, float limit)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= limit * limit;
        }
    }
}
