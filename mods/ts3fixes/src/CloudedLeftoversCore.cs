namespace Ts3Fixes
{
    // Pure half of cloudedleftovers (docs/2016 part 3, docs/1024): who owns a thing that could be the household's, and what is done
    // with one that is. No game types: tools/selftest/cloudedleftovers compiles this file alone.
    public static class CloudedLeftoversCore
    {
        public const int kLeave = 0, kReturn = 1, kDelete = 2;

        public static bool LotOk(bool householdKnown, bool home, bool ownedByHousehold, bool deeded, bool active, bool playerOn, bool queued)
        { return householdKnown && !home && !ownedByHousehold && !deeded && !active && !playerOn && !queued; }

        // What a take-out does with one thing that holds its lot. Only a thing whose owner lot is the household's is acted on: the
        // taken record alone is not proof (older sidecars mix in made and unknown ids, a book borrowed from a shelf is taken too).
        // Delete only trash. keepKind: vehicle, plant, urn. holds: something in it or on it. In doubt: leave.
        public static int Act(bool grave, bool ownerOurs, bool trash, bool keepKind, bool carriable, bool inInventory, bool holds, bool inUse)
        {
            if (grave || keepKind || !ownerOurs || inInventory || holds || inUse) return kLeave;
            if (trash) return kDelete;
            return carriable ? kReturn : kLeave;
        }

        // a taken record counts for the active household; 0 = unknown, then or now, counts as ours
        public static bool Ours(ulong by, ulong active) { return by == 0 || active == 0 || by == active; }

        public delegate bool Step(int i);

        // All returns are asked before the first one moves; a thing counts as returned only when it is seen in the inventory. The first
        // failure stops: nothing is deleted and the lot stays. False = the lot stays.
        public static bool Run(int[] acts, Step canAdd, Step add, Step there, Step destroy, out int returned, out int deleted)
        {
            returned = deleted = 0;
            for (int i = 0; i < acts.Length; i++) if (acts[i] == kLeave || (acts[i] == kReturn && !canAdd(i))) return false;
            for (int i = 0; i < acts.Length; i++) if (acts[i] == kReturn) { if (!add(i) || !there(i)) return false; returned++; }
            for (int i = 0; i < acts.Length; i++) if (acts[i] == kDelete) { if (!destroy(i)) return false; deleted++; }
            return true;
        }

        public const int kWhoHousehold = 0, kWhoOther = 1, kWhoUnknown = 2, kWhos = 3;
        public static string WhoName(int w) { return w == kWhoHousehold ? "household" : w == kWhoOther ? "other" : "unknown"; }

        // Only household refuses or is acted on; other and unknown page out with the lot and are not touched (Rodney 2026-12-24).
        // taken: out of an inventory of the active household. ownerOurs: the owner lot is the active household's home or property.
        // made: new on the lot while a household Sim was there, which other Sims' food and trash are too, so no proof.
        public static int Who(bool grave, bool taken, bool ownerKnown, bool onOwnLot, bool ownerHasHousehold, bool activeKnown, bool ownerOurs, bool made, bool unknownOrigin)
        {
            if (grave) return kWhoHousehold;
            if (ownerKnown && !onOwnLot && activeKnown && ownerOurs) return kWhoHousehold;
            if (taken) return kWhoHousehold;
            if (!ownerKnown) return kWhoUnknown;
            if (!onOwnLot) return ownerHasHousehold && !activeKnown ? kWhoUnknown : kWhoOther;
            return made || unknownOrigin ? kWhoUnknown : kWhoOther;
        }
    }
}
// mutant: ["taken while unknown dropped","by == 0 || active","active"]
// mutant: ["active unknown drops the record","|| active == 0 ||","||"]
// mutant: ["any household taken is ours","|| by == active;","|| by != 0;"]
// mutant: ["grave ignored","if (grave) return kWhoHousehold;",""]
// mutant: ["our owner lot not proof","activeKnown && ownerOurs) return kWhoHousehold;","activeKnown && ownerOurs && taken) return kWhoHousehold;"]
// mutant: ["any owner lot ours","activeKnown && ownerOurs)","activeKnown)"]
// mutant: ["taken not proof","if (taken) return kWhoHousehold;",""]
// mutant: ["no owner is someone else","if (!ownerKnown) return kWhoUnknown;","if (!ownerKnown) return kWhoOther;"]
// mutant: ["active unknown is someone else","ownerHasHousehold && !activeKnown ? kWhoUnknown : kWhoOther","kWhoOther"]
// mutant: ["made is proof","return made || unknownOrigin ? kWhoUnknown : kWhoOther;","return made ? kWhoHousehold : unknownOrigin ? kWhoUnknown : kWhoOther;"]
// mutant: ["unknown origin is someone else","made || unknownOrigin ?","made ?"]
// mutant: ["names swapped","\"other\" : \"unknown\"","\"unknown\" : \"other\""]
// mutant: ["unknown household acts","householdKnown && !home","!home"]
// mutant: ["home acted on","&& !home &&","&&"]
// mutant: ["owned lot acted on","!ownedByHousehold &&",""]
// mutant: ["deeded lot acted on","!deeded &&",""]
// mutant: ["active lot acted on","!active &&",""]
// mutant: ["household Sim there","!playerOn &&",""]
// mutant: ["household Sim on the way","&& !queued;",";"]
// mutant: ["grave moved","grave || keepKind","keepKind"]
// mutant: ["vehicle moved","|| keepKind ||","||"]
// mutant: ["no owner proof needed","!ownerOurs ||",""]
// mutant: ["taken out of another inventory","|| inInventory ||","||"]
// mutant: ["holder moved","|| holds ||","||"]
// mutant: ["in use moved","|| inUse)",")"]
// mutant: ["trash sent home","if (trash) return kDelete;",""]
// mutant: ["all things deleted","if (trash) return kDelete;","return kDelete;"]
// mutant: ["uncarriable returned","return carriable ? kReturn : kLeave;","return kReturn;"]
// mutant: ["leave ignored","acts[i] == kLeave || (","("]
// mutant: ["room not asked first","|| (acts[i] == kReturn && !canAdd(i))",""]
// mutant: ["failed add counted","!add(i) || !there(i)","!there(i)"]
// mutant: ["return not verified","!add(i) || !there(i)","!add(i)"]
// mutant: ["failed return ignored","{ if (!add(i) || !there(i)) return false; returned++; }","{ if (add(i) && there(i)) returned++; }"]
// mutant: ["failed delete ignored","if (!destroy(i)) return false; deleted++;","destroy(i); deleted++;"]
// mutant: ["returns added twice","returned++; }","returned++; add(i); }"]
// mutant: ["deleted before the returns","returned = deleted = 0;","returned = deleted = 0; for (int i = 0; i < acts.Length; i++) if (acts[i] == kDelete) destroy(i);"]
