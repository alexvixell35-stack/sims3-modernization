namespace Ts3Fixes
{
    // Pure decisions of ListenerOwners.cs (docs/990 §5d), no game types, so tools/selftest/listenerowners checks them offline.
    public static class ListenerOwnersCore
    {
        // A per-Sim setup is about to add a listener while the owner still holds an earlier one (occultlistendup,
        // medicallotlisten, traitlistenerreadd): act only with the switch on, and for a household Sim only with the hh switch.
        public static bool Gate(bool on, bool onHh, bool household)
        {
            return household ? onHh : on;
        }

        // occultlistendup: remove the earlier listener before EA adds the new one.
        public static bool DropOld(bool on, bool onHh, bool household, bool hasOld)
        {
            return hasOld && Gate(on, onHh, household);
        }

        // occtasklistenhh: EA's handler nulled its field but returned Keep (the listener stays registered): put the field back.
        public static bool RestoreTaskField(bool on, bool hadField, bool nowNull, bool keep)
        {
            return on && hadField && nowNull && keep;
        }

        // medicallotlisten: the stored lot listener belongs to a Sim object that is gone or is not the owner's current Sim,
        // so EA's "add only when null" never adds one for the current Sim.
        public static bool MedicalStale(bool hasListener, bool listenerSimGone, bool listenerSimIsCurrent)
        {
            return hasListener && (listenerSimGone || !listenerSimIsCurrent);
        }

        // traitlistenerreadd: the description's live Sim has the trait with no listener (the pass just cleared a dead one).
        public static bool ReAdd(bool on, bool onHh, bool household, bool liveSim, bool hasAddFunction)
        {
            return liveSim && hasAddFunction && Gate(on, onHh, household);
        }

        // ours (steadygigmiss / plumbotfacelistener hooks): the listener's owner is gone for good, drop it (ListenerAction.Remove).
        public static bool OwnerGoneForGood(bool ownerNull, bool descriptionValid)
        {
            return ownerNull || !descriptionValid;
        }
    }
}
