namespace Ts3Fixes
{
    // Game-independent rule of roledupslot (RoleDupSlot.cs, docs/2241). Self-check: tools/selftest/roledupslot.
    // EA's intent: one role-giving object (shop register, bar, stage...) holds one Role in its single CurrentRole slot.
    // For one giver, given the Roles in RoleManager.mRoles that name it, Keeper picks the Role that keeps the slot and Act
    // says what happens to each other one.
    public static class RoleDupSlotCore
    {
        public const int kKeep = 0, kRelease = 1, kSkipProtected = 2, kSkipOtherRole = 3;

        // inSlot[i]: Role i is the giver's CurrentRole. onLot[i]: its Sim is instantiated on the giver's lot.
        // The slot's own Role wins; else (slot cleared under a live Role, or holding a Role no longer in the manager) the
        // first Role whose Sim is on the lot, else the first one. -1 when no Role names the giver.
        public static int Keeper(bool[] inSlot, bool[] onLot)
        {
            int n = inSlot == null ? 0 : inSlot.Length;
            for (int i = 0; i < n; i++) if (inSlot[i]) return i;
            for (int i = 0; i < n; i++) if (onLot != null && i < onLot.Length && onLot[i]) return i;
            return n > 0 ? 0 : -1;
        }

        // keeper: this Role is the slot's. activeOrSelected: its Sim is in the active household or selected (never touched).
        // played: its Sim's household was played (only with the hh switch). otherRole: its Sim now holds a different Role,
        // which EA's RemoveSimFromRole would end and clear too.
        public static int Act(bool keeper, bool activeOrSelected, bool played, bool hhOn, bool otherRole)
        {
            if (keeper) return kKeep;
            if (activeOrSelected || (played && !hhOn)) return kSkipProtected;
            if (otherRole) return kSkipOtherRole;
            return kRelease;
        }
    }
}
