namespace Ts3Fixes
{
    // Pure decision of outfitidxsync / outfitidxsynchh (OutfitIdxSync.cs, docs/2110). No game types: the selftest
    // (tools/selftest/outfitidxsync) compiles it alone.
    public static class OutfitIdxSyncCore
    {
        public const int kLeave = 0, kSync = 1, kHhLeft = 2;

        // Install the hook only when one of the switches is on at load.
        public static bool Install(bool on, bool onHh) { return on || onHh; }

        // index, count: the Sim's CurrentOutfitIndex and GetOutfitCount(CurrentOutfitCategory) after EA's own test.
        // SimDescriptionCore.GetOutfit returns null for Count <= index, so an index is valid only below count; EA's
        // post-CAS test (`index > count`) misses index == count, the case left when the worn last outfit is deleted.
        public static int Decide(bool on, bool onHh, bool household, bool pending, int index, int count)
        {
            if (pending || index < count) return kLeave;
            if (household) return onHh ? kSync : (on ? kHhLeft : kLeave);
            return on ? kSync : kLeave;
        }
    }
}
