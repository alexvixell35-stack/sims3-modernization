namespace Ts3Fixes
{
    // Pure rules of FarSimWho.cs (far-Sim must-fix M5, docs/handoff/far-search-1212.md). No game types.
    public static class FarSimWhoCore
    {
        // known: EA's occult manager was readable. Unknown is refused, also with the switch open. Aliens are not in the occult manager.
        public static bool OccultOk(bool open, bool known, uint types, bool alien) { return known && (open || (types == 0 && !alien)); }

        // Refusal slot: 0-17 the exclusion (FarSimModel.kExcl, 0 unused), then the age / occult / career rule, then seen or near.
        public const int RAge = 18, ROccult = 19, RCareer = 20, RSeen = 21, ROnlyBuff = 22, kR = 23, kBuff = 14;
        public static int Reason(int excl, bool ageOk, bool occultOk, bool careerOk)
        {
            return excl > 0 && excl < RAge ? excl : !ageOk ? RAge : !occultOk ? ROccult : !careerOk ? RCareer : RSeen;
        }
        // the timed buff is the first reason and age, occult and career pass (the tie rule is asked after the buff, so it is not known)
        public static bool OnlyBuff(int excl, bool ageOk, bool occultOk, bool careerOk) { return excl == kBuff && ageOk && occultOk && careerOk; }

        // mutant: ["unknown occult allowed", "return known && (open", "return (open"]
        // mutant: ["occult allowed", "types == 0 && !alien", "!alien"]
        // mutant: ["alien allowed", "types == 0 && !alien", "types == 0"]
        // mutant: ["switch does not open", "(open || (types == 0 && !alien))", "(types == 0 && !alien)"]
        // mutant: ["occult counted as seen", "!occultOk ? ROccult : !careerOk", "!careerOk"]
        // mutant: ["buff share ignores occult", "excl == kBuff && ageOk && occultOk", "excl == kBuff && ageOk"]
    }
}
