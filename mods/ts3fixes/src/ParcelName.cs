using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Misc;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // parcelname (kParcelName, docs/2084). EA data bug: the parcel a gift comes in (object "Package", used by the gifts of attracted
    // Sims, wedding guests and daycare customers) has the catalog name key of the Omni Plant, CatalogObjects/Name:OmniPlant, so a
    // gift in the mailbox is called "Omni Plant". EA's own text for it, CatalogObjects/Name:Package, is in every language file and
    // used by nothing. The parcel now shows that text. The gift inside was never affected.
    public static partial class Fixes
    {
        static void ApplyParcelName()
        {
            if (!ShortcutOn("parcelname")) return;  // the swap only when on at load
            // not get_CatalogName: the game has compiled that one before script mods load, so a swap is refused
            Patch(typeof(GameObject), "BaseGetLocalizedName", Type.EmptyTypes, typeof(ParcelNameHook), "NameHook", "NameOrig");
        }

        public class ParcelNameHook
        {
            public string NameHook()
            {
                if ((object)this is Gift && ShortcutOn("parcelname"))
                {
                    string s = Localization.LocalizeString("CatalogObjects/Name:Package");
                    if (!string.IsNullOrEmpty(s)) return s;
                }
                return NameOrig();
            }
            public string NameOrig() { return ""; }  // receives GameObject.BaseGetLocalizedName
        }

        // Repro (tools/harness/repros.json parcelname-check): the name of a new parcel of an attracted Sim.
        public static object ParcelNameCheck(string what)
        {
            AttractionGift g = GlobalFunctions.CreateObjectOutOfWorld("Package", "Sims3.Gameplay.Objects.Misc.AttractionGift", null) as AttractionGift;
            if (g == null) return "no parcel made";
            string s = g.GetLocalizedName();
            g.Destroy();
            return "parcel is called '" + s + "', Omni Plant is called '" + Localization.LocalizeString("CatalogObjects/Name:OmniPlant") + "'";
        }
    }
}
