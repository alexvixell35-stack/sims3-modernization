namespace Ts3Fixes
{
    // Game-independent rule of cascategoryreset (CasCategoryReset.cs, docs/2079). Self-check: tools/selftest/cascategoryreset.
    public static class CasCategoryResetCore
    {
        // CASClothing.ControlIDs of the outfit category bar, in EA's switch order, and the OutfitCategories value each sets
        public static readonly uint[] kIds = { 98288898u, 98288899u, 98288900u, 98288901u, 98288902u, 98288903u, 98288905u };
        public static readonly uint[] kCats = { 2u, 4u, 8u, 16u, 32u, 262144u, 256u };  // Everyday Formalwear Sleepwear Swimwear Athletic Outerwear Career

        // the OutfitCategories value a click on this control sets, 0 = not a category button (Done, ...)
        public static uint Category(uint id)
        {
            for (int i = 0; i < kIds.Length; i++) if (kIds[i] == id) return kCats[i];
            return 0;
        }

        // 0 = EA's code only, 1 = reset the remembered sub-tab to Tops before EA's handler, 2 = would (switch off)
        public const int kEa = 0, kReset = 1, kWould = 2;
        // mutant: ["same category resets","clicked == current) return kEa","false) return kEa"]
        // mutant: ["any control resets","clicked == 0 || ","false || "]
        public static int Decide(uint clicked, uint current, bool on)
        {
            if (clicked == 0 || clicked == current) return kEa;  // not a category, or EA returns at once (no change)
            return on ? kReset : kWould;
        }

        // CASClothingCategory.Load (the clothing panel created: CAS clothing, the dresser's Plan Outfit, pets' accessories):
        // the static sub-tab still holds the last one browsed, in any earlier CAS session. remembered: CASClothingCategory.Category
        // (0 Tops, 1 Bottoms, 2 Outfits, 3 Shoes, 4 CollarBridle, 5 Saddles, 6 Accessories). Human sub-tabs other than Tops reset
        // to Tops (EA's initial value and the click's choice); pet tabs (4, 5) and Tops keep EA's code.
        // mutant: ["pets reset","remembered == 4 || remembered == 5","false"]
        // mutant: ["tops counted","|| remembered == 0)","|| false)"]
        public static int DecideLoad(int remembered, bool on)
        {
            if (remembered < 0 || remembered > 6 || (remembered == 4 || remembered == 5) || remembered == 0) return kEa;
            return on ? kReset : kWould;
        }
    }
}
