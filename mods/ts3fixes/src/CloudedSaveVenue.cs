using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // cloudedsavevenue (docs/2019, default on, needs cloudedborn + kCloudedVenues): clouding item 3, "venues without a tag on a second
    // load". The world-file mark stores an untagged venue's type in its row (docs/370 §60 B3, CbCountedVenueType: only when our count
    // rule gives EA's own world-load answer), so the born lot keeps its venue meaning while out. The save-source mark (the list for the
    // next load of this save, CloudedSaveLoad.cs) had no B3: Decide refused every untagged venue ("untagged venue type (counted from
    // objects at world load)"; 2026-12-13 Bridgeport save reload: 4 lots, Plumbob Pictures Backlot, Mike's Cornerstore and 2 more), so
    // on the second load they always loaded whole. Now the save mark asks the same B3 rule and stages the type in the row (native
    // DeferStage op bits 8-15 -> CL_VTYPE, written to and read back from the defer list); the deferred lot's venue answers come from
    // the stored type (CbVenueTypeHook) until its page-in, where CbVenueRecount checks it against EA's count on the real objects.
    // An old ts3native refuses the typed row (-3): the lot is not listed and loads whole, as before. No save format change: the defer
    // list is our own file, its flags column already exists.
    public static partial class Fixes
    {
        static int sSvVenueRows, sSvVenueRefused;

        static int SvVenueType(CloudedCore.LotFacts f, Lot lot)
        {
            if (!ShortcutOn("cloudedsavevenue") || !VnOn() || f.UntaggedVenue != CloudedCore.kYes) return 0;
            int t = CbCountedVenueType(lot);
            if (t <= 0) return 0;
            f.UntaggedVenue = CloudedCore.kNo;
            return t;
        }

        // test only (repro cloudedsavevenue-check): reflect_call Ts3Fixes.Fixes.CloudedSaveVenueCheck("status")
        public static string CloudedSaveVenueCheck(string op)
        {
            if (op != "status") return "savevenue: unknown op " + op;
            return "savevenue: status on=" + (ShortcutOn("cloudedsavevenue") && VnOn() ? 1 : 0) + " typed=" + sSvVenueRows + " refused-native=" + sSvVenueRefused
                + " pagein-equal=" + sCbVenuePageYes + " pagein-mismatch=" + sCbVenueMismatch;
        }
    }
}
