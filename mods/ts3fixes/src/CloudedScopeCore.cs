// docs/12392 section 1.2: the household test for the clouding question only (pure; game reads in CloudedScope.cs).
namespace Ts3Fixes
{
    public static class CloudScopeCore
    {
        // household answers (0..10), then the two non-household answers
        public const int kGone = 0, kThrew = 1, kNotLive = 2, kNoActive = 3, kSelected = 4, kNoDesc = 5, kActiveHh = 6,
                         kWasHh = 7, kKin = 8, kLinked = 9, kRecord = 10, kOtherHh = 11, kNoHh = 12;

        // first hit decides, in the order of docs/12392 1.2; kThrew is the caller's catch
        public static int Decide(bool gone, bool live, bool activeNull, bool selected, bool descNull, bool hhNull,
                                 bool sameHh, bool wasHh, bool kin, bool linked, bool record)
        {
            if (gone) return kGone;
            if (!live) return kNotLive;
            if (activeNull) return kNoActive;
            if (selected) return kSelected;
            if (descNull) return kNoDesc;
            if (sameHh) return kActiveHh;
            if (!hhNull) return kOtherHh;
            if (wasHh) return kWasHh;
            if (kin) return kKin;
            if (linked) return kLinked;
            if (record) return kRecord;
            return kNoHh;
        }

        public static bool Household(int code) { return code <= kRecord || code > kNoHh; }

        static readonly string[] sNames = { "gone", "threw", "not-live", "no-active", "selected", "no-desc", "active-hh",
                                            "was-hh", "kin", "linked", "record", "other-hh", "no-hh" };
        // an unknown code reads as a failed read: household
        public static string Name(int code) { return code < 0 || code >= sNames.Length ? sNames[kThrew] : sNames[code]; }

        // row 12: a dead Sim without a clear grave owner and a lamp genie count as the player's
        public static bool Record(bool dead, bool graveFound, bool graveMoveable, bool graveIdOwn, bool lampGenie)
        {
            return lampGenie || (dead && (!graveFound || graveMoveable || graveIdOwn));
        }
    }
}
// mutant: ["gone needs a selected Sim","if (gone) return kGone;","if (gone && selected) return kGone;"]
// mutant: ["not-live needs no active household","if (!live) return kNotLive;","if (!live && activeNull) return kNotLive;"]
// mutant: ["no active household needs not-live","if (activeNull) return kNoActive;","if (activeNull && !live) return kNoActive;"]
// mutant: ["selected needs no description","if (selected) return kSelected;","if (selected && descNull) return kSelected;"]
// mutant: ["no description needs no household","if (descNull) return kNoDesc;","if (descNull && hhNull) return kNoDesc;"]
// mutant: ["active household needs no household","if (sameHh) return kActiveHh;","if (sameHh && hhNull) return kActiveHh;"]
// mutant: ["was-hh needs kin","if (wasHh) return kWasHh;","if (wasHh && kin) return kWasHh;"]
// mutant: ["kin needs a link","if (kin) return kKin;","if (kin && linked) return kKin;"]
// mutant: ["linked needs a record","if (linked) return kLinked;","if (linked && record) return kLinked;"]
// mutant: ["record needs was-hh","if (record) return kRecord;","if (record && wasHh) return kRecord;"]
// mutant: ["other household before selected","if (selected) return kSelected;","if (!hhNull && !descNull) return kOtherHh; if (selected) return kSelected;"]
// mutant: ["record not household","return code <= kRecord || code > kNoHh;","return code < kRecord || code > kNoHh;"]
// mutant: ["negative code not household","return code <= kRecord || code > kNoHh;","return (code >= 0 && code <= kRecord) || code > kNoHh;"]
// mutant: ["unknown code named no-hh","sNames[kThrew] : sNames[code]","sNames[kNoHh] : sNames[code]"]
// mutant: ["negative code not caught in the name","code < 0 || code >= sNames.Length","code >= sNames.Length"]
// mutant: ["lamp genie let go","lampGenie || (dead","false || (dead"]
// mutant: ["dead without a grave let go","!graveFound || graveMoveable","false || graveMoveable"]
// mutant: ["moveable grave let go","|| graveMoveable ||","||"]
// mutant: ["own grave id let go","|| graveIdOwn)",")"]
