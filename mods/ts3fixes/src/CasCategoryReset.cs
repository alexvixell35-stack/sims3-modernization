using System;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // cascategoryreset (tuning kCasCategoryReset, default off; docs/2079). EA bug [verified, decompiled UI; player report
    // 12-17: "trying to browse formal outfits but it's showing me shoes"]: the clothing sub-tab (Tops / Bottoms / Outfits /
    // Shoes / Accessories) is the static CASClothingCategory.sCurrentTypeCategory. EA resets it to Tops only in the category
    // bar's click (CASClothing.OnClothingCategoryButtonClick), never when the panel is created (CASClothingCategory.Load:
    // CAS clothing from the summary, the dresser's Plan Outfit), so a panel opened later, in any CAS session, opens on the
    // last sub-tab browsed: Formal from Plan Outfit shows shoes. Fix: (1) at Load a human sub-tab other than Tops is reset to
    // Tops, EA's initial value; (2) the click's reset to Tops is made before EA's handler instead of after (the handler's
    // OutfitCategory set reaches the grid through the CAS operation stack, later in EA's reading [inferred]; done first it
    // holds either way). CASClothingCategory.Activate then opens Tops, or Outfits by EA's own fallback when no top is worn
    // (a full-body formal outfit). Pet tabs keep EA's code. UI only. Counters [9910] resets, [9911] would (switch off),
    // [9912] errors.
    public static partial class Fixes
    {
        static void ApplyCasCategoryReset()
        {
            Patch(typeof(CASClothingCategory), "Load", Type.EmptyTypes, typeof(CasCategoryLoadHook), "LoadHook", "LoadOrig");
            Patch(typeof(CASClothing), "OnClothingCategoryButtonClick", new Type[] { typeof(WindowBase), typeof(UIButtonClickEventArgs) },
                typeof(CasCategoryHook), "ClickHook", "ClickOrig");
        }

        public static string CasCategoryResetCheck(string what)
        {
            int[] c = PatchCounters();
            return "cascategoryreset " + what + ": hooks=" + EpSwapCount(typeof(CasCategoryHook)) + "/1 load=" + EpSwapCount(typeof(CasCategoryLoadHook)) + "/1 switch=" + (ShortcutOn("cascategoryreset") ? 1 : 0)
                + " resets=" + c[9910] + " would=" + c[9911] + " errors=" + c[9912];
        }

        public class CasCategoryLoadHook
        {
            public static void LoadHook()
            {
                try
                {
                    int v = CasCategoryResetCore.DecideLoad((int)CASClothingCategory.CurrentTypeCategory, ShortcutOn("cascategoryreset"));
                    if (v == CasCategoryResetCore.kReset) { CASClothingCategory.CurrentTypeCategory = CASClothingCategory.Category.Tops; PatchCounters()[9910]++; }
                    else if (v == CasCategoryResetCore.kWould) PatchCounters()[9911]++;
                }
                catch (Exception) { PatchCounters()[9912]++; }
                LoadOrig();
            }
            public static void LoadOrig() { } // receives CASClothingCategory.Load
        }

        public class CasCategoryHook
        {
            public void ClickHook(WindowBase sender, UIButtonClickEventArgs eventArgs)
            {
                try
                {
                    uint clicked = CasCategoryResetCore.Category(sender != null ? sender.ID : 0u);
                    uint current = (uint)Responder.Instance.CASModel.OutfitCategory;
                    int v = CasCategoryResetCore.Decide(clicked, current, ShortcutOn("cascategoryreset"));
                    if (v == CasCategoryResetCore.kReset) { CASClothingCategory.CurrentTypeCategory = CASClothingCategory.Category.Tops; PatchCounters()[9910]++; }
                    else if (v == CasCategoryResetCore.kWould) PatchCounters()[9911]++;
                }
                catch (Exception) { PatchCounters()[9912]++; }
                ClickOrig(sender, eventArgs);
            }
            public void ClickOrig(WindowBase sender, UIButtonClickEventArgs eventArgs) { } // receives CASClothing.OnClothingCategoryButtonClick
        }
    }
}
