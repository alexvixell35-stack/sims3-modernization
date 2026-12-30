namespace Ts3Fixes
{
    // Pure rules of FarSimWho.cs (far-Sim must-fix M5, docs/handoff/far-search-1212.md). No game types.
    public static class FarSimWhoCore
    {
        // known: EA's occult manager was readable. Unknown is refused, also with the switch open. Aliens are not in the occult manager.
        // mask (kFarSimOccultTypes, docs/2020 §3): the occult types that may go far with the switch off. Bit = EA's OccultTypes
        // value; aliens are kAlienBit (no EA occult type uses it). A Sim passes only when every one of its types is in the mask.
        public const uint kAlienBit = 0x80000000u;
        public static bool OccultOk(bool open, uint mask, bool known, uint types, bool alien) { return known && (open || ((types & ~mask) == 0 && (!alien || (mask & kAlienBit) != 0))); }

        // Refusal slot: 0-17 the exclusion (FarSimModel.kExcl, 0 unused), then the age / occult / career rule, then seen or near.
        public const int RAge = 18, ROccult = 19, RCareer = 20, RSeen = 21, ROnlyBuff = 22, kR = 23, kBuff = 14;
        public static int Reason(int excl, bool ageOk, bool occultOk, bool careerOk)
        {
            return excl > 0 && excl < RAge ? excl : !ageOk ? RAge : !occultOk ? ROccult : !careerOk ? RCareer : RSeen;
        }
        // the timed buff is the first reason and age, occult and career pass (the tie rule is asked after the buff, so it is not known)
        public static bool OnlyBuff(int excl, bool ageOk, bool occultOk, bool careerOk) { return excl == kBuff && ageOk && occultOk && careerOk; }

        // mutant: ["unknown occult allowed", "return known && (open", "return (open"]
        // mutant: ["occult allowed", "(types & ~mask) == 0 && ", ""]
        // mutant: ["alien allowed", " && (!alien || (mask & kAlienBit) != 0)", ""]
        // mutant: ["switch does not open", "(open || (", "(("]
        // mutant: ["mask ignored for types", "(types & ~mask) == 0", "types == 0"]
        // mutant: ["mask ignored for aliens", "(!alien || (mask & kAlienBit) != 0)", "!alien"]
        // mutant: ["one allowed type opens all", "(types & ~mask) == 0", "(mask != 0 || types == 0)"]
        // mutant: ["any allowed type is enough", "(types & ~mask) == 0", "(types == 0 || (types & mask) != 0)"]
        // mutant: ["alien bit read as an occult type", "(mask & kAlienBit) != 0", "mask != 0"]
        // mutant: ["occult counted as seen", "!occultOk ? ROccult : !careerOk", "!careerOk"]
        // mutant: ["buff share ignores occult", "excl == kBuff && ageOk && occultOk", "excl == kBuff && ageOk"]
    }
}
