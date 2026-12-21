using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of babysitpets (BabysitPets.cs, docs/2490). Self-check: tools/selftest/babysitpets.
    // skipPets = the fix: a pet is neither a parent nor a child, the way EA's own GrimReaperSituation.GetHouseholdInfo
    // sorts a household (IsPet first). skipPets false = EA's answer.
    public static class BabysitPetsCore
    {
        public struct Member
        {
            public bool Pet, TeenOrAbove, ChildOrBelow, OnLot, AtHome;
            public Member(bool pet, bool teenOrAbove, bool childOrBelow, bool onLot, bool atHome)
            {
                Pet = pet; TeenOrAbove = teenOrAbove; ChildOrBelow = childOrBelow; OnLot = onLot; AtHome = atHome;
            }
        }

        public static bool AnyPet(List<Member> ms)
        {
            foreach (Member m in ms) if (m.Pet) return true;
            return false;
        }

        // EA's BabysitterSituationBase.ParentsAreHome: a teen or older member on the sitter's lot.
        // mutant: ["pets stay parents","if (skipPets && m.Pet) continue;",""]
        public static bool ParentsHome(List<Member> ms, bool skipPets)
        {
            foreach (Member m in ms)
            {
                if (skipPets && m.Pet) continue;
                if (m.TeenOrAbove && m.OnLot) return true;
            }
            return false;
        }

        // EA's Babysitter.ChildrenExist: any child or younger member.
        // mutant: ["puppies stay children","if (skipPets && m.Pet) continue;",""]
        public static bool ChildrenExist(List<Member> ms, bool skipPets)
        {
            foreach (Member m in ms)
            {
                if (skipPets && m.Pet) continue;
                if (m.ChildOrBelow) return true;
            }
            return false;
        }

        // EA's Lot.CheckIfLotNeedsBabysitter: at home, at least one child or younger and nobody older.
        // mutant: ["adult pet counts as grown-up","if (skipPets && m.Pet) continue;",""]
        public static bool NeedsSitter(List<Member> ms, bool skipPets)
        {
            int kids = 0, others = 0;
            foreach (Member m in ms)
            {
                if (!m.AtHome) continue;
                if (skipPets && m.Pet) continue;
                if (m.ChildOrBelow) kids++; else others++;
            }
            return kids > 0 && others == 0;
        }

        // Babysitter.CanAttendToSim: EA's answer, except that a pet is never one of the sitter's children.
        // mutant: ["pet attended","return on && pet ? false : ea;","return ea;"]
        public static bool CanAttend(bool pet, bool ea, bool on)
        {
            return on && pet ? false : ea;
        }
    }
}
